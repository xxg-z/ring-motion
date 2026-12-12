using System.Collections.Generic;
using Gamekit3D;
using UnityEngine;

namespace RingMotion
{
    /// <summary>
    /// 两个 FSR（特殊键）在 3D Game Kit 里怎么落地：
    ///
    /// 3D Game Kit 的开关/门/踏板绝大多数是 InteractOnTrigger 派生组件，
    /// 玩家走进触发区就自动执行，本身没有“按键”概念。为了真的让 FSR 有作用，
    /// 这里做一个“交互查询器”：
    ///   FSR A（开）: 在玩家前方/周围 3.5m 内找最近的交互物
    ///                - InteractOnButton（按钮类）→ 直接 Invoke 它的 OnButtonPress
    ///                - InteractOnTrigger（触发类）→ SendMessage("ExecuteOnEnter")
    ///   FSR B（关）: 对同一个目标 SendMessage("ExecuteOnExit")
    ///                （门/开关的执行器是 Animator/UnityEvent，Exit 事件就是“关”）
    ///
    /// 这样场景里已有的门、开关、按钮全都能用，不用改任何一个 prefab。
    /// 屏幕左下角会显示当前对准的交互物名字，方便确认“有没有对上”。
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class RingInteraction : MonoBehaviour
    {
        public RingMotionGestures gestures;
        public Transform player;

        [Header("搜索范围")]
        public float radius = 3.5f;
        [Tooltip("优先选玩家正前方的物体（点积大于这个值）")]
        public float forwardBias = 0.5f;

        [Header("提示")]
        public bool showTarget = true;

        public string TargetName { get; private set; } = "";
        public bool HasTarget => m_Target != null;

        Collider m_Target;
        readonly Collider[] m_Buf = new Collider[64];
        float m_NextScan;

        public void Initialize(RingMotionGestures g, Transform p)
        {
            gestures = g;
            player = p;
            m_Target = null;
        }

        void Update()
        {
            if (player == null || gestures == null || !RingMotionInput.Active)
            {
                TargetName = "";
                return;
            }

            if (Time.unscaledTime >= m_NextScan)
            {
                m_NextScan = Time.unscaledTime + 0.15f;
                Scan();
            }

            if (RingMotionInput.InteractA)
            {
                RingMotionInput.InteractA = false;
                FireA();
            }
            if (RingMotionInput.InteractB)
            {
                RingMotionInput.InteractB = false;
                FireB();
            }
        }

        void Scan()
        {
            Vector3 center = player.position + Vector3.up * 1.0f;
            int n = Physics.OverlapSphereNonAlloc(center, radius, m_Buf, ~0, QueryTriggerInteraction.Collide);

            Collider best = null;
            float bestScore = float.MaxValue;
            Vector3 fwd = player.forward;

            for (int i = 0; i < n; i++)
            {
                var c = m_Buf[i];
                if (c == null || c.transform.IsChildOf(player)) continue;

                var btn = c.GetComponent<InteractOnButton>();
                var trig = c.GetComponent<InteractOnTrigger>();
                if (btn == null && trig == null) continue;

                Vector3 to = c.bounds.center - player.position;
                to.y = 0f;
                float d = to.magnitude;
                float dot = d > 0.01f ? Vector3.Dot(to.normalized, fwd) : 1f;

                // 距离为主，正前方加分
                float score = d - (dot > forwardBias ? 1.5f : 0f);
                if (score < bestScore) { bestScore = score; best = c; }
            }

            if (best != m_Target)
            {
                m_Target = best;
                TargetName = best != null ? CleanName(best.name) : "";
                if (best != null) Debug.Log("[RingInteraction] 交互目标 -> " + TargetName);
            }
        }

        static string CleanName(string n)
        {
            return n.Replace("(Clone)", "").Trim();
        }

        void FireA()
        {
            if (m_Target == null) { Debug.Log("[RingInteraction] FSR A：附近没有可交互物"); return; }

            var btn = m_Target.GetComponent<InteractOnButton>();
            if (btn != null)
            {
                if (btn.OnButtonPress != null) btn.OnButtonPress.Invoke();
                Debug.Log("[RingInteraction] FSR A：按下按钮 " + TargetName);
                SendHaptic("O");
                return;
            }

            // InteractOnTrigger 的 ExecuteOnEnter 是 protected virtual，SendMessage 能调到
            m_Target.SendMessage("ExecuteOnEnter", m_Target, SendMessageOptions.DontRequireReceiver);
            Debug.Log("[RingInteraction] FSR A：触发 " + TargetName);
            SendHaptic("O");
        }

        void FireB()
        {
            if (m_Target == null) { Debug.Log("[RingInteraction] FSR B：附近没有可交互物"); return; }
            m_Target.SendMessage("ExecuteOnExit", m_Target, SendMessageOptions.DontRequireReceiver);
            Debug.Log("[RingInteraction] FSR B：关闭/复位 " + TargetName);
            SendHaptic("L120,70");
        }

        void SendHaptic(string cmd)
        {
            if (gestures != null && gestures.link != null && gestures.link.Connected)
                gestures.link.SendCommand(cmd);
        }
    }
}
