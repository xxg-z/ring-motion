using UnityEngine;

namespace RingGame
{
    /// <summary>
    /// Three step calibration: rest pose, full left, full right, press down.
    /// Detects which way is "left" and which way is "down" for this sensor mounting,
    /// then stores the signs in PlayerPrefs.
    /// </summary>
    [DefaultExecutionOrder(-185)]
    public class RingCalibration : MonoBehaviour
    {
        public RingLink link;
        public RingGestures gestures;

        public bool Active { get; private set; }
        public int Step { get; private set; }
        public float StepProgress { get; private set; }
        public string Prompt { get; private set; } = "";
        public string Warning { get; private set; } = "";
        public bool Done { get; private set; }

        static readonly float[] k_Duration = { 0f, 2.2f, 2.6f, 2.4f, 2.6f, 2.6f };
        const int k_LastStep = 5;

        float m_Timer;
        float m_LeftRoll, m_RightRoll, m_DownPitch, m_RestBack;
        bool m_HasLeft, m_HasRight, m_HasDown;

        public bool NeedsFirstRun { get { return !PlayerPrefs.HasKey("RingGame.SteerSign") || !PlayerPrefs.HasKey("RingGame.ForwardSign"); } }
        public bool QuickOnly { get; private set; }

        /// <summary>Vertical zero only: 2 s upright, saved directions are kept.</summary>
        public void BeginQuick()
        {
            Begin();
            QuickOnly = true;
            Prompt = "保持健身环竖直静止";
        }
        public void Begin()
        {
            Active = true;
            Done = false;
            QuickOnly = false;
            Step = 1;
            m_Timer = 0f;
            StepProgress = 0f;
            Warning = "";
            m_HasLeft = m_HasRight = m_HasDown = false;
            m_RestBack = 0f;
            if (gestures != null) gestures.ResetRageTracking();
            if (link != null) link.Recalibrate();
            Prompt = "保持环竖直静止";
        }

        public void Cancel() { Active = false; Done = true; }

        void Update()
        {
            if (!Active) return;
            float dt = Time.unscaledDeltaTime;
            m_Timer += dt;
            StepProgress = Mathf.Clamp01(m_Timer / k_Duration[Step]);

            if (Step == 2 && link != null && link.Connected)
            {
                float r = link.Roll;
                if (!m_HasLeft || Mathf.Abs(r) > Mathf.Abs(m_LeftRoll)) { m_LeftRoll = r; m_HasLeft = true; }
            }
            else if (Step == 3 && link != null && link.Connected)
            {
                m_RestBack = Mathf.Max(m_RestBack, Mathf.Abs(link.Roll));
            }
            else if (Step == 4 && link != null && link.Connected)
            {
                float r = link.Roll;
                if (!m_HasRight || Mathf.Abs(r) > Mathf.Abs(m_RightRoll)) { m_RightRoll = r; m_HasRight = true; }
            }
            else if (Step == 5 && link != null && link.Connected)
            {
                float p = link.Pitch;
                if (!m_HasDown || Mathf.Abs(p) > Mathf.Abs(m_DownPitch)) { m_DownPitch = p; m_HasDown = true; }
            }

            if (m_Timer >= k_Duration[Step]) NextStep();
        }

        void NextStep()
        {
            m_Timer = 0f;
            StepProgress = 0f;
            Step++;
            if (QuickOnly && Step >= 2) { Finish(); return; }
            if (Step == 2) { Prompt = "抱着环，身体向左转一下"; m_LeftRoll = 0f; }
            else if (Step == 3) { Prompt = "把环转回竖直静止"; m_RestBack = 0f; }
            else if (Step == 4) { Prompt = "抱着环，身体向右转一下"; m_RightRoll = 0f; }
            else if (Step == 5) { Prompt = "把环向下压到底，保持住"; m_DownPitch = 0f; }
            else if (Step > k_LastStep) Finish();
        }

        void Finish()
        {
            Active = false;
            Done = true;

            if (QuickOnly)
            {
                Warning = "";
                Debug.Log("[RingGame] vertical zero calibrated, saved directions kept");
                return;
            }

            if (link == null || !link.Connected)
            {
                Warning = "没有收到健身环数据，先用键盘测试模式";
                return;
            }
            bool leftOk = Mathf.Abs(m_LeftRoll) >= 4f;
            bool rightOk = Mathf.Abs(m_RightRoll) >= 4f;
            bool downOk = Mathf.Abs(m_DownPitch) >= 40f;
            bool opposite = leftOk && rightOk && Mathf.Sign(m_LeftRoll) != Mathf.Sign(m_RightRoll);

            if (!leftOk || !rightOk)
                Warning = "没检测到转身：抱着环把整个身体向左/右转一下";
            else if (!opposite)
                Warning = "左右两次转到了同一边，请按 C 重新标定";
            else if (!downOk)
                Warning = "向下压的幅度太小，请按 C 重新标定";
            else if (m_RestBack > 25f)
                Warning = "中间回竖直那步偏了 " + m_RestBack.ToString("0") + "°，建议按 C 重新标定";

            if (!leftOk || !rightOk || !opposite)
            {
                Debug.Log("[RingGame] calibration rejected: not enough motion, signs unchanged");
                return;
            }

            // "left" must produce a negative steer -> steerSign = -sign(leftRoll)
            float steerSign = -Mathf.Sign(m_LeftRoll);
            float forwardSign = downOk ? Mathf.Sign(m_DownPitch) : (gestures != null ? gestures.forwardSign : 1f);

            if (gestures != null)
            {
                gestures.steerSign = steerSign;
                gestures.forwardSign = forwardSign;
                gestures.SetSigns(steerSign, forwardSign);
            }
            Debug.Log($"[RingGame] calibration ok: leftRoll={m_LeftRoll:0.0} rightRoll={m_RightRoll:0.0} downPitch={m_DownPitch:0.0} -> steerSign={steerSign} forwardSign={forwardSign}");
        }
    }
}
