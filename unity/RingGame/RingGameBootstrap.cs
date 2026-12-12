using UnityEngine;
using UnityEngine.SceneManagement;

namespace RingGame
{
    /// <summary>
    /// 每次加载 RingLevel* 场景时把整套健身环游戏系统挂起来。
    /// 注意：RuntimeInitializeOnLoadMethod 的 AfterSceneLoad 只在启动时触发一次，
    /// 换关/重开时会漏，所以这里用 SceneManager.sceneLoaded 事件。
    /// 这样 3D Game Kit 的场景文件完全不用改动。
    /// </summary>
    public static class RingGameBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!scene.name.StartsWith("RingLevel")) return;
            if (Object.FindObjectOfType<RingGameDirector>() != null) return;
            Build();
        }

        static void Build()
        {
            var go = new GameObject("RingGameRoot");

            var link = go.AddComponent<RingLink>();
            var gestures = go.AddComponent<RingGestures>();
            gestures.link = link;

            var director = go.AddComponent<RingGameDirector>();
            director.link = link;
            director.gestures = gestures;
            director.crystalPrefab = Resources.Load<GameObject>("RingGame/Crystal");
            director.chomperPrefab = Resources.Load<GameObject>("RingGame/Chomper");
            director.spitterPrefab = Resources.Load<GameObject>("RingGame/Spitter");
            director.grenadierPrefab = Resources.Load<GameObject>("RingGame/Grenadier");
            director.levels = RingGameDirector.DefaultLevels();

            var bridge = go.AddComponent<RingPlayerBridge>();
            bridge.gestures = gestures;

            var calib = go.AddComponent<RingCalibration>();
            calib.link = link;
            calib.gestures = gestures;
            director.calibration = calib;

            var hud = go.AddComponent<RingHUD>();
            hud.director = director;
            hud.gestures = gestures;
            hud.link = link;
            hud.calibration = calib;
            director.hud = hud;

            Debug.Log("[RingGame] 系统已挂载：" + SceneManager.GetActiveScene().name);
        }
    }
}
