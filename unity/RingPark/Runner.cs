using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace RingPark
{
    /// <summary>用 Playables 直接揉合 Ellen 的 humanoid 动作（跑/跳/落地/待机/死亡），不依赖 Kit 的 Animator 状态机。</summary>
    public class ClipPlayer
    {
        Animator anim;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable[] plays;
        AnimationClip[] clips;
        float[] w, target, speeds;
        bool[] valid;
        int cur = -1;

        public ClipPlayer(Animator animator, AnimationClip[] clipsIn)
        {
            anim = animator;
            clips = clipsIn;
            int n = clipsIn != null ? clipsIn.Length : 0;
            graph = PlayableGraph.Create("RingParkClips");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            mixer = AnimationMixerPlayable.Create(graph, Mathf.Max(1, n));
            plays = new AnimationClipPlayable[Mathf.Max(1, n)];
            valid = new bool[Mathf.Max(1, n)];
            w = new float[Mathf.Max(1, n)];
            target = new float[Mathf.Max(1, n)];
            speeds = new float[Mathf.Max(1, n)];
            for (int i = 0; i < n; i++)
            {
                if (clipsIn[i] == null) { valid[i] = false; continue; }
                plays[i] = AnimationClipPlayable.Create(graph, clipsIn[i]);
                plays[i].SetApplyFootIK(false);
                graph.Connect(plays[i], 0, mixer, i);
                mixer.SetInputWeight(i, 0f);
                speeds[i] = 1f;
                valid[i] = true;
            }
            var output = AnimationPlayableOutput.Create(graph, "RingParkAnim", anim);
            output.SetSourcePlayable(mixer);
            graph.Play();
        }

        public void Play(int idx, float fade = 0.14f, bool restart = false)
        {
            if (idx < 0 || idx >= target.Length || !valid[idx]) return;
            for (int i = 0; i < target.Length; i++) target[i] = i == idx ? 1f : 0f;
            if (fade <= 0.001f)
            {
                for (int i = 0; i < target.Length; i++) w[i] = target[i];
            }
            if (restart && valid[idx])
            {
                plays[idx].SetTime(0.0);
                plays[idx].SetSpeed(1.0);
            }
            cur = idx;
        }

        public int Current => cur;

        public void SetSpeed(int idx, float s)
        {
            if (idx >= 0 && idx < speeds.Length) speeds[idx] = Mathf.Clamp(s, 0.02f, 2.5f);
        }

        public float TimeOf(int idx)
        {
            if (idx < 0 || idx >= plays.Length || !valid[idx]) return 0f;
            return (float)plays[idx].GetTime();
        }

        public float LengthOf(int idx)
        {
            if (clips == null || idx < 0 || idx >= clips.Length || clips[idx] == null) return 1f;
            return clips[idx].length;
        }

        public void Tick(float dt, float fade)
        {
            if (graph.IsValid()) graph.Evaluate(dt);
            for (int i = 0; i < w.Length; i++)
            {
                if (!valid[i]) continue;
                w[i] = Mathf.MoveTowards(w[i], target[i], dt / Mathf.Max(0.02f, fade));
                mixer.SetInputWeight(i, w[i]);
                if (clips[i] != null && clips[i].isLooping == false && w[i] > 0.01f)
                {
                    plays[i].SetSpeed(speeds[i]);
                }
            }
        }

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }

    /// <summary>跑酷主角：自动向前跑，倾斜变道，上抬跳，挤压砸墙。</summary>
    public class Runner : MonoBehaviour
    {
        public ParkourGame game;
        public ParkourInput input;
        public CharacterController cc;
        public Animator animator;
        public Transform model;

        public float baseSpeed = 9f;
        public float Speed { get; private set; }
        public bool Grounded { get; private set; }
        public bool Invincible { get; private set; }
        public bool Dashing => dashTimer > 0f;
        public bool Raging => input != null && input.RageActive;
        public float DistanceZ => transform.position.z;

        const int A_IDLE = 0, A_RUN = 1, A_JUMP = 2, A_LAND = 3, A_DEATH = 4, A_HIT = 5;

        public static readonly int CLIP_COUNT = 6;

        ClipPlayer cp;
        float vy, lateral, coyote, dashTimer, dashCd, landTimer, invuln, hitTimer, tilt;
        bool dead;
        Vector3 modelBase;
        TrailRenderer trail;

        public void Setup(Animator a, ClipPlayer player)
        {
            animator = a;
            cp = player;
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.updateMode = AnimatorUpdateMode.Normal;
            }
            if (model != null) modelBase = model.localPosition;
            cp.Play(A_IDLE, 0f, true);
        }

        public void ResetTo(Vector3 pos, float speed)
        {
            baseSpeed = speed;
            Speed = speed;
            vy = 0f;
            lateral = 0f;
            dashTimer = dashCd = landTimer = invuln = hitTimer = 0f;
            dead = false;
            transform.position = pos;
            transform.rotation = Quaternion.identity;
            if (cc != null)
            {
                cc.enabled = false;
                transform.position = pos;
                cc.enabled = true;
            }
            if (cp != null) { cp.Play(A_IDLE, 0f, true); cp.SetSpeed(A_RUN, 1f); }
            if (model != null) model.localPosition = modelBase;
            if (trail != null) trail.emitting = false;
        }

        public void AddTrail()
        {
            var go = new GameObject("Trail");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 1f, 0f);
            trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.35f;
            trail.startWidth = 0.45f;
            trail.endWidth = 0.02f;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(0.4f, 1f, 0.9f), 0f), new GradientColorKey(new Color(1f, 0.85f, 0.4f), 1f) },
                      new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = g;
            var mat = new Material(Shader.Find("Sprites/Default"));
            trail.material = mat;
            trail.emitting = false;
        }

        public void SetPoseIdle()
        {
            if (cp != null) { cp.Play(A_IDLE, 0.2f); cp.SetSpeed(A_IDLE, 1f); }
            if (model != null) model.localPosition = modelBase;
        }

        public void PlayDeath()
        {
            dead = true;
            if (cp != null) cp.Play(A_DEATH, 0.1f, true);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dead || game == null || !game.Playing) { SlowTick(dt); return; }

            // ---------------- 速度 ----------------
            float target = baseSpeed;
            if (input != null)
            {
                if (input.BoostWanted) target *= 1.42f;
                if (input.RageActive) target *= 1.28f;
            }
            if (dashTimer > 0f) target *= 1.65f;
            Speed = Mathf.Lerp(Speed, target, 1f - Mathf.Exp(-5.5f * dt));

            // ---------------- 横向 ----------------
            float steer = input != null ? input.Steer : 0f;
            float maxLat = 8.2f;
            lateral = Mathf.MoveTowards(lateral, steer * maxLat, dt * 46f);

            // ---------------- 跳跃 ----------------
            Grounded = cc != null && cc.isGrounded;
            if (Grounded) coyote = 0.12f; else coyote = Mathf.Max(0f, coyote - dt);

            if (input != null && input.JumpPressed && coyote > 0f && landTimer <= 0f)
            {
                vy = 9.2f;
                coyote = 0f;
                Grounded = false;
                if (cp != null) { cp.Play(A_JUMP, 0.08f, true); }
            }
            if (input != null && input.DashPressed && dashCd <= 0f)
            {
                dashTimer = 0.34f;
                dashCd = 0.62f;
                if (trail != null) trail.emitting = true;
            }

            vy -= 26f * dt;
            if (vy < -32f) vy = -32f;

            if (cc != null) cc.Move(new Vector3(lateral * dt, vy * dt, Speed * dt));
            else transform.position += new Vector3(lateral * dt, vy * dt, Speed * dt);

            Vector3 p = transform.position;
            if (p.x < -TrackBuilder.HalfLane) p.x = -TrackBuilder.HalfLane;
            if (p.x > TrackBuilder.HalfLane) p.x = TrackBuilder.HalfLane;
            transform.position = p;

            // 落地
            if (cc != null && cc.isGrounded && vy < -6f)
            {
                landTimer = 0.22f;
                if (cp != null) cp.Play(A_LAND, 0.05f, true);
            }

            timers(dt);

            // ---------------- 倾斜姿态 ----------------
            if (model != null)
            {
                float targetRoll = -Mathf.Clamp(lateral / maxLat, -1f, 1f) * 16f;
                float targetPitch = Mathf.Clamp(vy * 0.9f, -12f, 16f) * (Grounded ? 0f : 1f);
                tilt = Mathf.Lerp(tilt, targetRoll, 1f - Mathf.Exp(-9f * dt));
                var e = new Vector3(targetPitch, Mathf.Clamp(lateral / maxLat, -1f, 1f) * 8f, tilt);
                model.localRotation = Quaternion.Slerp(model.localRotation, Quaternion.Euler(e), 1f - Mathf.Exp(-12f * dt));
                float squash = landTimer > 0f ? Mathf.Lerp(1f, 0.82f, landTimer / 0.22f) : 1f;
                model.localPosition = modelBase + new Vector3(0f, 0f, 0f);
                model.localScale = Vector3.Lerp(model.localScale, new Vector3(1f / Mathf.Sqrt(squash), squash, 1f / Mathf.Sqrt(squash)), 1f - Mathf.Exp(-18f * dt));
            }

            // ---------------- 动画 ----------------
            if (cp != null)
            {
                if (Grounded && vy <= 0.5f && landTimer <= 0.001f && dashTimer <= 0f)
                {
                    if (cp.Current != A_RUN) cp.Play(A_RUN, 0.16f);
                }
                else if (!Grounded && cp.Current != A_JUMP && vy > 0.5f)
                {
                    spd(0.9f);
                }
                if (cp.Current == A_RUN) cp.SetSpeed(A_RUN, Mathf.Clamp(Speed / Mathf.Max(4f, baseSpeed) * 1.05f, 0.65f, 1.75f));
                if (cp.Current == A_LAND && cp.TimeOf(A_LAND) > cp.LengthOf(A_LAND) * 0.75f) { landTimer = 0f; cp.Play(A_RUN, 0.12f); }
                if (cp.Current == A_JUMP && Grounded && vy <= 0f) cp.Play(A_RUN, 0.12f);
            }

            if (input != null && input.RageActive)
            {
                if (trail != null) trail.emitting = true;
            }
            else if (trail != null && dashTimer <= 0f) trail.emitting = false;

            if (!Raging)
            {
                if (invuln > 0f) invuln -= dt;
            }
            Invincible = invuln > 0f || dashTimer > 0f || Raging;

            // ---------------- 掉下去 ----------------
            if (transform.position.y < -5f && game != null) game.OnFall();
        }

        void spd(float s) { if (cp != null) cp.SetSpeed(A_JUMP, s); }

        void SlowTick(float dt)
        {
            if (cp == null) return;
            if (!dead && transform.position.y < -5f && game != null) game.OnFall();
            cp.SetSpeed(A_RUN, 1f);
        }

        void timers(float dt)
        {
            dashTimer = Mathf.Max(0f, dashTimer - dt);
            dashCd = Mathf.Max(0f, dashCd - dt);
            landTimer = Mathf.Max(0f, landTimer - dt);
        }

        public void GrantInvuln(float t) { invuln = Mathf.Max(invuln, t); }
    }
}
