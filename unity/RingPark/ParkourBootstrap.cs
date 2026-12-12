using UnityEngine;
using UnityEngine.SceneManagement;

namespace RingPark
{
    /// <summary>场景加载后自动挂起整套跑酷系统，场景文件保持“空场景”，不用手搭。</summary>
    public static class ParkourBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!scene.name.StartsWith("RingPark")) return;
            if (Object.FindObjectOfType<ParkourGame>() != null) return;
            Build();
        }

        static void Build()
        {
            var root = new GameObject("RingParkRoot");

            var link = root.AddComponent<RingGame.RingLink>();
            link.StartCalibrationIfNeeded();

            var input = root.AddComponent<ParkourInput>();
            input.link = link;

            var game = root.AddComponent<ParkourGame>();
            var palette = Resources.Load<ParkourPalette>("RingPark/ParkourPalette");
            game.palette = palette;
            if (palette == null) Debug.LogError("[RingPark] 找不到 Resources/RingPark/ParkourPalette，请先运行 RingPark/1 生成资源调色板");

            var ui = root.AddComponent<ParkourUI>();
            ui.game = game;
            ui.input = input;
            ui.link = link;
            game.ui = ui;
            game.link = link;
            game.input = input;

            Debug.Log("[RingPark] 跑酷系统已挂载：" + SceneManager.GetActiveScene().name);
        }
    }
}
