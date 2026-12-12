using System.Collections.Generic;
using UnityEngine;

namespace RingPark
{
    /// <summary>跑酷主控：标题 → 每关初始界面 → 倒计时 → 闯关 → 过关/失败 → 下一关/重来。</summary>
    public class ParkourGame : MonoBehaviour
    {
        public ParkourPalette palette;
        public RingGame.RingLink link;
        public ParkourInput input;
        public ParkourUI ui;

        public enum State { Title, Intro, Countdown, Playing, Failed, Cleared, Win }
        public State state = State.Title;
        public bool Playing => state == State.Playing;

        public List<LevelDef> levels;
        public int LevelIndex => levelIndex;
        public LevelDef Level => levels != null && levelIndex < levels.Count ? levels[levelIndex] : null;
        public int Hearts => hearts;
        public int MaxHearts => maxHearts;
        public int Crystals => crystals;
        public int Breaks => breaks;
        public int RunScore => runScore;
        public float TimeLeft => timeLeft;
        public float Elapsed => elapsed;
        public int BestScore => bestScore;
        public int BestLevel => bestLevel;
        public float LevelProgress { get; private set; }
        public float PlayerSpeed => runner != null ? runner.Speed : 0f;
        public float StateTimer => stateTimer;
        public string FailReason { get; private set; }
        public bool TookDamage => tookDamage;

        int levelIndex;
        TrackBuilder track;
        Transform holder;
        Runner runner;
        ClipPlayer clipPlayer;
        ChaseCam chase;
        Camera cam;
        Light sun;
        Transform stageRoot;

        public int maxHearts = 3;
        int hearts = 3;
        float timeLeft, elapsed, stateTimer;
        int crystals, breaks, runScore, levelStartScore;
        bool tookDamage;
        int bestScore, bestLevel = 1;
        float hudDirty;

        void Start()
        {
            if (palette == null) palette = Resources.Load<ParkourPalette>("RingPark/ParkourPalette");
            levels = LevelDef.All();
            bestScore = PlayerPrefs.GetInt("RingPark.Best", 0);
            bestLevel = PlayerPrefs.GetInt("RingPark.BestLevel", 1);

            BuildStage();
            BuildLevel(0);
            state = State.Title;
            stateTimer = 0f;
            if (chase != null) { chase.orbit = true; }
            if (ui != null) ui.ShowTitle(bestScore, bestLevel, levels.Count);
            if (runner != null) runner.SetPoseIdle();
        }

        void OnDestroy()
        {
            if (clipPlayer != null) clipPlayer.Dispose();
        }

        // ------------------------------------------------------------ 舞台
        void BuildStage()
        {
            stageRoot = new GameObject("Stage").transform;
            stageRoot.SetParent(transform, false);

            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(stageRoot, false);
            cam = camGo.AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.fieldOfView = 58f;
            cam.nearClipPlane = 0.15f;
            cam.farClipPlane = 900f;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();
            chase = camGo.AddComponent<ChaseCam>();

            var lightGo = new GameObject("Sun");
            lightGo.transform.SetParent(stageRoot, false);
            sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.2f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(stageRoot, false);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.shadows = LightShadows.None;
            fill.intensity = 0.35f;
            fill.color = new Color(0.62f, 0.78f, 0.95f);
            fill.transform.rotation = Quaternion.Euler(20f, 150f, 0f);
        }

        // ------------------------------------------------------------ 关卡
        void BuildLevel(int idx)
        {
            levelIndex = Mathf.Clamp(idx, 0, levels.Count - 1);
            var lv = levels[levelIndex];

            if (clipPlayer != null) { clipPlayer.Dispose(); clipPlayer = null; }
            if (runner != null) Destroy(runner.gameObject);
            if (track != null) track.Destroy();

            // 关卡容器
            if (holder != null) Destroy(holder.gameObject);
            holder = new GameObject("Level_" + (levelIndex + 1)).transform;
            holder.SetParent(transform, false);

            track = new TrackBuilder();
            track.Build(lv, holder, palette, 20261116 + levelIndex * 917);
            track.EnsureCrystals(lv.needCrystals + 8);
            track.EnsureWalls(lv.needBreaks + 1);

            if (sun != null) { sun.color = lv.sunColor; sun.intensity = lv.sunIntensity; }

            CreateRunner();

            hearts = maxHearts;
            crystals = 0;
            breaks = 0;
            tookDamage = false;
            elapsed = 0f;
            timeLeft = lv.timeLimit;
            levelStartScore = runScore;
            LevelProgress = 0f;
            FailReason = "";

            if (chase != null)
            {
                chase.target = runner != null ? runner.transform : null;
                chase.orbit = false;
                chase.Snap();
            }
        }

        void CreateRunner()
        {
            var go = new GameObject("Runner");
            go.layer = 2;   // Ignore Raycast：追尾相机的防穿墙射线不碰自己
            go.transform.SetParent(transform, false);
            go.transform.position = track.spawn;

            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.72f;
            cc.radius = 0.34f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.slopeLimit = 62f;
            cc.stepOffset = 0.45f;
            cc.skinWidth = 0.03f;

            GameObject model = null;
            Animator animator = null;
            if (palette != null && palette.ellenModel != null)
            {
                model = Instantiate(palette.ellenModel);
                model.name = "Ellen";
                model.transform.SetParent(go.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * 1.0f;
                animator = model.GetComponentInChildren<Animator>();
                if (animator == null) animator = model.AddComponent<Animator>();
                if (animator.avatar == null && palette.ellenAvatar != null) animator.avatar = palette.ellenAvatar;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            if (animator != null && palette != null)
            {
                var clips = new AnimationClip[Runner.CLIP_COUNT];
                clips[0] = palette.clipIdle;
                clips[1] = palette.clipRun;
                clips[2] = palette.clipJump;
                clips[3] = palette.clipLand;
                clips[4] = palette.clipDeath;
                clips[5] = palette.clipHit;
                clipPlayer = new ClipPlayer(animator, clips);
            }

            runner = go.AddComponent<Runner>();
            runner.game = this;
            runner.input = input;
            runner.cc = cc;
            runner.model = model != null ? model.transform : go.transform;
            runner.Setup(animator, clipPlayer);
            runner.AddTrail();
            runner.ResetTo(track.spawn, levels[levelIndex].baseSpeed);
        }

        // ------------------------------------------------------------ 状态流转
        void Update()
        {
            float dt = Time.deltaTime;
            stateTimer += dt;

            if (track != null) track.Tick(Time.time);

            if (input != null && link != null && !link.Connected && state == State.Title)
                link.StartCalibrationIfNeeded();

            switch (state)
            {
                case State.Title:
                    if (stateTimer > 0.5f && Fire()) BeginIntro(0);
                    break;

                case State.Intro:
                    if (stateTimer > 0.35f && Fire()) StartCountdown();
                    break;

                case State.Countdown:
                    if (stateTimer > 1.9f)
                    {
                        state = State.Playing;
                        elapsed = 0f;
                        if (ui != null) ui.HideCards();
                        if (chase != null) chase.Snap();
                    }
                    break;

                case State.Playing:
                    TickPlay(dt);
                    break;

                case State.Failed:
                    if (stateTimer > 0.45f && Fire()) BeginIntro(levelIndex);
                    break;

                case State.Cleared:
                    if (stateTimer > 0.45f && Fire())
                    {
                        if (levelIndex + 1 < levels.Count) BeginIntro(levelIndex + 1);
                        else DoWin();
                    }
                    break;

                case State.Win:
                    if (stateTimer > 0.6f && Fire())
                    {
                        runScore = 0;
                        bestScore = Mathf.Max(bestScore, PlayerPrefs.GetInt("RingPark.Best", 0));
                        BeginIntro(0);
                    }
                    break;
            }

            if (chase != null) chase.SpeedFactor = runner != null ? Mathf.Clamp01(runner.Speed / 18f) : 0f;
        }

        bool Fire()
        {
            return input != null && input.ConfirmPressed;
        }

        public void BeginIntro(int idx)
        {
            BuildLevel(idx);
            state = State.Intro;
            stateTimer = 0f;
            if (chase != null) { chase.orbit = true; chase.Snap(); }
            if (ui != null) ui.ShowIntro(Level, runScore, bestScore);
        }

        void StartCountdown()
        {
            state = State.Countdown;
            stateTimer = 0f;
            if (ui != null) ui.ShowCountdown();
            if (chase != null) { chase.orbit = false; chase.Snap(); }
            if (runner != null) runner.ResetTo(track.spawn, levels[levelIndex].baseSpeed);
        }

        void TickPlay(float dt)
        {
            var lv = levels[levelIndex];
            elapsed += dt;
            if (lv.timeLimit > 0f)
            {
                timeLeft -= dt;
                if (timeLeft <= 0f) { DoFail("时间到，没能抵达终点"); return; }
            }

            if (runner == null) return;
            Vector3 p = runner.transform.position;
            LevelProgress = Mathf.Clamp01(p.z / Mathf.Max(1f, track.finishZ));

            CheckHazards(p);
            CheckCrystals(p);

            if (p.z >= track.finishZ)
            {
                var missing = MissingGoals();
                if (missing != null) DoFail(missing);
                else DoClear();
            }
        }

        void CheckHazards(Vector3 p)
        {
            for (int i = 0; i < track.hazards.Count; i++)
            {
                var h = track.hazards[i];
                if (h.broken || h.go == null) continue;
                if (Mathf.Abs(p.z - h.z) > h.halfDepth + 0.5f) continue;
                float dx = Mathf.Abs(p.x - h.x);
                if (dx > h.halfWidth + 0.30f) continue;

                if (h.kind == HazardKind.Hurdle)
                {
                    if (p.y > h.topY - 0.42f) continue;   // 跳过去了
                    Break(h, false);
                    Damage("撞上了石头");
                }
                else if (h.kind == HazardKind.Wall)
                {
                    if (runner.Invincible || runner.Raging)
                    {
                        Break(h, true);
                        GrantBreakScore();
                        continue;
                    }
                    Break(h, false);
                    Damage("撞上石障（挤压环可撞碎）");
                }
                else
                {
                    if (runner.Invincible) continue;
                    Damage("被移动石块撞到");
                    Vector3 pos = runner.transform.position;
                    pos.x = Mathf.Clamp(pos.x + (pos.x >= h.x ? 1.8f : -1.8f), -TrackBuilder.HalfLane, TrackBuilder.HalfLane);
                    runner.transform.position = pos;
                }
            }
        }

        void Break(Hazard h, bool byPlayer)
        {
            h.broken = true;
            if (h.go != null)
            {
                if (byPlayer) MakeBurst(h.go.transform.position, new Color(1f, 0.85f, 0.45f), 26);
                Destroy(h.go, byPlayer ? 0f : 0.05f);
                h.go = null;
            }
        }

        void CheckCrystals(Vector3 p)
        {
            for (int i = 0; i < track.crystals.Count; i++)
            {
                var c = track.crystals[i];
                if (c.taken || c.go == null) continue;
                Vector3 cp = c.go.transform.position;
                if (Mathf.Abs(cp.z - p.z) > 1.6f) continue;
                float d = Vector2.Distance(new Vector2(cp.x, cp.z), new Vector2(p.x, p.z));
                bool attract = runner.Raging && d < 4.2f;
                if (d < 1.5f || attract)
                {
                    c.taken = true;
                    crystals++;
                    runScore += 10;
                    MakeBurst(cp, new Color(0.4f, 0.95f, 1f), 10);
                    Destroy(c.go);
                    c.go = null;
                }
            }
        }

        void GrantBreakScore()
        {
            breaks++;
            runScore += 25;
        }

        string MissingGoals()
        {
            var lv = levels[levelIndex];
            if (crystals < lv.needCrystals) return "水晶不够：" + crystals + "/" + lv.needCrystals + "，下次多绕两步";
            if (breaks < lv.needBreaks) return "石障没撞够：" + breaks + "/" + lv.needBreaks + "，用挤压冲撞它们";
            return null;
        }

        public void Damage(string reason)
        {
            if (runner == null || runner.Invincible) return;
            var lv = levels[levelIndex];
            hearts = Mathf.Max(0, hearts - 1);
            tookDamage = true;
            runner.GrantInvuln(1.4f);
            if (ui != null) ui.FlashHit();
            if (chase != null) chase.Shake(0.35f);
            if (lv.noDamage) { DoFail("本关要求不受伤，你掉血了"); return; }
            if (hearts <= 0) DoFail(reason + "，生命值耗尽了");
        }

        public void OnFall()
        {
            if (state != State.Playing || runner == null) return;
            var lv = levels[levelIndex];
            hearts = Mathf.Max(0, hearts - 1);
            tookDamage = true;
            if (ui != null) ui.FlashHit();
            if (chase != null) chase.Shake(0.5f);
            if (lv.noDamage) { DoFail("本关要求不受伤，你掉下去了"); return; }
            if (hearts <= 0) { DoFail("掉进深渊，生命值耗尽了"); return; }
            Vector3 safe = track.LastSafePoint(runner.transform.position.z);
            runner.ResetTo(safe, lv.baseSpeed);
            runner.GrantInvuln(1.6f);
            if (chase != null) chase.Snap();
        }

        void DoFail(string reason)
        {
            FailReason = reason;
            state = State.Failed;
            stateTimer = 0f;
            if (runner != null) runner.PlayDeath();
            if (ui != null) ui.ShowFail(reason, levelIndex + 1, levels.Count, runScore);
        }

        void DoClear()
        {
            var lv = levels[levelIndex];
            state = State.Cleared;
            stateTimer = 0f;

            int bonus = 200 + levelIndex * 120;
            int heartBonus = hearts * 60;
            int timeBonus = lv.timeLimit > 0f ? Mathf.RoundToInt(Mathf.Max(0f, timeLeft) * 8f) : 0;
            runScore += bonus + heartBonus + timeBonus;

            bestLevel = Mathf.Max(bestLevel, levelIndex + 2);
            PlayerPrefs.SetInt("RingPark.BestLevel", Mathf.Min(bestLevel, levels.Count));
            PlayerPrefs.SetInt("RingPark.Best", Mathf.Max(bestScore, runScore));
            PlayerPrefs.Save();

            if (ui != null)
                ui.ShowClear(lv, elapsed, crystals, breaks, levelIndex + 1 < levels.Count,
                             levelIndex + 1, levels.Count, bonus, heartBonus, timeBonus, runScore);
        }

        void DoWin()
        {
            state = State.Win;
            stateTimer = 0f;
            bestScore = Mathf.Max(bestScore, runScore);
            PlayerPrefs.SetInt("RingPark.Best", bestScore);
            PlayerPrefs.Save();
            if (ui != null) ui.ShowWin(runScore, bestScore);
        }

        public void RestartRun()
        {
            runScore = 0;
            BeginIntro(0);
        }

        // ------------------------------------------------------------ 特效
        void MakeBurst(Vector3 pos, Color color, int count)
        {
            var go = new GameObject("Burst");
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.3f;
            main.loop = false;
            main.startLifetime = 0.55f;
            main.startSpeed = 5f;
            main.startSize = 0.22f;
            main.startColor = color;
            main.gravityModifier = 0.6f;
            main.maxParticles = count * 2;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.35f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.material = new Material(Shader.Find("Sprites/Default"));
            ps.Play();
            Destroy(go, 1.6f);
        }
    }
}
