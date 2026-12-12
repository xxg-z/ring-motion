using Gamekit3D;
using UnityEngine;
using UnityEngine.AI;

namespace RingMotion
{
    /// <summary>
    /// 自动接管：不需要手改任何场景。
    /// 游戏一跑起来（任意关卡加载后），自动
    ///   1) 建一个常驻的 RingMotion 节点（数据接入 + 手势判定 + 调试 HUD）
    ///   2) 等 3DGameKit 的 Ellen 被 EllenSpawn 生成出来
    ///   3) 把相机切成第一视角、接管人物朝向
    /// 场景里的其它东西一律不动。
    /// </summary>
    public class RingMotionBootstrap : MonoBehaviour
    {
        public RingSerialLink link;
        public RingMotionGestures gestures;
        public RingPlayerDriver driver;
        public RingFirstPersonCamera cam;
        public RingMotionHUD hud;
        public RingMotionDialogue dialogue;
        public RingInteraction interaction;

        PlayerController m_Player;
        float m_NextScan;
        float m_SelfCheckAt = -1f;
        float m_NextSelfCheck = float.MaxValue;
        int m_LastMoving = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoBoot()
        {
            if (FindObjectOfType<RingMotionBootstrap>() != null) return;
            var go = new GameObject("RingMotion");
            DontDestroyOnLoad(go);
            go.AddComponent<RingMotionBootstrap>();
        }

        void Awake()
        {
            if (link == null) link = gameObject.AddComponent<RingSerialLink>();
            if (gestures == null) gestures = gameObject.AddComponent<RingMotionGestures>();
            if (driver == null) driver = gameObject.AddComponent<RingPlayerDriver>();
            if (hud == null) hud = gameObject.AddComponent<RingMotionHUD>();
            if (dialogue == null) dialogue = gameObject.AddComponent<RingMotionDialogue>();
            if (interaction == null) interaction = gameObject.AddComponent<RingInteraction>();

            gestures.link = link;
            hud.link = link;
            hud.gestures = gestures;
            hud.bootstrap = this;
            hud.interaction = interaction;
        }

        void Update()
        {
            if (m_Player != null && Time.unscaledTime >= m_NextSelfCheck)
                SelfCheckNavMesh();

            // 测试用：F2 传送到最近敌人旁边， F3 打印最近敌人的侦测详情， F10 直接跳第二关
            if (m_Player != null && Input.GetKeyDown(KeyCode.F2)) TeleportToNearestEnemy();
            if (m_Player != null && Input.GetKeyDown(KeyCode.F3)) DumpNearestEnemy();
            if (Input.GetKeyDown(KeyCode.F10)) JumpToLevel2();
            if (Input.GetKeyDown(KeyCode.F11)) TriggerPortal();

            if (Time.unscaledTime < m_NextScan) return;
            m_NextScan = Time.unscaledTime + 0.5f;

            var pc = PlayerController.instance;
            if (pc == null)
            {
                if (m_Player != null) Detach();
                return;
            }
            if (pc == m_Player && driver.Ready) return;

            Attach(pc);
        }

        /// <summary>调试：F10 直接加载第二关（省得每次从关卡开头跑一遍）</summary>
        void JumpToLevel2()
        {
            var cur = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            string next = cur == "Level2" ? "Level1" : "Level2";
            Debug.Log("[RingMotion] F10 调试：从 " + cur + " 直接加载 " + next);
            UnityEngine.SceneManagement.SceneManager.LoadScene(next);
        }

        /// <summary>调试：F11 等价于「走进本关的传送门」，走 SceneController 的完整过场流程</summary>
        void TriggerPortal()
        {
            var tp = FindObjectOfType<TransitionPoint>();
            if (tp == null)
            {
                Debug.LogWarning("[RingMotion] F11 调试：本场景没有传送门（TransitionPoint）");
                return;
            }
            Debug.Log("[RingMotion] F11 调试：触发传送门 -> " + tp.newSceneName);
            SceneController.TransitionToScene(tp);
        }

        void Attach(PlayerController pc)
        {
            m_Player = pc;
            driver.Initialize(gestures, pc);
            if (interaction == null) interaction = GetComponent<RingInteraction>();
            if (interaction != null) interaction.Initialize(gestures, pc.transform);
            // 注意：不改 canAttack。3DGameKit 原版 Ellen 出生时不能攻击，
            // 要在关卡里捡起法杖（WeaponPedestal）才会解锁 —— 保持原版流程不动。
            SetupCamera(pc);
            Debug.Log("[RingMotion] 已接管人物：" + pc.name + "（canAttack=" + pc.canAttack + "，原版值，未改）");
            m_SelfCheckAt = Time.unscaledTime + 6f;
            m_NextSelfCheck = m_SelfCheckAt;
        }

        /// <summary>调试：打印最近敌人的侦测详情（目标、视线、动画状态）</summary>
        void DumpNearestEnemy()
        {
            var agents = FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None);
            NavMeshAgent best = null;
            float bestD = float.MaxValue;
            foreach (var a in agents)
            {
                if (a == null) continue;
                float d = (a.transform.position - m_Player.transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = a; }
            }
            if (best == null) { Debug.Log("[Dump] 没有敌人"); return; }

            Vector3 e = best.transform.position;
            Vector3 p = m_Player.transform.position;
            Vector3 flat = p - e; flat.y = 0f;
            float flatDist = flat.magnitude;
            float heightDiff = Mathf.Abs((p.y - e.y) + 1f);   // 敌人的 heightOffset=1
            float dot = flatDist > 0.001f ? Vector3.Dot(flat.normalized, best.transform.forward) : 1f;

            Vector3 eye = e + Vector3.up * 1f;
            RaycastHit hitAll, hitMask;
            bool blockedAll = Physics.Raycast(eye, (p - eye).normalized, out hitAll, flatDist + 2f, ~0, QueryTriggerInteraction.Ignore);
            bool blockedMask = Physics.Raycast(eye, (p - eye).normalized, out hitMask, flatDist + 2f, 1 << 31, QueryTriggerInteraction.Ignore);
            string hitInfo = blockedAll && hitAll.collider != null
                ? (" (" + hitAll.collider.gameObject.name + " layer " + hitAll.collider.gameObject.layer + ")")
                : "";

            string animState = "无 Animator";
            var anim = best.GetComponent<Animator>();
            if (anim != null)
            {
                var infos = anim.GetCurrentAnimatorClipInfo(0);
                string clipName = (infos != null && infos.Length > 0 && infos[0].clip != null) ? infos[0].clip.name : "(无clip)";
                animState = clipName + " | ctrl=" + (anim.runtimeAnimatorController != null ? "有" : "无")
                    + " | enabled=" + anim.enabled + " | speed=" + anim.speed
                    + " | culling=" + anim.cullingMode + " | transition=" + anim.IsInTransition(0);
            }

            Debug.Log("[Dump] 最近敌人 " + best.name
                + "\n  平距=" + flatDist.ToString("0.0") + "m  高差(含offset)=" + heightDiff.ToString("0.0")
                + "  朝向点积=" + dot.ToString("0.00") + " (需>" + Mathf.Cos(135f * Mathf.Deg2Rad).ToString("0.00") + ")"
                + "\n  视线被任意碰撞体挡住=" + blockedAll + hitInfo
                + "  被31层挡住=" + blockedMask
                + "\n  hasPath=" + best.hasPath + "  animator=" + animState
                + "\n  敌人层=" + best.gameObject.layer + " 玩家层=" + m_Player.gameObject.layer);
        }

        /// <summary>调试：把 Ellen 放到最近的敌人前方 5 米（用来验证敌人 AI / 调试战斗）</summary>
        void TeleportToNearestEnemy()
        {
            var agents = FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None);
            NavMeshAgent best = null;
            float bestD = float.MaxValue;
            foreach (var a in agents)
            {
                if (a == null) continue;
                float d = (a.transform.position - m_Player.transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = a; }
            }
            if (best == null) return;

            Vector3 target = best.transform.position;
            // 放到敌人【正前方】5 米（敌人视野是前方 270° 锥，背后看不到人）
            Vector3 dir = best.transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            dir.Normalize();
            Vector3 dest = target + dir * 5f;

            var cc = m_Player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            m_Player.transform.position = dest + Vector3.up * 0.2f;
            if (cc != null) cc.enabled = true;

            Debug.Log("[RingMotion] 调试：已传送到最近敌人 " + best.name + " 旁边，距离约 5m");
        }

        /// <summary>自检：敌人有没有站在有效导航网格上，以及真的会不会动</summary>
        void SelfCheckNavMesh()
        {
            var agents = FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None);
            int onMesh = 0, withPath = 0, moved = 0;
            if (m_LastPos == null || m_LastPos.Length != agents.Length) m_LastPos = new Vector3[agents.Length];

            for (int i = 0; i < agents.Length; i++)
            {
                var a = agents[i];
                if (a == null) continue;
                if (a.isOnNavMesh) onMesh++;
                if (a.hasPath) withPath++;
                // 注意：3DGameKit 的敌人 updatePosition=false，agent.velocity 永远为 0，
                // 所以用位置变化判断它到底有没有在走
                if (m_LastPos[i] != Vector3.zero && (a.transform.position - m_LastPos[i]).sqrMagnitude > 0.04f) moved++;
                m_LastPos[i] = a.transform.position;
            }

            Debug.Log("[RingMotion] NavMesh 自检: 敌人 " + agents.Length + " 个，在网格上 " + onMesh
                      + " 个，有路径 " + withPath + " 个，这 8 秒内移动过 " + moved + " 个");
            m_NextSelfCheck = Time.unscaledTime + 8f;
        }

        Vector3[] m_LastPos;

        void Detach()
        {
            m_Player = null;
            driver.Initialize(gestures, null);
            RingMotionInput.Active = false;
            RingMotionInput.Clear();
        }

        void SetupCamera(PlayerController pc)
        {
            Camera sceneCam = Camera.main;
            if (sceneCam == null) sceneCam = FindObjectOfType<Camera>();

            if (sceneCam == null)
            {
                var go = new GameObject("RingFPCamera");
                sceneCam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
                go.tag = "MainCamera";
            }
            else
            {
                sceneCam.transform.SetParent(null, true);
            }

            // 关掉 3DGameKit 原来的 Cinemachine 相机大脑（用名字匹配，避免硬依赖 Cinemachine 包）
            foreach (var mb in sceneCam.GetComponents<MonoBehaviour>())
            {
                if (mb == null) continue;
                string n = mb.GetType().Name;
                if (n.IndexOf("Cinemachine", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    mb.enabled = false;
                    Debug.Log("[RingMotion] 已停用相机组件 " + n);
                }
            }

            if (cam == null) cam = sceneCam.GetComponent<RingFirstPersonCamera>();
            if (cam == null) cam = sceneCam.gameObject.AddComponent<RingFirstPersonCamera>();
            cam.Initialize(pc.transform, driver);
        }

        public bool PlayerFound => m_Player != null;
        public string PlayerName => m_Player != null ? m_Player.name : "-";
    }
}
