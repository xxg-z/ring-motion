using System;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace RingGame
{
    /// <summary>
    /// 健身环数据接入层。
    /// 直接复用已有的 RingPulseBridge.exe（USB 串口 / WiFi-UDP 都行），
    /// 通过 http://127.0.0.1:8124/data 轮询拿 force / pitch / roll。
    /// 不需要改固件，也不需要马达。
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class RingLink : MonoBehaviour
    {
        [Header("桥接程序 RingPulseBridge.exe")]
        public string host = "127.0.0.1";
        public int httpPort = 8124;
        [Range(10, 90)] public float pollHz = 50f;

        [Header("标定（启动后自动取中点，把「竖直静止」定为 0）")]
        public float calibrateSeconds = 1.6f;
        public KeyCode recalibrateKey = KeyCode.R;

        // -------- 对外只读状态 --------
        public float Force { get; private set; }      // -1.6 .. 1.6，正=挤压
        public float Pitch { get; private set; }      // 度，已做角度连续化 + 零点归零
        public float Roll { get; private set; }
        public bool Connected { get; private set; }   // 800ms 内有新数据
        public string Source = "none";
        public int AgeMs = -1;
        public long Seq;
        public string LastRaw = "";

        public bool Calibrating => calibTimer > 0f;
        public float CalibrateProgress => Mathf.Clamp01(1f - calibTimer / Mathf.Max(0.01f, calibrateSeconds));

        readonly object gate = new object();
        float rForce, rPitch, rRoll;
        long rSeq;
        int rAge;
        string rSrc = "none", rRaw = "";
        DateTime lastPacket = DateTime.MinValue;

        Thread worker;
        volatile bool alive;

        float forceSmooth;
        float forceFloor = float.NaN, bucketMin = 999f, bucketT, relForce;
        public float ForceRaw { get; private set; }
        public float ForceFloor { get; private set; }
        bool hasZero;
        float zeroPitch, zeroRoll;
        float calibTimer;
        float[] pitchSamples, rollSamples;
        int sampleCount;
        float prevRawPitch, prevRawRoll, unwrappedPitch, unwrappedRoll;
        bool hasPrevRaw;
        float absPitch, absRoll, idleTimer;

        void Awake()
        {
            pitchSamples = new float[512];
            rollSamples = new float[512];
            alive = true;
            worker = new Thread(Loop) { IsBackground = true, Name = "RingLinkPoll" };
            worker.Start();
        }

        void OnDestroy() { alive = false; }
        void OnApplicationQuit() { alive = false; }

        void Update()
        {
            float f, p, r;
            string src, raw;
            int age;
            lock (gate)
            {
                f = rForce; p = rPitch; r = rRoll; src = rSrc; raw = rRaw;
                age = lastPacket == DateTime.MinValue ? -1 : (int)(DateTime.Now - lastPacket).TotalMilliseconds;
                Seq = rSeq;
            }
            AgeMs = age;
            Source = src;
            LastRaw = raw;
            Connected = age >= 0 && age < 800;

            // ---- 挤压量自动归零 ----
            // 实机上“握着环”本身就有 0.9 的预压力，直接当力用会一直触发发射/奔跑，
            // 所以这里跟踪一个缓慢上升的“地板值”，只用相对挤出的部分。
            bucketMin = Mathf.Min(bucketMin, f);
            bucketT += Time.unscaledDeltaTime;
            if (bucketT >= 0.4f)
            {
                forceFloor = float.IsNaN(forceFloor) ? bucketMin : Mathf.Min(bucketMin, forceFloor + 0.01f);
                bucketMin = 999f;
                bucketT = 0f;
            }
            if (float.IsNaN(forceFloor)) forceFloor = f;
            float span = Mathf.Max(0.25f, 1f - forceFloor);
            relForce = Mathf.Clamp(f - forceFloor, -1.6f, 1.6f) / span;

            forceSmooth = Mathf.Lerp(forceSmooth, relForce, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            Force = forceSmooth;
            ForceRaw = f;
            ForceFloor = forceFloor;

            if (!Connected) return;

            // ---- 角度连续化（roll 会跨 ±180° 跳变）----
            if (!hasPrevRaw) { prevRawPitch = p; prevRawRoll = r; hasPrevRaw = true; }
            unwrappedPitch += Mathf.DeltaAngle(prevRawPitch, p);
            unwrappedRoll += Mathf.DeltaAngle(prevRawRoll, r);
            prevRawPitch = p; prevRawRoll = r;

            // ---- 零点标定 ----
            if (calibTimer > 0f)
            {
                if (sampleCount < pitchSamples.Length)
                {
                    pitchSamples[sampleCount] = unwrappedPitch;
                    rollSamples[sampleCount] = unwrappedRoll;
                    sampleCount++;
                }
                calibTimer -= Time.unscaledDeltaTime;
                if (calibTimer <= 0f) FinishCalibration();
            }

            float zp = hasZero ? zeroPitch : 0f;
            float zr = hasZero ? zeroRoll : 0f;
            Pitch = Mathf.Lerp(Pitch, unwrappedPitch - zp, 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime));
            Roll = Mathf.Lerp(Roll, unwrappedRoll - zr, 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime));

            if (SafeInput.KeyDown(recalibrateKey)) Recalibrate();

            // 静止 1.2 秒后把当前姿态慢慢当成零点：这样“环放桌上角度不对”不会一直误触跳/攻击
            float motion = Mathf.Abs(Mathf.DeltaAngle(absPitch, unwrappedPitch)) + Mathf.Abs(Mathf.DeltaAngle(absRoll, unwrappedRoll));
            absPitch = unwrappedPitch; absRoll = unwrappedRoll;
            if (motion < 0.6f) idleTimer += Time.unscaledDeltaTime; else idleTimer = 0f;
            if (idleTimer > 1.2f) NudgeZero(0.25f * Time.unscaledDeltaTime);
        }

        /// <summary>把零点缓慢吸向当前姿态（抵消漂移）。amount 为每帧吸收比例，建议 0.001~0.02。</summary>
        public void NudgeZero(float amount)
        {
            if (!hasZero) return;
            float k = Mathf.Clamp01(amount);
            zeroPitch += (unwrappedPitch - zeroPitch) * k;
            zeroRoll += (unwrappedRoll - zeroRoll) * k;
        }

        public void Recalibrate()
        {
            sampleCount = 0;
            calibTimer = calibrateSeconds;
            Debug.Log("[RingLink] 开始重新标定：保持环竖直静止 " + calibrateSeconds + " 秒");
        }

        public void StartCalibrationIfNeeded()
        {
            if (!hasZero) { sampleCount = 0; calibTimer = calibrateSeconds; }
        }

        void FinishCalibration()
        {
            if (sampleCount < 8) { calibTimer = 0.4f; return; }
            zeroPitch = Median(pitchSamples, sampleCount);
            zeroRoll = Median(rollSamples, sampleCount);
            hasZero = true;
            sampleCount = 0;
            Debug.Log($"[RingLink] 标定完成 零点 pitch={zeroPitch:0.0} roll={zeroRoll:0.0}");
        }

        static float Median(float[] a, int n)
        {
            var tmp = new float[n];
            Array.Copy(a, tmp, n);
            Array.Sort(tmp);
            return tmp[n / 2];
        }

        // ---------------- 后台轮询 ----------------
        void Loop()
        {
            int sleep = Mathf.Max(8, Mathf.RoundToInt(1000f / Mathf.Max(10f, pollHz)));
            while (alive)
            {
                string json = null;
                try { json = HttpGet("/data"); }
                catch { }
                if (json != null)
                {
                    float f = Num(json, "force");
                    float p = Num(json, "pitch");
                    float r = Num(json, "roll");
                    long s = (long)Num(json, "seq");
                    string src = Str(json, "source");
                    if (s != rSeq)
                    {
                        lock (gate)
                        {
                            rForce = f; rPitch = p; rRoll = r; rSeq = s; rSrc = src;
                            rRaw = Str(json, "raw");
                            lastPacket = DateTime.Now;
                        }
                    }
                }
                Thread.Sleep(sleep);
            }
        }

        string HttpGet(string path)
        {
            using (var client = new TcpClient())
            {
                client.Connect(host, httpPort);
                using (var stream = client.GetStream())
                {
                    byte[] req = Encoding.ASCII.GetBytes(
                        "GET " + path + " HTTP/1.1\r\nHost: " + host + "\r\nConnection: close\r\n\r\n");
                    stream.Write(req, 0, req.Length);
                    stream.ReadTimeout = 300;
                    var sb = new StringBuilder(512);
                    var buf = new byte[4096];
                    try
                    {
                        int n;
                        while ((n = stream.Read(buf, 0, buf.Length)) > 0)
                        {
                            sb.Append(Encoding.UTF8.GetString(buf, 0, n));
                            if (sb.Length > 8192) break;
                        }
                    }
                    catch { }
                    string txt = sb.ToString();
                    int i = txt.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    return i >= 0 ? txt.Substring(i + 4) : txt;
                }
            }
        }

        static float Num(string json, string key)
        {
            int i = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (i < 0) return 0f;
            i = json.IndexOf(':', i) + 1;
            int j = i;
            while (j < json.Length && (char.IsDigit(json[j]) || json[j] == '-' || json[j] == '+' || json[j] == '.' || json[j] == 'e' || json[j] == 'E')) j++;
            float.TryParse(json.Substring(i, j - i), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float v);
            return v;
        }

        static string Str(string json, string key)
        {
            int i = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (i < 0) return "";
            i = json.IndexOf(':', i) + 1;
            int a = json.IndexOf('"', i) + 1;
            int b = json.IndexOf('"', a);
            return b > a ? json.Substring(a, b - a) : "";
        }
    }
}
