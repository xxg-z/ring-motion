using Gamekit3D;
using UnityEngine;

namespace RingMotion
{
    /// <summary>
    /// 把手势结果灌进 3DGameKit 的人物：
    ///   Move（腿部踏步步频）/ Jump / Crouch / Attack -> RingMotionInput -> PlayerInput
    ///   InteractA / InteractB                        -> RingMotionInput -> RingInteraction
    ///   心率告警                                     -> 前进降速（在 Gestures 里做完）+ HUD/RingInteraction 提示
    ///   转身                                         -> 直接旋人物朝向；相机永远锁在人物正前方
    /// 人物本身的跑跳、重力、攻击动作、动画状态机全部沿用 3DGameKit 原本的实现。
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class RingPlayerDriver : MonoBehaviour
    {
        public RingMotionGestures gestures;
        public PlayerController player;

        [Tooltip("下蹲时移动速度比例（3DGameKit 没有蹲姿动画，用降速 + 相机下沉代替）")]
        public float crouchSpeedFactor = 0.45f;

        /// <summary>人物朝向（度）。环控制时这是唯一权威角度。</summary>
        public float Yaw { get; private set; }
        public bool Ready => player != null && gestures != null;

        bool m_WasCombo;
        float m_CrouchBlend;

        public void Initialize(RingMotionGestures g, PlayerController p)
        {
            gestures = g;
            player = p;
            if (p != null) Yaw = p.transform.eulerAngles.y;
            m_CrouchBlend = 0f;
        }

        void Update()
        {
            if (!Ready)
            {
                RingMotionInput.Active = false;
                RingMotionInput.Clear();
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f) dt = 0.0166f;

            Yaw += gestures.TurnRate * dt;
            Yaw = Mathf.Repeat(Yaw + 180f, 360f) - 180f;

            m_CrouchBlend = Mathf.MoveTowards(m_CrouchBlend, gestures.Crouch ? 1f : 0f, dt * 6f);

            // ---- 数据通道（PlayerInput 每帧读）----
            RingMotionInput.Active = true;
            float speed = Mathf.Lerp(1f, crouchSpeedFactor, m_CrouchBlend);
            RingMotionInput.Move = new Vector2(0f, Mathf.Clamp01(gestures.Forward) * speed);
            RingMotionInput.Jump = gestures.Jump && !gestures.Crouch;   // 蹲着不跳
            RingMotionInput.Crouch = gestures.Crouch;
            if (gestures.Attack) RingMotionInput.AttackPulse = true;
            if (gestures.InteractA) RingMotionInput.InteractA = true;
            if (gestures.InteractB) RingMotionInput.InteractB = true;

            RingMotionInput.StepCadence = gestures.Cadence;
            RingMotionInput.HeartRate = gestures.HeartRate;
            RingMotionInput.HeartWarn = gestures.link != null && gestures.link.HeartWarn;
            RingMotionInput.HeartDanger = gestures.link != null && gestures.link.HeartDanger;

            // 自检：攻击动画一旦播起来，3DGameKit 会把法杖（meleeWeapon）激活，用它确认“真的砍出去了”
            bool combo = player.meleeWeapon != null && player.meleeWeapon.gameObject.activeSelf;
            if (combo && !m_WasCombo) Debug.Log("[RingMotion] 攻击动作已播放（法杖已挥出）");
            m_WasCombo = combo;
        }

        void LateUpdate()
        {
            if (!Ready) return;
            // 转身直接给到人物，第一视角要跟手；固定朝向也能防止视角自己漂
            var e = player.transform.eulerAngles;
            player.transform.rotation = Quaternion.Euler(e.x, Yaw, e.z);
        }

        /// <summary>下蹲混合值 0~1，相机用它压低眼高</summary>
        public float CrouchBlend => m_CrouchBlend;
    }
}
