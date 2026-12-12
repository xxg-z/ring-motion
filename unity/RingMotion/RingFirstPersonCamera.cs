using UnityEngine;

namespace RingMotion
{
    /// <summary>
    /// 第一视角相机：位置 = 人物脚下 + 眼高，朝向 = 人物朝向（可加固定俯角）。
    /// 不做任何鼠标/摇杆输入、不加阻尼、不做头部跟随动画 —— 视角绝对稳定。
    /// 想要第三人称切换就把 firstPerson 关掉，用 distance/height 做跟随镜头。
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class RingFirstPersonCamera : MonoBehaviour
    {
        public Transform target;
        public RingPlayerDriver driver;

        [Header("第一视角")]
        public bool firstPerson = true;
        public float eyeHeight = 1.55f;
        public float forwardOffset = 0.16f;
        public float pitch = -3f;
        [Tooltip("眼高自动取 HeadTarget 骨骼高度（更贴合人物身高）")]
        public bool autoEyeHeight = true;

        [Header("第三人称（firstPerson 关闭时）")]
        public float distance = 3.2f;
        public float height = 1.9f;

        [Header("V 键切换第一/第三人称（方便看看 Ellen 和敌人）")]
        public KeyCode toggleViewKey = KeyCode.V;

        Camera m_Cam;
        bool m_Inited;

        void Awake()
        {
            m_Cam = GetComponent<Camera>();
            if (m_Cam != null) m_Cam.nearClipPlane = Mathf.Min(m_Cam.nearClipPlane, 0.08f);
        }

        public void Initialize(Transform t, RingPlayerDriver d)
        {
            target = t;
            driver = d;
            m_Inited = false;
            ResolveEyeHeight();
        }

        void ResolveEyeHeight()
        {
            if (!autoEyeHeight || target == null) { m_Inited = true; return; }
            Transform head = target.Find("HeadTarget");
            if (head == null)
            {
                foreach (var t in target.GetComponentsInChildren<Transform>())
                {
                    if (t.name.IndexOf("HeadTarget", System.StringComparison.OrdinalIgnoreCase) >= 0) { head = t; break; }
                }
            }
            if (head != null)
            {
                float y = head.position.y - target.position.y;
                if (y > 0.5f && y < 2.2f) eyeHeight = y + 0.02f;
            }
            m_Inited = true;
        }

        void LateUpdate()
        {
            if (Input.GetKeyDown(toggleViewKey))
            {
                firstPerson = !firstPerson;
                Debug.Log("[RingMotion] 视角切换: " + (firstPerson ? "第一人称" : "第三人称"));
            }

            if (target == null) return;
            if (!m_Inited) ResolveEyeHeight();

            float yaw = driver != null ? driver.Yaw : target.eulerAngles.y;
            Quaternion rot = Quaternion.Euler(firstPerson ? pitch : 6f, yaw, 0f);
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

            // 下蹲：眼高平滑压下去（3DGameKit 没有蹲姿动画，用户低头看自己会觉得“真的蹲了”）
            float crouch = driver != null ? driver.CrouchBlend : 0f;
            float eh = Mathf.Lerp(eyeHeight, Mathf.Max(0.75f, eyeHeight * 0.58f), crouch);

            if (firstPerson)
            {
                transform.position = target.position + Vector3.up * eh + fwd * forwardOffset;
            }
            else
            {
                transform.position = target.position + Vector3.up * (height - 0.6f * crouch) - fwd * distance;
            }
            transform.rotation = rot;
        }
    }
}
