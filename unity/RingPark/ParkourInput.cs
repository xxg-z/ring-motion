using UnityEngine;

namespace RingPark
{
    /// <summary>
    /// 健身环 → 跑酷指令。不使用马达，只读传感器。
    ///   左右倾斜 (roll)      → 横向变道（模拟量）
    ///   上抬     (pitch &lt;0)  → 跳跃
    ///   下压     (pitch &gt;0)  → 蹬地冲刺
    ///   挤压     (force)      → 猛冲砸墙 / 菜单确认（发射键）
    ///   左右晃动              → 超驱能量
    /// 键盘做兜底：A/D 或 ←/→ 变道，空格跳，S 冲刺，Enter/鼠标左键＝发射。
    /// </summary>
    public class ParkourInput : MonoBehaviour
    {
        public RingGame.RingLink link;

        [Header("阈值（度）")]
        public float steerFull = 38f;
        public float jumpPitch = -17f;     // 上抬
        public float boostPitch = 21f;     // 下压
        [Range(0.05f, 0.95f)] public float fireForce = 0.42f;

        public float Steer { get; private set; }          // -1 左 .. +1 右（roll 正=左，这里取反）
        public bool BoostHeld { get; private set; }
        public bool JumpPressed { get; private set; }
        public bool DashPressed { get; private set; }     // 挤压 / 发射键
        public bool ConfirmPressed { get; private set; }  // 菜单确认（挤压、Enter、空格、鼠标）

        public float RageEnergy { get; private set; }     // 0..1
        public bool RageReady => RageEnergy >= 1f;
        public bool RageActive { get; private set; }
        public float RageTimeLeft { get; private set; }

        // 给 UI 用的原始量
        public float Pitch => link != null ? link.Pitch : 0f;
        public float RollAngle => link != null ? link.Roll : 0f;
        public float Force => link != null ? link.Force : 0f;
        public bool Connected => link != null && link.Connected;

        float jumpCd, dashCd, lastPitch, pitchVel;
        bool jumpArmed = true, boostArmed = true, fireArmed = true;
        float boostLock;

        void Update()
        {
            float dt = Mathf.Max(0.0005f, Time.unscaledDeltaTime);
            JumpPressed = DashPressed = ConfirmPressed = false;

            float roll = link != null ? link.Roll : 0f;
            float pitch = link != null ? link.Pitch : 0f;
            float force = link != null ? link.Force : 0f;

            // ---- 横向：倾斜多少就走多快，带死区 ----
            float raw = Mathf.Clamp(-roll / Mathf.Max(1f, steerFull), -1f, 1f); // roll 正=左 → 取反
            float dead = Mathf.Abs(raw) < 0.14f ? 0f : raw;
            float target = Mathf.Sign(dead) * Mathf.Pow(Mathf.Abs(dead), 1.35f);
            Steer = Mathf.MoveTowards(Steer, target, dt * 7f);

            // ---- 上抬 = 跳 ----
            if (pitch < jumpPitch && jumpCd <= 0f && jumpArmed)
            {
                JumpPressed = true;
                jumpCd = 0.28f;
                jumpArmed = false;
            }
            if (pitch > jumpPitch * 0.4f) jumpArmed = true;

            // ---- 下压 = 蹬地冲刺（保持住持续加速）----
            BoostHeld = pitch > boostPitch;
            if (BoostHeld) boostLock = 0.25f;
            else boostLock = Mathf.Max(0f, boostLock - dt);

            // ---- 挤压 = 发射键 ----
            bool squeeze = force > fireForce;
            if (squeeze && fireArmed)
            {
                DashPressed = true;
                ConfirmPressed = true;
                dashCd = 0.20f;
                fireArmed = false;
            }
            if (!squeeze) fireArmed = true;

            // ---- 键盘兜底 ----
            bool kDash = SafeKeyDown(KeyCode.Return) || SafeKeyDown(KeyCode.KeypadEnter) ||
                         SafeKeyDown(KeyCode.LeftShift) || SafeMouseDown() ||
                         SafeKeyDown(KeyCode.Space);
            if (kDash)
            {
                DashPressed = true;
                ConfirmPressed = true;
            }
            if (SafeKeyDown(KeyCode.W) || SafeKeyDown(KeyCode.UpArrow)) JumpPressed = true;
            if (SafeKey(KeyCode.S) || SafeKey(KeyCode.DownArrow)) { BoostHeld = true; boostLock = 0.25f; }

            float ks = (SafeKey(KeyCode.D) || SafeKey(KeyCode.RightArrow) ? 1f : 0f) -
                       (SafeKey(KeyCode.A) || SafeKey(KeyCode.LeftArrow) ? 1f : 0f);
            if (Mathf.Abs(ks) > 0.01f) Steer = Mathf.MoveTowards(Steer, ks * 0.92f, dt * 5.5f);

            jumpCd = Mathf.Max(0f, jumpCd - dt);
            dashCd = Mathf.Max(0f, dashCd - dt);

            // ---- 超驱充能：使劲左右晃环 ----
            pitchVel = Mathf.Lerp(pitchVel, Mathf.Abs(pitch - lastPitch) / dt, 0.35f);
            lastPitch = pitch;
            float swing = Mathf.Abs(link != null ? link.Roll : 0f);
            bool shaking = pitchVel > 95f || swing > 34f && pitchVel > 55f;
            if (RageActive)
            {
                RageTimeLeft -= dt;
                if (RageTimeLeft <= 0f) { RageActive = false; RageEnergy = 0f; }
            }
            else if (shaking)
            {
                RageEnergy = Mathf.Min(1f, RageEnergy + dt * 0.30f);
                if (RageEnergy >= 1f) ActivateRage();
            }
            else
            {
                RageEnergy = Mathf.Max(0f, RageEnergy - dt * 0.02f);
            }
        }

        void ActivateRage()
        {
            RageActive = true;
            RageTimeLeft = 6.5f;
            RageEnergy = 1f;
        }

        public bool BoostWanted => BoostHeld || boostLock > 0f;

        static bool SafeMouseDown() { try { return Input.GetMouseButtonDown(0); } catch { return false; } }
        static bool SafeKey(KeyCode k) { try { return Input.GetKey(k); } catch { return false; } }
        static bool SafeKeyDown(KeyCode k) { try { return Input.GetKeyDown(k); } catch { return false; } }
    }
}
