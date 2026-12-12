using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace RingMotion.EditorTools
{
    /// <summary>
    /// 一键：设置 Build Settings 里的场景 + 打包。
    /// 命令行用法：
    ///   Unity.exe -projectPath &lt;工程&gt; -batchmode -quit
    ///             -executeMethod RingMotion.EditorTools.RingMotionBuild.BuildWindows
    /// </summary>
    public static class RingMotionBuild
    {
        public const string Level1 = "Assets/3DGamekit/Scripts/Scenes/GamePlay/Level1.unity";
        public const string Level2 = "Assets/3DGamekit/Scripts/Scenes/GamePlay/Level2.unity";
        public const string Start = "Assets/3DGamekit/Scripts/Scenes/Start.unity";

        [MenuItem("RingMotion/设置启动场景 (Level1 + Level2)")]
        public static void SetupScenes()
        {
            var list = new List<EditorBuildSettingsScene>();
            if (File.Exists(Level1)) list.Add(new EditorBuildSettingsScene(Level1, true));
            // 第一关尽头的传送门（TransitionPoint.newSceneName = Level2）要求 Level2 必须在 Build Settings 里，
            // 否则 SceneManager.LoadSceneAsync 会报「has not been added to the build settings」
            if (File.Exists(Level2)) list.Add(new EditorBuildSettingsScene(Level2, true));
            AssetDatabase.Refresh();
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[RingMotion] Build Settings 已设置，共 " + list.Count + " 个场景");
        }

        [MenuItem("RingMotion/打包 Windows")]
        public static void BuildWindows()
        {
            SetupScenes();

            // 关掉窗口也继续跑（否则切到其他窗口游戏就“冻住”，传感器也不刷新）
            PlayerSettings.runInBackground = true;
            PlayerSettings.productName = "健身环体感版 3DGameKit";
            PlayerSettings.companyName = "AnhuiUniversity";
            AssetDatabase.SaveAssets();
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Build", "RingMotion"));
            Directory.CreateDirectory(outDir);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { Level1, Level2 },
                locationPathName = Path.Combine(outDir, "RingMotion.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[RingMotion] 打包结果: " + report.summary.result
                      + "  size=" + (report.summary.totalSize / (1024 * 1024)) + "MB"
                      + "  errors=" + report.summary.totalErrors);
        }

        [MenuItem("RingMotion/打开 Level1 看看")]
        public static void OpenLevel1()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Level1);
        }
    }
}
