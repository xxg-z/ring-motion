using System;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace RingMotion
{
    /// <summary>
    /// 健身环数据接入：轮询 RingPulseBridge.exe 的 http://127.0.0.1:8124/data
    /// 拿到 deform(挤压量) / pitch(抬手为正) / roll / yaw(转身，右正左负)。
    /// 固件 v5 起才有 yaw 字段；老固件时 yaw 恒为 0（只能用键盘或 roll 转身兜底）。
    /// </summary>
    [DefaultExecutionOrder(-300)]
    public class RingSerialLink : MonoBehaviour
    {
        [Header("桥接程序 RingPulseBridge.exe（不改固件，也不需要马达）")]
        public string host = "127.0.0.1";
        public int port = 8124;
        [Range(5f, 90f)] public float pollHz = 60f;

        [Header("标定：把「环竖直持于身前」定为 0°")]
        public float calibrateSeconds = 1.2f;
        public KeyCode recalibrateKey = KeyCode.R;
        public KeyCode zeroYawKey = KeyCode.Y;

        // ---------- 对外只读 ----------
        public float Deform { get; private set; }      // 0~1 挤压量（应变片）
        public float RawPitch { get; private set; }    // 固件原始 pitch
        public float Pitch { get; private set; }       // 已扣零点：抬手 +，放手 -
        public float Roll { get; private set; }
        public float Yaw { get; private set; }         // 累积转身角
        public bool Connected { get; private set; }
        public int AgeMs { get; private set; } = -1;
        public string Raw = "";
        public bool BridgeAlive { get; private set; }

        // ---------- v6 新硬件 ----------
        /// <summary>步频（步/分），腿上 MPU 算出来的。0 = 没在走</summary>
        public int StepCadence { get; private set; }
        /// <summary>心率 bpm，0 = 没贴手指 / 还没算出来</summary>
        public int HeartRate { get; private set; }
        /// <summary>按键位掩码：bit0 FSR_A，bit1 FSR_B，bit2 实体键A，bit3 实体键B</summary>
        public int ButtonMask { get; private set; }
        /// <summary>传感器状态位：bit0 环上MPU bit1 腿上MPU bit2 心率 bit3 应变片 bit4 手指
        /// bit5 心率偏高 bit6 心率危险 bit7 正在走 bit8 标定中</summary>
        public int SensorFlags { get; private set; }
        public long StrainRaw { get; private set; }

        public bool RingMpuOk => (SensorFlags & 0x01) != 0;
        public bool LegMpuOk => (SensorFlags & 0x02) != 0;
        public bool HeartSensorOk => (SensorFlags & 0x04) != 0;
        public bool StrainOk => (SensorFlags & 0x08) != 0;
        public bool FingerOn => (SensorFlags & 0x10) != 0;
        public bool HeartWarn => (SensorFlags & 0x20) != 0;
        public bool HeartDanger => (SensorFlags & 0x40) != 0;
        public bool FirmwareWalking => (SensorFlags & 0x80) != 0;

        public bool FsrA => (ButtonMask & 0x01) != 0;
        public bool FsrB => (ButtonMask & 0x02) != 0;

        public bool Calibrating => m_CalibTimer > 0f;
        public float PitchZero => m_HasZero ? m_PitchZero : 0f;
        public float CalibProgress => Mathf.Clamp01(1f - m_CalibTimer / Mathf.Max(0.01f, calibrateSeconds));

        /// <summary>最近一次操作的结果提示（HUD 显示用）</summary>
        public string StatusText { get; private set; } = "";
        /// <summary>提示显示到什么时候（Time.unscaledTime）</summary>
        public float StatusUntil { get; private set; }
        /// <summary>yaw 归零次数。手势层发现它变大就把自己的 yaw 基准重置到当前姿态</summary>
        public int YawZeroSeq { get; private set; }

        readonly object m_Gate = new object();
        float m_Deform, mPitch, mRoll, mYaw;
        int mAge = -1;
        int m_Step, m_Hr, m_Btn, m_Flags;
        long m_Strain;
        string mRaw = "";
        DateTime mLastPacket = DateTime.MinValue;

        float m_CalibTimer;
        bool m_CalibManual;
        readonly System.Collections.Generic.Queue<string> m_Commands = new System.Collections.Generic.Queue<string>();
        float m_PitchSum;
        int m_PitchCount;
        float m_PitchZero;
        bool m_HasZero;
        float m_NextStatusLog;

        static readonly Regex s_Force = new Regex("\"force\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);
        static readonly Regex s_Pitch = new Regex("\"pitch\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);
        static readonly Regex s_Roll = new Regex("\"roll\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);
        static readonly Regex s_Yaw = new Regex("\"yaw\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);
        static readonly Regex s_Age = new Regex("\"age\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);
        static readonly Regex s_Step = new Regex("\"step\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);
        static readonly Regex s_Hr = new Regex("\"hr\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);
        static readonly Regex s_Btn = new Regex("\"btn\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);
        static readonly Regex s_Flags = new Regex("\"flags\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);
        static readonly Regex s_Strain = new Regex("\"strain\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);

        void Start()
        {
            // 零点等传感器连上后再取（见 Update 里的 Connected 分支）
            StartCoroutine(PollLoop());
        }

        System.Collections.IEnumerator PollLoop()
        {
            while (true)
            {
                // 先把排队中的下行命令（yaw 归零、马达震动等）发出去
                string cmd = null;
                lock (m_Commands) { if (m_Commands.Count > 0) cmd = m_Commands.Dequeue(); }
                if (cmd != null)
                {
                    using (var creq = UnityWebRequest.Get("http://" + host + ":" + port + "/cmd?c=" + UnityWebRequest.EscapeURL(cmd)))
                    {
                        creq.timeout = 1;
                        yield return creq.SendWebRequest();
                    }
                    continue;
                }

                string url = "http://" + host + ":" + port + "/data";
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 1;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        ApplyJson(req.downloadHandler.text);
                    }
                }
                yield return new WaitForSecondsRealtime(1f / Mathf.Max(1f, pollHz));
            }
        }

        void Update()
        {
            // 调试 / 标定键放在最前面：传感器没连、没数据时也要能按（给提示），否则键位像「失灵」
            HandleCalibrationKeys();

            float p, r, y, d;
            int age;
            string raw;
            lock (m_Gate)
            {
                p = mPitch; r = mRoll; y = mYaw; d = m_Deform; age = mAge; raw = mRaw;
            }
            AgeMs = age;
            Raw = raw;
            StepCadence = m_Step;
            HeartRate = m_Hr;
            ButtonMask = m_Btn;
            SensorFlags = m_Flags;
            StrainRaw = m_Strain;
            bool wasConnected = Connected;
            Connected = age >= 0 && age < 800;
            BridgeAlive = Connected;

            if (Connected && !wasConnected)
            {
                Debug.Log("[RingMotion] 传感器已连接，把当前朝向定为 0°");
                SendCommand("y");   // 固件 yaw 归零：开机时手怎么拿就以哪为正面
                YawZeroSeq++;        // 让手势层的 yaw 基准也跟着重置
                // 连上就静默取一次零点（环竖直握在身前的时候连上最准）
                m_CalibTimer = calibrateSeconds;
                m_PitchSum = 0f;
                m_PitchCount = 0;
                m_CalibManual = false;
                ShowStatus("传感器已连接：正在取 pitch 零点，保持环竖直静止…", calibrateSeconds + 0.5f);
            }
            else if (!Connected && wasConnected)
                Debug.LogWarning("[RingMotion] 传感器断开（RingPulseBridge.exe 关了？）");

            if (Time.unscaledTime >= m_NextStatusLog)
            {
                m_NextStatusLog = Time.unscaledTime + 3f;
                if (Connected)
                    Debug.Log(string.Format("[RingMotion] deform={0:0.00} pitch={1:0.0}° yaw={2:0.0}° roll={3:0.0}°", d, p, y, r));
            }

            RawPitch = p;
            Roll = r;
            Deform = d;

            if (!Connected)
            {
                m_CalibTimer = 0f;   // 没数据就不该挂着「标定中」
                Pitch = 0f;
                Yaw = 0f;
                return;
            }

            // ---- pitch 零点标定 ----
            if (m_CalibTimer > 0f)
            {
                m_PitchSum += p;
                m_PitchCount++;
                m_CalibTimer -= Time.unscaledDeltaTime;
                if (m_CalibTimer <= 0f && m_PitchCount > 0)
                {
                    m_PitchZero = m_PitchSum / m_PitchCount;
                    m_HasZero = true;
                    Debug.Log("[RingMotion] pitch 零点 = " + m_PitchZero.ToString("0.0") + "°");
                    if (m_CalibManual)
                        ShowStatus("标定完成：pitch 零点 = " + m_PitchZero.ToString("0.0") + "°（raw " + p.ToString("0.0") + "°）", 3f);
                    m_CalibManual = false;
                }
                else if (m_CalibTimer <= 0f && m_PitchCount == 0)
                {
                    if (m_CalibManual) ShowStatus("标定失败：没有收到传感器数据，检查桥接是否在跑", 3f);
                    m_CalibManual = false;
                }
                Pitch = 0f;
            }
            else
            {
                Pitch = p - (m_HasZero ? m_PitchZero : 0f);
            }

            Yaw = y;

        }

        void HandleCalibrationKeys()
        {
            if (Input.GetKeyDown(recalibrateKey)) Recalibrate();
            if (Input.GetKeyDown(zeroYawKey)) ZeroYaw();
            if (Input.GetKeyDown(KeyCode.Escape)) SendCommand("z"); // 顺手把松手值+姿态归零（一般不用）
        }

        public void ShowStatus(string text, float seconds)
        {
            StatusText = text;
            StatusUntil = Time.unscaledTime + Mathf.Max(0.5f, seconds);
            Debug.Log("[RingMotion] " + text);
        }

        /// <summary>R：把「环竖直持于身前」重新定为 pitch 0°（1.2 秒平均，期间保持静止）</summary>
        public void Recalibrate()
        {
            if (!Connected)
            {
                ShowStatus("传感器未连接，标定无效：先开 RingPulseBridge（1_启动传感器桥接.bat）", 3f);
                return;
            }
            m_CalibTimer = calibrateSeconds;
            m_PitchSum = 0f;
            m_PitchCount = 0;
            m_CalibManual = true;
            ShowStatus("重新标定：保持环竖直静止 " + calibrateSeconds.ToString("0.0") + " 秒…", calibrateSeconds + 0.5f);
            Debug.Log("[RingMotion] 开始重新标定 pitch 零点");
        }

        /// <summary>Y：固件 yaw 归零 + 手势层 yaw 基准归零（视角立刻对准当前朝向，不跳）</summary>
        public void ZeroYaw()
        {
            SendCommand("y");
            YawZeroSeq++;
            ShowStatus(Connected ? "yaw 已归零：当前朝向记为正面" : "yaw 已归零（等传感器连上后生效）", 2.5f);
        }

        public void SendCommand(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return;
            lock (m_Commands) m_Commands.Enqueue(cmd);
        }

        void ApplyJson(string body)
        {
            if (string.IsNullOrEmpty(body)) return;

            float f = Parse(s_Force, body, 0f);
            float p = Parse(s_Pitch, body, 0f);
            float r = Parse(s_Roll, body, 0f);
            float y = Parse(s_Yaw, body, float.NaN);
            int age = (int)Parse(s_Age, body, -1f);

            int st = (int)Parse(s_Step, body, 0f);
            int hr = (int)Parse(s_Hr, body, 0f);
            int bt = (int)Parse(s_Btn, body, 0f);
            int fl = (int)Parse(s_Flags, body, 0f);
            long sr = (long)Parse(s_Strain, body, 0f);

            // 老桥接没有 yaw 字段：NaN 时保持 0
            if (float.IsNaN(y)) y = 0f;

            lock (m_Gate)
            {
                m_Deform = Mathf.Clamp01(f);
                mPitch = p;
                mRoll = r;
                mYaw = y;
                mAge = age;
                m_Step = st;
                m_Hr = hr;
                m_Btn = bt;
                m_Flags = fl;
                m_Strain = sr;
                mRaw = body;
                mLastPacket = DateTime.Now;
            }
        }

        static float Parse(Regex re, string s, float fallback)
        {
            var m = re.Match(s);
            if (!m.Success) return fallback;
            float v;
            if (float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return fallback;
        }
    }
}
