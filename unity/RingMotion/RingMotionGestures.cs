using UnityEngine;

namespace RingMotion
{
    /// <summary>
    /// 手势判定（全部带滞回，避免抖一下就触发）。
    ///
    /// v6 的新映射（对应这一版硬件）：
    ///   转身   = 环与身体平行、躯干左/右扭 -> yaw 超过死区 -> 按比例给转向速度
    ///   跳跃   = 环上旋（举过头顶 / 环口朝上）-> pitch 高
    ///   下蹲   = 环下旋（压到大腿前 / 环口朝下）-> pitch 低
    ///   行走   = 腿上 MPU 检测原地踏步 -> 步频 cadence -> 前进力度（不踏步就不走）
    ///   攻击   = 挤压 4 片应变片 -> deform 超过阈值
    ///   交互A  = FSR #1 按下（开开关 / 开门 / 按按钮）
    ///   交互B  = FSR #2 按下（关门 / 复位）
    ///
    /// 调试键：P 反 pitch / T 反 yaw / R 重新标定 pitch 零点 / Y yaw 归零
    /// </summary>
    [DefaultExecutionOrder(-250)]
    public class RingMotionGestures : MonoBehaviour
    {
        public RingSerialLink link;

        [Header("转身（yaw -> 转向速度）")]
        public float turnDeadZone = 28f;        // 小于这个角度不算转身（回退到 11-16 那一版）
        public float turnFullAngle = 70f;       // 到这个角度给满速
        public float turnRateMax = 95f;        // 满速 deg/s
        public float turnSmoothing = 9f;
        [Tooltip("静止时自动回中：偏移小于这个角度就慢慢把它当成 0（消除陀螺漂移）")]
        public float recenterAngle = 10f;
        public float recenterRate = 1.5f;

        [Header("跳跃（环上旋）")]
        public float jumpEnter = 38f;           // pitch 超过它开始跳
        public float jumpExit = 28f;            // 低于它松开

        [Header("下蹲（环下旋）")]
        public float crouchEnter = -32f;        // pitch 低于它开始蹲
        public float crouchExit = -22f;         // 高于它站起来

        [Header("行走（腿上 MPU 步频）")]
        [Tooltip("低于这个步频不算走（乱抖）")]
        public float walkMinCadence = 45f;
        [Tooltip("到这个步频时前进速度给满")]
        public float walkFullCadence = 110f;
        public float walkSmoothing = 9f;

        [Header("攻击（挤压应变片）")]
        public float attackThreshold = 0.45f;   // 0~1 挤压量
        public float attackRelease = 0.35f;
        public float attackCooldown = 0.28f;

        [Header("特殊键（两个 FSR）")]
        public float interactCooldown = 0.35f;

        [Header("方向（现场的左右/上下如果反了，按 P / T 就地切换）")]
        [Tooltip("pitch 方向：-1 表示上旋给负角、下旋给正角")]
        public float pitchSign = -1f;
        [Tooltip("yaw 方向：-1 表示躯干右扭给出负角")]
        public float yawSign = -1f;
        [Tooltip("roll 方向：把环像方向盘一样左右转时的方向")]
        public float rollSign = 1f;
        [Tooltip("把环左右转（roll）也算转身：两种手势取幅度大的那个")]
        public bool turnUseRoll = true;

        [Header("心率安全")]
        [Tooltip("危险心率时前进速度降到这个比例（0 = 完全停下）")]
        public float dangerSpeedFactor = 0.25f;
        [Tooltip("偏高心率时前进速度降到这个比例")]
        public float warnSpeedFactor = 0.7f;

        [Header("没插板子时的键盘兜底")]
        public bool keyboardFallback = true;
        public float keyboardTurnRate = 100f;

        // ---------- 对外输出 ----------
        public float TurnRate { get; private set; }   // deg/s，正=右转
        public float Forward { get; private set; }    // 0~1（已按心率降速）
        public bool Jump { get; private set; }
        public bool Crouch { get; private set; }
        public bool Attack { get; private set; }      // 单帧脉冲
        public bool InteractA { get; private set; }   // 单帧脉冲
        public bool InteractB { get; private set; }
        public bool Online => link != null && link.Connected;
        public float PitchUsed { get; private set; }
        public float YawUsed { get; private set; }
        public float SteerUsed { get; private set; }
        public int Cadence { get; private set; }
        public int HeartRate { get; private set; }
        public string StateText = "-";

        float m_TurnSmooth, m_WalkSmooth;
        float m_YawBias, m_RollBias;
        bool m_YawInit, m_RollInit;
        int m_YawSeq;
        bool m_Jumping, m_Crouching;
        float m_AttackReady, m_InteractReady;
        bool m_PrevFsrA, m_PrevFsrB;

        void Awake()
        {
            if (link == null) link = GetComponent<RingSerialLink>();
            if (link == null) link = FindObjectOfType<RingSerialLink>();
            LoadSigns();
        }

        void LoadSigns()
        {
            if (PlayerPrefs.HasKey("RingMotion.PitchSign.v2")) pitchSign = PlayerPrefs.GetFloat("RingMotion.PitchSign.v2");
            if (PlayerPrefs.HasKey("RingMotion.YawSign.v2")) yawSign = PlayerPrefs.GetFloat("RingMotion.YawSign.v2");
        }

        void SaveSigns()
        {
            PlayerPrefs.SetFloat("RingMotion.PitchSign.v2", pitchSign);
            PlayerPrefs.SetFloat("RingMotion.YawSign.v2", yawSign);
            PlayerPrefs.Save();
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) dt = 0.0166f;

            if (Input.GetKeyDown(KeyCode.P)) { pitchSign = -pitchSign; SaveSigns(); Debug.Log("[RingMotion] pitchSign -> " + pitchSign); }
            if (Input.GetKeyDown(KeyCode.T)) { yawSign = -yawSign; SaveSigns(); Debug.Log("[RingMotion] yawSign -> " + yawSign); }
            if (Input.GetKeyDown(KeyCode.G)) { rollSign = -rollSign; Debug.Log("[RingMotion] rollSign -> " + rollSign); }

            bool online = Online;
            float pitch = online ? link.Pitch * pitchSign : 0f;
            float yawRaw = online ? link.Yaw * yawSign : 0f;
            float rollRaw = online ? link.Roll * rollSign : 0f;

            // Y 键归零 / 刚接上传感器：把当前姿态直接当成新的 0 点
            if (link != null && link.YawZeroSeq != m_YawSeq)
            {
                m_YawSeq = link.YawZeroSeq;
                m_YawBias = yawRaw;
                m_RollBias = rollRaw;
                m_YawInit = true;
                m_RollInit = true;
            }
            if (online && !m_YawInit)
            {
                m_YawBias = yawRaw;
                m_RollBias = rollRaw;
                m_YawInit = true;
                m_RollInit = true;
            }
            else if (!online) { m_YawInit = false; m_RollInit = false; }

            // 陀螺零漂自消化
            float yawDev = yawRaw - m_YawBias;
            if (Mathf.Abs(yawDev) < recenterAngle)
                m_YawBias = Mathf.Lerp(m_YawBias, yawRaw, 1f - Mathf.Exp(-recenterRate * dt));
            float yaw = yawRaw - m_YawBias;

            // roll 也做一个零点和回中（把环左右转）
            float rollDev = Mathf.DeltaAngle(m_RollBias, rollRaw);
            if (Mathf.Abs(rollDev) < recenterAngle)
                m_RollBias = Mathf.LerpAngle(m_RollBias, rollRaw, 1f - Mathf.Exp(-recenterRate * dt));
            rollDev = Mathf.DeltaAngle(m_RollBias, rollRaw);

            // 转向量：躯干拧（yaw）和把环左右转（roll）都认，取幅度大的那个
            float steerAngle = yaw;
            if (turnUseRoll && Mathf.Abs(rollDev) > Mathf.Abs(yaw)) steerAngle = rollDev;

            float deform = online ? link.Deform : 0f;
            int cadence = online ? link.StepCadence : 0;
            PitchUsed = pitch;
            YawUsed = yaw;
            SteerUsed = steerAngle;
            Cadence = cadence;
            Attack = false;
            InteractA = false;
            InteractB = false;
            m_AttackReady -= dt;
            m_InteractReady -= dt;

            // ---------------- 心率 ----------------
            HeartRate = online ? link.HeartRate : 0;
            bool hrWarn = online && link.HeartWarn;
            bool hrDanger = online && link.HeartDanger;

            // ---------------- 转身 ----------------
            float targetRate = 0f;
            if (online)
            {
                float a = Mathf.Abs(steerAngle);
                if (a > turnDeadZone)
                {
                    float t = Mathf.Clamp01((a - turnDeadZone) / Mathf.Max(1f, turnFullAngle - turnDeadZone));
                    targetRate = Mathf.Sign(steerAngle) * t * turnRateMax;
                }
            }
            if (keyboardFallback)
            {
                float k = 0f;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) k -= 1f;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) k += 1f;
                if (Mathf.Abs(k) > 0.01f) targetRate = k * keyboardTurnRate;
            }
            m_TurnSmooth = Mathf.Lerp(m_TurnSmooth, targetRate, 1f - Mathf.Exp(-turnSmoothing * dt));
            TurnRate = m_TurnSmooth;

            // ---------------- 行走（踏步 -> 前进）----------------
            float walkTarget = 0f;
            if (online && cadence >= walkMinCadence)
            {
                walkTarget = Mathf.InverseLerp(walkMinCadence, walkFullCadence, cadence);
                walkTarget = Mathf.Clamp(walkTarget, 0.25f, 1f);
            }
            if (keyboardFallback && Input.GetKey(KeyCode.W)) walkTarget = Mathf.Max(walkTarget, 1f);
            m_WalkSmooth = Mathf.Lerp(m_WalkSmooth, walkTarget, 1f - Mathf.Exp(-walkSmoothing * dt));

            // 心率降速：偏高 0.7，危险 0.25
            float hrFactor = hrDanger ? dangerSpeedFactor : (hrWarn ? warnSpeedFactor : 1f);
            Forward = Mathf.Clamp01(m_WalkSmooth * hrFactor);

            // ---------------- 跳跃（上旋）----------------
            if (!m_Jumping)
            {
                if (online && pitch > jumpEnter) { m_Jumping = true; Debug.Log("[RingMotion] 手势: 上旋 -> 跳跃 (pitch " + pitch.ToString("0") + "°)"); }
                else if (keyboardFallback && Input.GetKey(KeyCode.Space)) m_Jumping = true;
            }
            else
            {
                bool ringStillUp = online && pitch > jumpExit;
                bool keyDown = keyboardFallback && Input.GetKey(KeyCode.Space);
                if (!ringStillUp && !keyDown) m_Jumping = false;
            }
            Jump = m_Jumping;

            // ---------------- 下蹲（下旋）----------------
            if (!m_Crouching)
            {
                if (online && pitch < crouchEnter) { m_Crouching = true; Debug.Log("[RingMotion] 手势: 下旋 -> 下蹲 (pitch " + pitch.ToString("0") + "°)"); }
                else if (keyboardFallback && Input.GetKey(KeyCode.S)) m_Crouching = true;
            }
            else
            {
                bool ringStillDown = online && pitch < crouchExit;
                bool keyDown = keyboardFallback && Input.GetKey(KeyCode.S);
                if (!ringStillDown && !keyDown) m_Crouching = false;
            }
            Crouch = m_Crouching;

            // ---------------- 攻击（挤压应变片）----------------
            if (deform >= attackThreshold && m_AttackReady <= 0f)
            {
                Attack = true;
                m_AttackReady = attackCooldown;
                Debug.Log("[RingMotion] 手势: 挤压 -> 攻击 (deform " + deform.ToString("0.00") + ")");
                if (link != null && link.Connected) link.SendCommand("V150,110");
            }
            if (keyboardFallback && Input.GetMouseButtonDown(0) && m_AttackReady <= 0f)
            {
                Attack = true;
                m_AttackReady = attackCooldown;
            }

            // ---------------- 特殊键（两个 FSR，取上升沿）----------------
            bool fsrA = online && link.FsrA;
            bool fsrB = online && link.FsrB;
            if (fsrA && !m_PrevFsrA && m_InteractReady <= 0f)
            {
                InteractA = true;
                m_InteractReady = interactCooldown;
                Debug.Log("[RingMotion] 手势: FSR A -> 交互/开");
                if (link != null && link.Connected) link.SendCommand("O");   // 右马达轻震一下
            }
            if (fsrB && !m_PrevFsrB && m_InteractReady <= 0f)
            {
                InteractB = true;
                m_InteractReady = interactCooldown;
                Debug.Log("[RingMotion] 手势: FSR B -> 取消/关");
                if (link != null && link.Connected) link.SendCommand("L120,70");
            }
            m_PrevFsrA = fsrA;
            m_PrevFsrB = fsrB;

            if (keyboardFallback)
            {
                if (Input.GetKeyDown(KeyCode.E) && m_InteractReady <= 0f) { InteractA = true; m_InteractReady = interactCooldown; }
                if (Input.GetKeyDown(KeyCode.Q) && m_InteractReady <= 0f) { InteractB = true; m_InteractReady = interactCooldown; }
            }

            // ---------------- 状态文本 ----------------
            string st;
            if (hrDanger) st = "心率危险";
            else if (m_Jumping) st = "跳跃";
            else if (m_Crouching) st = "下蹲";
            else if (m_WalkSmooth > 0.2f) st = (cadence > 0 ? ("行走 " + cadence + "步/分") : "行走");
            else if (Mathf.Abs(TurnRate) > 5f) st = TurnRate > 0 ? "右转" : "左转";
            else st = "站立";
            StateText = st;
        }
    }
}
