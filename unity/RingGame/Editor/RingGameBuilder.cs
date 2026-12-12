using UnityEditor;
using UnityEngine;

namespace RingGame.EditorTools
{
    public static class RingGameBuilder
    {
        [MenuItem("RingGame/Build Windows")]
        public static void BuildWindows()
        {
            var opts = new BuildPlayerOptions
            {
                scenes = new[]
                {
                    "Assets/RingGame/Scenes/RingLevel1.unity",
                    "Assets/RingGame/Scenes/RingLevel2.unity"
                },
                locationPathName = "Build/RingOdyssey.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[RingGame] build: " + report.summary.result + " size=" + report.summary.totalSize + " errors=" + report.summary.totalErrors);
        }
    }
}
