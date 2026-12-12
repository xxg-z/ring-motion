using UnityEngine;

namespace RingGame
{
    /// <summary>
    /// Ring -> game actions (asymmetric thresholds, strict hysteresis).
    ///   turn left  : roll beyond 40 deg
    ///   turn right : roll beyond 60 deg
    ///   forward    : ring pressed down beyond 40 deg
    ///   jump       : ring lifted beyond 55 deg
    ///   fire       : squeeze sensor (attack in game, confirm on menus)
    ///   rage       : only violent two sided swings (>= 70 deg, fast) count
    /// </summary>
    [DefaultExecutionOrder(-190)]
    public class RingGestures : MonoBehaviour
    {
        public RingLink link;

        [Header("Turn: body-turn spike -> fixed 45 deg step")]
        public float turnThreshold = 40f;
        public float turnStepDegrees = 45f;
        public float turnSpikeDegrees = 12f;
        public float turnSpikeSpeed = 120f;
        public float turnSpikeMaxHold = 0.45f;
        public float turnSpikeRelease = 0.5f;
        public float turnSpikeCooldown = 0.7f;
        public float turnMaxPending = 90f;
        public float turnBaselineRate = 1.2f;
        public float turnFullExtra = 22f;
        [Range(0.3f, 0.95f)] public float turnReleaseRatio = 0.62f;

        [Header("Forward (ring pressed down)")]
        public float forwardThreshold = 40f;
        public float forwardFull = 72f;
        [Range(0.3f, 0.95f)] public float forwardReleaseRatio = 0.72f;

        [Header("Jump (ring lifted)")]
        public float jumpThreshold = 55f;
        [Range(0.3f, 0.95f)] public float jumpReleaseRatio = 0.7f;

        [Header("Turn speed (deg/s at full steer)")]
        public float turnRate = 105f;

        [Header("Signs (from calibration)")]
        public float steerSign = -1f;
        public float forwardSign = 1f;

        [Header("Feel")]
        public float steerSmoothing = 12f;
        public float forwardSmoothing = 9f;
        public float attackCooldown = 0.32f;
        [Range(0.05f, 0.6f)] public float fireThreshold = 0.5f;
        public float fireHoldTime = 0.08f;
        public float forceSmoothing = 18f;

        [Header("Rage (violent swings only)")]
        public float rageSwingAmplitude = 70f;
        public float rageMaxHalfCycle = 0.85f;
        public float rageMinAngularSpeed = 130f;
        public int rageSwingsToFull = 6;
        public float rageDecayPerSecond = 0.3f;
        public float rageIdleReset = 1.6f;

        [Header("Keyboard fallback")]
        public bool keyboardFallback = true;

        public float Steer { get; private set; }
        public float Forward { get; private set; }
        public bool Turning { get; private set; }
        public bool JumpHeld { get; private set; }
        public bool JumpPressed { get; private set; }
        public bool AttackPressed { get; private set; }
        public bool FirePressed { get; private set; }
        public float Energy { get; set; }
        public bool SteerInverted { get; private set; }
        public int RageSwings { get; private set; }
        public float PeakRoll { get { return m_PeakRoll; } }
        public float ActiveTurnThreshold { get; private set; }
        public float RollDegrees { get; private set; }
        public float RollSpeed { get; private set; }
        public int TurnSide { get; private set; }
        public float Dev { get; private set; }
        public float PendingYaw { get; private set; }
        public int LastFlickSide { get; private set; }
        public bool Flicked { get; private set; }

        public float ConsumeYaw(float maxDegrees)
        {
            if (Mathf.Abs(PendingYaw) < 0.01f) { PendingYaw = 0f; return 0f; }
            float step = Mathf.Sign(PendingYaw) * Mathf.Min(Mathf.Abs(PendingYaw), Mathf.Max(0.01f, maxDegrees));
            PendingYaw -= step;
            if (Mathf.Abs(PendingYaw) < 0.01f) PendingYaw = 0f;
            return step;
        }

        float steerSmooth, forwardSmooth, forceSmooth;
        float m_PeakRoll;
        bool prevJump, prevFire;
        float m_AttackReady;

        bool m_Turning;
        bool m_Forwarding;
        bool m_Jumping;
        float m_FlickReady;
        bool m_SpikeActive;
        int m_SpikeSign;
        float m_SpikeStart;
        float m_RollBase;

        float m_LegStartRoll, m_LegStartTime, m_LegPeakSpeed, m_LastSwingTime;
        float m_SqueezeTimer;
        int m_VelSign;
        float m_PrevRoll;

        void Awake() { if (link == null) link = FindObjectOfType<RingLink>(); }

        public void SetSigns(float steer, float fwd)
        {
            steerSign = steer >= 0f ? 1f : -1f;
            forwardSign = fwd >= 0f ? 1f : -1f;
            PlayerPrefs.SetFloat("RingGame.SteerSign", steerSign);
            PlayerPrefs.SetFloat("RingGame.ForwardSign", forwardSign);
            PlayerPrefs.Save();
        }

        public void LoadSigns()
        {
            if (PlayerPrefs.HasKey("RingGame.SteerSign")) steerSign = PlayerPrefs.GetFloat("RingGame.SteerSign");
            if (PlayerPrefs.HasKey("RingGame.ForwardSign")) forwardSign = PlayerPrefs.GetFloat("RingGame.ForwardSign");
        }

        void Start() { LoadSigns(); }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) dt = 0.0166f;

            bool online = link != null && link.Connected;
            float pitch = online ? link.Pitch * forwardSign : 0f;
            float roll = online ? link.Roll * steerSign : 0f;
            float force = online ? link.Force : 0f;
            RollDegrees = roll;

            // roll speed is used by both the flick detector and the rage meter
            float vel = online ? (roll - m_PrevRoll) / dt : 0f;
            m_PrevRoll = roll;
            RollSpeed = vel;

            // ---------------- turning: body-turn spike -> one 45 deg step ----------------
            float absRoll = Mathf.Abs(roll);
            m_PeakRoll = Mathf.Max(m_PeakRoll - dt * 18f, absRoll);
            ActiveTurnThreshold = turnThreshold;

            if (!online) { m_RollBase = roll; m_SpikeActive = false; }
            m_RollBase = Mathf.Lerp(m_RollBase, roll, 1f - Mathf.Exp(-turnBaselineRate * dt));
            float dev = roll - m_RollBase;
            Dev = dev;

            Flicked = false;
            if (online)
            {
                if (!m_SpikeActive)
                {
                    if (Mathf.Abs(dev) >= turnSpikeDegrees && Mathf.Abs(vel) >= turnSpikeSpeed &&
                        Time.unscaledTime >= m_FlickReady)
                    {
                        m_SpikeActive = true;
                        m_SpikeSign = dev < 0f ? -1 : 1;
                        m_SpikeStart = Time.unscaledTime;
                    }
                }
                else
                {
                    float age = Time.unscaledTime - m_SpikeStart;
                    if (age <= turnSpikeMaxHold && Mathf.Abs(dev) <= turnSpikeDegrees * turnSpikeRelease)
                    {
                        PendingYaw = Mathf.Clamp(PendingYaw + m_SpikeSign * turnStepDegrees, -turnMaxPending, turnMaxPending);
                        m_FlickReady = Time.unscaledTime + turnSpikeCooldown;
                        m_SpikeActive = false;
                        LastFlickSide = m_SpikeSign;
                        Flicked = true;
                        Debug.Log($"[Ring] turn step {m_SpikeSign} dev={dev:0.0} pending={PendingYaw:0}");
                    }
                    else if (age > turnSpikeMaxHold)
                    {
                        m_SpikeActive = false;
                    }
                }
            }

            float kb = 0f;
            if (keyboardFallback)
            {
                if (SafeInput.Key(KeyCode.A) || SafeInput.Key(KeyCode.LeftArrow)) kb -= 1f;
                if (SafeInput.Key(KeyCode.D) || SafeInput.Key(KeyCode.RightArrow)) kb += 1f;
            }

            TurnSide = PendingYaw < -0.5f ? -1 : (PendingYaw > 0.5f ? 1 : (kb < 0f ? -1 : (kb > 0f ? 1 : 0)));
            Turning = TurnSide != 0;
            steerSmooth = Mathf.Lerp(steerSmooth, kb, 1f - Mathf.Exp(-steerSmoothing * dt));
            Steer = Mathf.Clamp(steerSmooth, -1f, 1f);
            if (Mathf.Abs(Steer) < 0.02f) Steer = 0f;

            // ---------------- walk forward (ring pressed down) ----------------
            float fwdTarget = 0f;
            if (!m_Forwarding && pitch > forwardThreshold) m_Forwarding = true;
            else if (m_Forwarding && pitch < forwardThreshold * forwardReleaseRatio) m_Forwarding = false;
            if (m_Forwarding)
            {
                float v = Mathf.Clamp01((pitch - forwardThreshold) / Mathf.Max(4f, forwardFull - forwardThreshold));
                fwdTarget = Mathf.Lerp(0.6f, 1f, v);
            }
            if (keyboardFallback && (SafeInput.Key(KeyCode.W) || SafeInput.Key(KeyCode.UpArrow))) fwdTarget = 1f;
            forwardSmooth = Mathf.Lerp(forwardSmooth, fwdTarget, 1f - Mathf.Exp(-forwardSmoothing * dt));
            Forward = Mathf.Clamp01(forwardSmooth);

            // ---------------- jump (ring lifted) ----------------
            float up = -pitch;
            if (!m_Jumping && up > jumpThreshold) m_Jumping = true;
            else if (m_Jumping && up < jumpThreshold * jumpReleaseRatio) m_Jumping = false;
            bool jumpNow = m_Jumping || (keyboardFallback && SafeInput.Key(KeyCode.K));
            JumpHeld = jumpNow;
            JumpPressed = jumpNow && !prevJump;
            prevJump = jumpNow;

            // ---------------- fire / attack (squeeze) ----------------
            forceSmooth = Mathf.Lerp(forceSmooth, force, 1f - Mathf.Exp(-forceSmoothing * dt));
            bool over = forceSmooth > fireThreshold;
            m_SqueezeTimer = over ? m_SqueezeTimer + dt : 0f;
            bool squeezeNow = m_SqueezeTimer >= fireHoldTime;
            bool fireKey = SafeInput.KeyDown(KeyCode.Space) || SafeInput.KeyDown(KeyCode.Return) ||
                           SafeInput.KeyDown(KeyCode.KeypadEnter) || SafeInput.MouseDown(0);
            FirePressed = (squeezeNow && !prevFire) || fireKey;
            prevFire = squeezeNow;

            bool attackKey = SafeInput.KeyDown(KeyCode.J);
            bool attackNow = FirePressed || attackKey;
            AttackPressed = attackNow && Time.unscaledTime >= m_AttackReady;
            if (AttackPressed) m_AttackReady = Time.unscaledTime + attackCooldown;

            // ---------------- rage: violent two sided swings ----------------
            if (online)
            {
                int vsign = vel > 8f ? 1 : (vel < -8f ? -1 : 0);
                if (vsign != 0 && m_VelSign != 0 && vsign != m_VelSign)
                {
                    float amp = Mathf.Abs(roll - m_LegStartRoll);
                    float dur = Time.unscaledTime - m_LegStartTime;
                    if (amp >= rageSwingAmplitude && dur <= rageMaxHalfCycle && m_LegPeakSpeed >= rageMinAngularSpeed)
                    {
                        RageSwings++;
                        Energy = Mathf.Clamp01(Energy + 1f / Mathf.Max(2, rageSwingsToFull));
                        m_LastSwingTime = Time.unscaledTime;
                    }
                    m_LegStartRoll = roll;
                    m_LegStartTime = Time.unscaledTime;
                    m_LegPeakSpeed = 0f;
                }
                if (vsign != 0) m_VelSign = vsign;
                m_LegPeakSpeed = Mathf.Max(m_LegPeakSpeed, Mathf.Abs(vel));
                if (vsign == 0)
                {
                    m_LegStartRoll = roll;
                    m_LegStartTime = Time.unscaledTime;
                }
                if (Time.unscaledTime - m_LastSwingTime > rageIdleReset)
                {
                    RageSwings = 0;
                    m_VelSign = 0;
                }
            }
            else
            {
                RollSpeed = 0f;
            }

            bool swinging = Mathf.Abs(RollSpeed) > 45f;
            if (!swinging) Energy = Mathf.Clamp01(Energy - rageDecayPerSecond * dt * (Turning ? 0.4f : 1f));
        }

        public void ConsumeEnergy(float amount) { Energy = Mathf.Clamp01(Energy - amount); RageSwings = 0; }

        public void ToggleInvert()
        {
            steerSign = -steerSign;
            PlayerPrefs.SetFloat("RingGame.SteerSign", steerSign);
            PlayerPrefs.Save();
            SteerInverted = true;
        }

        public void ResetRageTracking()
        {
            RageSwings = 0;
            m_VelSign = 0;
            m_LegPeakSpeed = 0f;
            m_LegStartTime = Time.unscaledTime;
            m_LegStartRoll = link != null ? link.Roll * steerSign : 0f;
            m_PrevRoll = m_LegStartRoll;
            m_LastSwingTime = Time.unscaledTime;
        }
    }
}
