using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Gamekit3D;

namespace RingGame
{
    [System.Serializable]
    public class RingLevelDef
    {
        public string title = "第一关 · 溪谷初探";
        public string sceneName = "RingLevel1";
        public string objective = "收集 6 颗能量水晶";
        public string howTo = "";
        public int crystals = 6;
        public int kills = 0;
        public float timeLimit = 0f;
        public int difficulty = 1;
        public string tip = "";
        public int spawnChomper = 0;
        public int spawnSpitter = 0;
        public int spawnGrenadier = 0;
        public float spawnRadiusMin = 12f;
        public float spawnRadiusMax = 26f;
        public float crystalRadius = 28f;
    }

    /// <summary>
    /// Level flow: calibrate -> title -> level intro -> play -> cleared / failed -> next level or retry.
    /// No motor support. All feedback is on screen.
    /// </summary>
    [DefaultExecutionOrder(-170)]
    public class RingGameDirector : MonoBehaviour
    {
        public enum Phase { Calibrate, Title, Intro, Playing, Cleared, Failed, Won }

        public static RingGameDirector I { get; private set; }

        [Header("References")]
        public RingLink link;
        public RingGestures gestures;
        public RingHUD hud;
        public RingCalibration calibration;

        [Header("Player health (hearts)")]
        public int heartsPerLevel = 5;

        [Header("Prefabs")]
        public GameObject crystalPrefab;
        public GameObject chomperPrefab;
        public GameObject spitterPrefab;
        public GameObject grenadierPrefab;

        [Header("Levels")]
        public RingLevelDef[] levels;

        [Header("Rage")]
        public float rageDuration = 6f;
        public float rageSpeedBonus = 4.5f;

        public Phase State { get; private set; } = Phase.Title;
        public int LevelIndex { get; private set; }
        public RingLevelDef Current { get { return (levels != null && LevelIndex >= 0 && LevelIndex < levels.Length) ? levels[LevelIndex] : null; } }
        public bool IsPlaying { get { return State == Phase.Playing; } }
        public int LevelCount { get { return levels != null ? levels.Length : 0; } }
        public int CrystalsGot { get; private set; }
        public int Kills { get; private set; }
        public float TimeLeft { get; private set; }
        public float Elapsed { get; private set; }
        public int Score { get; private set; }
        public int TotalScore { get; private set; }
        public int BestScore { get; private set; }
        public string FailReason { get; private set; } = "";
        public bool Raging { get; private set; }
        public float RageLeft { get; private set; }
        public bool RetriedLastRun { get; private set; }
        public PlayerController Player { get; private set; }
        public Damageable PlayerDamage { get; private set; }
        public RingCameraRig CameraRig { get; private set; }
        public int MaxHearts { get { return heartsPerLevel; } }
        public string CalibrationWarning { get { return calibration != null ? calibration.Warning : ""; } }
        public int Hearts { get { return PlayerDamage != null ? Mathf.Clamp(PlayerDamage.currentHitPoints, 0, heartsPerLevel) : 0; } }

        readonly List<Damageable> m_Enemies = new List<Damageable>();
        readonly List<RingCrystal> m_Crystals = new List<RingCrystal>();
        Transform m_RuntimeRoot;
        float m_DefaultMaxSpeed = 8f;
        float m_NextInputTime;
        int m_LastHearts = -1;

        const string K_LEVEL = "RingGame.Level";
        const string K_SEEN_TITLE = "RingGame.SeenTitle";
        const string K_BEST = "RingGame.Best";

        void Awake()
        {
            I = this;
            if (levels == null || levels.Length == 0) levels = DefaultLevels();
        }

        static bool s_SessionCalibrated;
        Phase m_CalibReturn = Phase.Title;

        void Start()
        {
            BestScore = PlayerPrefs.GetInt(K_BEST, 0);
            LevelIndex = Mathf.Clamp(PlayerPrefs.GetInt(K_LEVEL, 0), 0, Mathf.Max(0, LevelCount - 1));
            RetriedLastRun = PlayerPrefs.GetInt("RingGame.Retry", 0) == 1;
            PlayerPrefs.SetInt("RingGame.Retry", 0);
            PlayerPrefs.Save();

            SetupPlayer();
            SetupCamera();
            DisableKitUi();
            InvokeRepeating(nameof(DisableKitUi), 0.5f, 1f);
            Invoke(nameof(StopUiSweep), 20f);

            m_RuntimeRoot = new GameObject("RingGame.Runtime").transform;

            if (calibration == null) calibration = GetComponent<RingCalibration>();
            if (s_SessionCalibrated)
            {
                State = Phase.Intro;
            }
            else
            {
                State = Phase.Calibrate;
                if (calibration != null)
                {
                    calibration.BeginQuick();
                }
                m_NextInputTime = Time.unscaledTime + 0.35f;
            }
            RingKitBridge.Clear();
        }

        void StopUiSweep() { CancelInvoke(nameof(DisableKitUi)); }

        // ------------------------------------------------------------------ setup
        void SetupPlayer()
        {
            Player = FindObjectOfType<PlayerController>();
            if (Player == null)
            {
                Debug.LogError("[RingGame] PlayerController not found");
                return;
            }
            PlayerDamage = Player.GetComponent<Damageable>();
            m_DefaultMaxSpeed = Player.maxForwardSpeed;
            if (PlayerDamage != null)
            {
                PlayerDamage.maxHitPoints = Mathf.Max(1, heartsPerLevel);
                PlayerDamage.invulnerabiltyTime = 0.9f;
                PlayerDamage.ResetDamage();
            }
            m_LastHearts = heartsPerLevel;
        }

        void SetupCamera()
        {
            foreach (var cam in FindObjectsOfType<Camera>())
            {
                if (cam.gameObject.name.StartsWith("RingGameCamera")) continue;
                cam.enabled = false;
            }
            foreach (var listener in FindObjectsOfType<AudioListener>()) listener.enabled = false;

            var go = new GameObject("RingGameCamera");
            var camNew = go.AddComponent<Camera>();
            camNew.tag = "MainCamera";
            camNew.depth = 10;
            go.AddComponent<AudioListener>();
            CameraRig = go.AddComponent<RingCameraRig>();
            CameraRig.gestures = gestures;
            CameraRig.firstPerson = true;
            if (Player != null)
            {
                CameraRig.target = Player.transform;
                CameraRig.SnapBehind();
                HidePlayerBody();
            }
        }

        /// <summary>First person: hide Ellen's body but keep the staff visible.</summary>
        void HidePlayerBody()
        {
            if (Player == null) return;
            var keep = new List<Renderer>();
            if (Player.meleeWeapon != null) keep.AddRange(Player.meleeWeapon.GetComponentsInChildren<Renderer>(true));
            foreach (var r in Player.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || keep.Contains(r)) continue;
                r.enabled = false;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        void DisableKitUi()
        {
            foreach (var canvas in FindObjectsOfType<Canvas>(true))
                if (canvas != null && canvas.gameObject != gameObject) canvas.gameObject.SetActive(false);

            foreach (var mb in FindObjectsOfType<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                var n = mb.GetType().Name;
                if (n == "ScenarioController" || n == "InteractionTrigger" || n == "InfoZone" ||
                    n == "InteractionCollision" || n == "InteractOnTrigger" ||
                    n == "DialogueCanvasController" || n == "DialogueUI" || n == "TranslatedText")
                {
                    mb.enabled = false;
                    if (n == "DialogueCanvasController" || n == "InfoZone") mb.gameObject.SetActive(false);
                }
            }
        }

        // ------------------------------------------------------------------ main loop
        void Update()
        {
            if (gestures == null) return;

            if (SafeInput.KeyDown(KeyCode.F2) && State == Phase.Playing) { Clear(); return; }
            if (SafeInput.KeyDown(KeyCode.F1) && State == Phase.Playing) { Fail("测试：手动判负"); return; }
            if (SafeInput.KeyDown(KeyCode.T) && gestures != null) gestures.ToggleInvert();

            bool fire = gestures.FirePressed && Time.unscaledTime >= m_NextInputTime;

            switch (State)
            {
                case Phase.Calibrate:
                    if (fire)
                    {
                        if (calibration != null) calibration.Cancel();
                        s_SessionCalibrated = true;
                        State = m_CalibReturn;
                        PlayerPrefs.SetInt(K_SEEN_TITLE, 1);
                        PlayerPrefs.Save();
                        m_NextInputTime = Time.unscaledTime + 0.45f;
                        break;
                    }
                    if (calibration == null || !calibration.Active)
                    {
                        s_SessionCalibrated = true;
                        State = m_CalibReturn;
                        PlayerPrefs.SetInt(K_SEEN_TITLE, 1);
                        PlayerPrefs.Save();
                        m_NextInputTime = Time.unscaledTime + 0.45f;
                    }
                    break;

                case Phase.Title:
                    if (SafeInput.KeyDown(KeyCode.C) && calibration != null) { m_CalibReturn = Phase.Title; calibration.Begin(); State = Phase.Calibrate; break; }
                    if (fire)
                    {
                        m_NextInputTime = Time.unscaledTime + 0.35f;
                        PlayerPrefs.SetInt(K_SEEN_TITLE, 1);
                        PlayerPrefs.SetInt(K_LEVEL, LevelIndex);
                        PlayerPrefs.Save();
                        State = Phase.Intro;
                    }
                    break;

                case Phase.Intro:
                    if (SafeInput.KeyDown(KeyCode.C) && calibration != null) { m_CalibReturn = Phase.Intro; calibration.Begin(); State = Phase.Calibrate; break; }
                    if (fire) BeginLevel();
                    break;

                case Phase.Playing:
                    TickPlay(Time.deltaTime);
                    break;

                case Phase.Cleared:
                    if (fire) GoNextLevel();
                    break;

                case Phase.Failed:
                    if (fire) RetryLevel();
                    break;

                case Phase.Won:
                    if (fire) RestartGame();
                    break;
            }
        }

        void TickPlay(float dt)
        {
            Elapsed += dt;
            if (Current != null && Current.timeLimit > 0f)
            {
                TimeLeft -= dt;
                if (TimeLeft <= 0f) { Fail("时间耗尽"); return; }
            }

            if (PlayerDamage != null)
            {
                if (PlayerDamage.currentHitPoints != m_LastHearts)
                {
                    int now = Mathf.Clamp(PlayerDamage.currentHitPoints, 0, heartsPerLevel);
                    if (now < m_LastHearts && CameraRig != null) CameraRig.Shake(1f);
                    m_LastHearts = now;
                }
                if (PlayerDamage.currentHitPoints <= 0) { Fail("心心用尽"); return; }
            }

            if (!Raging && gestures.Energy >= 1f) StartRage();
            if (Raging)
            {
                RageLeft -= dt;
                if (RageLeft <= 0f) EndRage();
            }

            if (Current != null && CrystalsGot >= Current.crystals && Kills >= Current.kills) Clear();
        }

        // ------------------------------------------------------------------ flow
        public void BeginLevel()
        {
            if (Player == null) SetupPlayer();
            State = Phase.Playing;
            CrystalsGot = 0;
            Kills = 0;
            Elapsed = 0f;
            Score = 0;
            FailReason = "";
            TimeLeft = Current != null ? Current.timeLimit : 0f;
            if (gestures != null) { gestures.Energy = 0f; gestures.ResetRageTracking(); }
            if (PlayerDamage != null)
            {
                PlayerDamage.maxHitPoints = Mathf.Max(1, heartsPerLevel);
                PlayerDamage.ResetDamage();
                PlayerDamage.isInvulnerable = false;
                m_LastHearts = heartsPerLevel;
            }
            m_Enemies.Clear();
            m_Crystals.Clear();

            SpawnCrystals();
            SpawnEnemies();
            RegisterSceneEnemies();
            if (CameraRig != null && Player != null)
            {
                CameraRig.SnapBehind();
                CameraRig.transform.position = Player.transform.position - Player.transform.forward * 6f + Vector3.up * 3f;
            }
            m_NextInputTime = Time.unscaledTime + 0.4f;
        }

        void Clear()
        {
            State = Phase.Cleared;
            RingKitBridge.Clear();
            m_NextInputTime = Time.unscaledTime + 0.6f;
            int timeBonus = Current != null && Current.timeLimit > 0f ? Mathf.RoundToInt(Mathf.Max(0f, TimeLeft) * 8f) : 0;
            int heartsBonus = Hearts * 120;
            Score += 400 + LevelIndex * 120 + timeBonus + heartsBonus;
            TotalScore += Score;
            if (TotalScore > BestScore) { BestScore = TotalScore; PlayerPrefs.SetInt(K_BEST, BestScore); }
            PlayerPrefs.SetInt(K_LEVEL, Mathf.Min(LevelIndex + 1, Mathf.Max(0, LevelCount - 1)));
            PlayerPrefs.Save();
            if (PlayerDamage != null) PlayerDamage.isInvulnerable = true;
        }

        public void Fail(string reason)
        {
            if (State != Phase.Playing) return;
            FailReason = reason;
            State = Phase.Failed;
            RingKitBridge.Clear();
            m_NextInputTime = Time.unscaledTime + 0.6f;
            PlayerPrefs.SetInt("RingGame.Retry", 1);
            PlayerPrefs.Save();
            if (PlayerDamage != null) PlayerDamage.isInvulnerable = true;
            if (CameraRig != null) CameraRig.Shake(1.2f);
        }

        void GoNextLevel()
        {
            if (LevelIndex + 1 >= LevelCount)
            {
                State = Phase.Won;
                PlayerPrefs.SetInt(K_LEVEL, 0);
                PlayerPrefs.SetInt(K_SEEN_TITLE, 0);
                PlayerPrefs.Save();
                return;
            }
            LevelIndex++;
            PlayerPrefs.SetInt(K_LEVEL, LevelIndex);
            PlayerPrefs.Save();
            LoadCurrentScene();
        }

        void RetryLevel()
        {
            PlayerPrefs.SetInt(K_LEVEL, LevelIndex);
            PlayerPrefs.SetInt("RingGame.Retry", 1);
            PlayerPrefs.Save();
            LoadCurrentScene();
        }

        void RestartGame()
        {
            LevelIndex = 0;
            TotalScore = 0;
            PlayerPrefs.SetInt(K_LEVEL, 0);
            PlayerPrefs.SetInt(K_SEEN_TITLE, 0);
            PlayerPrefs.Save();
            LoadCurrentScene();
        }

        void LoadCurrentScene()
        {
            string scene = Current != null ? Current.sceneName : null;
            if (string.IsNullOrEmpty(scene)) scene = SceneManager.GetActiveScene().name;
            SceneManager.LoadScene(scene);
        }

        // ------------------------------------------------------------------ spawns
        void SpawnCrystals()
        {
            if (Current == null || Current.crystals <= 0) return;
            int n = Current.crystals;
            for (int i = 0; i < n; i++)
            {
                float ang = (360f / n) * i + Random.Range(-16f, 16f);
                float rad = Mathf.Lerp(8f, Current.crystalRadius, Random.Range(0.2f, 1f));
                Vector3 guess = Player.transform.position + Quaternion.Euler(0, ang, 0) * Vector3.forward * rad;
                Vector3 pos;
                if (!SampleNav(guess, rad * 0.5f, out pos)) pos = guess + Vector3.up;
                pos.y += 0.9f;
                m_Crystals.Add(RingCrystal.Create(crystalPrefab, pos, m_RuntimeRoot));
            }
        }

        void SpawnEnemies()
        {
            if (Current == null) return;
            int total = Current.spawnChomper + Current.spawnSpitter + Current.spawnGrenadier;
            int idx = 0;
            for (int i = 0; i < Current.spawnChomper; i++, idx++) SpawnEnemy(chomperPrefab, idx, total);
            for (int i = 0; i < Current.spawnSpitter; i++, idx++) SpawnEnemy(spitterPrefab, idx, total);
            for (int i = 0; i < Current.spawnGrenadier; i++, idx++) SpawnEnemy(grenadierPrefab, idx, total);
        }

        void SpawnEnemy(GameObject prefab, int idx, int total)
        {
            if (prefab == null || Player == null) return;
            float ang = Mathf.Lerp(0f, 360f, (idx + 0.5f) / Mathf.Max(1, total)) + Random.Range(-20f, 20f);
            float rad = Random.Range(Current.spawnRadiusMin, Current.spawnRadiusMax);
            Vector3 guess = Player.transform.position + Quaternion.Euler(0, ang, 0) * Vector3.forward * rad;
            Vector3 pos;
            if (!SampleNav(guess, rad, out pos)) return;
            var go = Instantiate(prefab, pos, Quaternion.Euler(0, ang + 180f, 0), m_RuntimeRoot);
            go.name = prefab.name + "_spawn";
            RegisterEnemy(go);
        }

        bool SampleNav(Vector3 guess, float range, out Vector3 result)
        {
            UnityEngine.AI.NavMeshHit hit;
            if (UnityEngine.AI.NavMesh.SamplePosition(guess, out hit, Mathf.Max(2f, range), UnityEngine.AI.NavMesh.AllAreas))
            {
                result = hit.position;
                return true;
            }
            result = guess;
            return false;
        }

        void RegisterSceneEnemies()
        {
            foreach (var d in FindObjectsOfType<Damageable>())
            {
                if (d == PlayerDamage) continue;
                RegisterEnemy(d.gameObject);
            }
        }

        void RegisterEnemy(GameObject go)
        {
            if (go == null) return;
            var d = go.GetComponent<Damageable>();
            if (d == null) d = go.GetComponentInChildren<Damageable>();
            if (d == null || m_Enemies.Contains(d)) return;
            m_Enemies.Add(d);
            d.OnDeath.AddListener(delegate { OnEnemyKilled(d); });
        }

        void OnEnemyKilled(Damageable d)
        {
            if (State != Phase.Playing) return;
            Kills++;
            Score += 150;
            if (CameraRig != null) CameraRig.Shake(0.35f);
        }

        public void CollectCrystal(RingCrystal c)
        {
            if (State != Phase.Playing) return;
            CrystalsGot++;
            Score += 100;
            if (CameraRig != null) CameraRig.Shake(0.18f);
            if (c != null)
            {
                m_Crystals.Remove(c);
                Destroy(c.gameObject);
            }
        }

        /// <summary>Nearest still needed objective. Returns false when everything is done.</summary>
        public bool NearestObjective(out Vector3 pos, out string label, out float distance)
        {
            pos = Vector3.zero;
            label = "";
            distance = 0f;
            if (Player == null || Current == null) return false;

            Vector3 from = Player.transform.position;
            Transform best = null;
            float bestSqr = float.MaxValue;
            bool crystalPhase = CrystalsGot < Current.crystals;

            if (crystalPhase)
            {
                foreach (var c in m_Crystals)
                {
                    if (c == null) continue;
                    float d = (c.transform.position - from).sqrMagnitude;
                    if (d < bestSqr) { bestSqr = d; best = c.transform; }
                }
                label = "能量水晶";
            }
            if (!crystalPhase && Kills < Current.kills)
            {
                foreach (var e in m_Enemies)
                {
                    if (e == null || e.currentHitPoints <= 0) continue;
                    float d = (e.transform.position - from).sqrMagnitude;
                    if (d < bestSqr) { bestSqr = d; best = e.transform; }
                }
                label = "敌人";
            }
            if (best == null) return false;

            pos = best.position;
            distance = Mathf.Sqrt(bestSqr);
            return true;
        }

        // ------------------------------------------------------------------ rage
        void StartRage()
        {
            Raging = true;
            RageLeft = rageDuration;
            if (gestures != null) gestures.ConsumeEnergy(1f);
            if (Player != null) Player.maxForwardSpeed = m_DefaultMaxSpeed + rageSpeedBonus;
            if (PlayerDamage != null) PlayerDamage.isInvulnerable = true;
            if (CameraRig != null) CameraRig.Shake(0.8f);
        }

        void EndRage()
        {
            Raging = false;
            if (Player != null) Player.maxForwardSpeed = m_DefaultMaxSpeed;
            if (PlayerDamage != null) PlayerDamage.isInvulnerable = false;
        }

        // ------------------------------------------------------------------ levels
        public static RingLevelDef[] DefaultLevels()
        {
            return new RingLevelDef[]
            {
                new RingLevelDef {
                    title = "第一关 · 溪谷初探", sceneName = "RingLevel1",
                    objective = "收集 6 颗能量水晶",
                    howTo = "身体左右转一下 → 向下压环前进 → 撞到发光水晶就拾取",
                    crystals = 6, kills = 0, timeLimit = 0f, difficulty = 1,
                    tip = "先熟悉转向和前进，这一关没有敌人", crystalRadius = 26f
                },
                new RingLevelDef {
                    title = "第二关 · 蘑菇小径", sceneName = "RingLevel1",
                    objective = "收集 5 颗水晶 + 击败 4 只小怪",
                    howTo = "先用挤压（发射键）挥剑打怪 → 再收集剩下的水晶",
                    crystals = 5, kills = 4, timeLimit = 180f, difficulty = 2,
                    tip = "挤压健身环 = 挥剑，一只小怪一剑打不死就再压一次",
                    spawnChomper = 3, crystalRadius = 30f
                },
                new RingLevelDef {
                    title = "第三关 · 悬崖急行", sceneName = "RingLevel1",
                    objective = "130 秒内击败 6 只小怪",
                    howTo = "追着怪打，别在原地绕圈 → 远程怪会用酸液喷你，转向绕开",
                    crystals = 0, kills = 6, timeLimit = 130f, difficulty = 3,
                    tip = "被击中会掉一颗心，绕开敌人的抛物线攻击",
                    spawnChomper = 4, spawnSpitter = 2, crystalRadius = 30f
                },
                new RingLevelDef {
                    title = "第四关 · 重围", sceneName = "RingLevel2",
                    objective = "击败 8 只小怪（远程更多）",
                    howTo = "先清近战怪，再一个一个处理远程怪 → 血少时先绕开等无敌结束",
                    crystals = 0, kills = 8, timeLimit = 150f, difficulty = 4,
                    tip = "大幅左右摇环可以攒狂暴，狂暴期间无敌 6 秒",
                    spawnChomper = 5, spawnSpitter = 3, crystalRadius = 32f
                },
                new RingLevelDef {
                    title = "第五关 · 终局守卫", sceneName = "RingLevel2",
                    objective = "击败 10 只小怪，坚持到最后",
                    howTo = "保持移动避免被围 → 用狂暴硬闯 → 残血时拉开距离",
                    crystals = 0, kills = 10, timeLimit = 180f, difficulty = 5,
                    tip = "含投弹手 Grenadier，它会往你脚下扔炸弹",
                    spawnChomper = 6, spawnSpitter = 3, spawnGrenadier = 1, crystalRadius = 34f
                }
            };
        }
    }
}
