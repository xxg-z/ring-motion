#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RingPark.EditorTools
{
    /// <summary>
    /// 一键准备：生成资源调色板（引用 3D Game Kit 的角色/动作/环境）、创建空场景、打包 Windows。
    /// 用法：Unity.exe -batchmode -quit -projectPath 工程 -executeMethod RingPark.EditorTools.ParkourSetup.BuildAll -logFile log.txt
    /// </summary>
    public static class ParkourSetup
    {
        const string Kit = "Assets/3DGamekit/Prefabs/";
        const string Ellen = "Assets/3D Game Kit - Character Pack/Characters/Ellen/";
        const string ResDir = "Assets/RingPark/Resources/RingPark";
        const string ScenePath = "Assets/RingPark/Scenes/RingPark.unity";

        [MenuItem("RingPark/1 生成资源调色板", false, 1)]
        public static void BuildPalette()
        {
            EnsureFolder("Assets/RingPark/Resources");
            EnsureFolder("Assets/RingPark/Resources/RingPark");

            string assetPath = ResDir + "/ParkourPalette.asset";
            var pal = AssetDatabase.LoadAssetAtPath<ParkourPalette>(assetPath);
            bool created = false;
            if (pal == null)
            {
                pal = ScriptableObject.CreateInstance<ParkourPalette>();
                AssetDatabase.CreateAsset(pal, assetPath);
                created = true;
            }

            pal.ellenModel = Load<GameObject>(Ellen + "Models/Ellen.fbx");
            pal.ellenAvatar = LoadAvatar(Ellen + "Models/Ellen.fbx");

            pal.clipRun = LoadClip(Ellen + "AnimationClips/@EllenRunForward.fbx");
            pal.clipIdle = LoadClip(Ellen + "AnimationClips/@EllenIdle.fbx");
            pal.clipJump = LoadClip(Ellen + "AnimationClips/@EllenJump.fbx");
            pal.clipLand = LoadClip(Ellen + "AnimationClips/@EllenRunForwardLanding.fbx");
            pal.clipDeath = LoadClip(Ellen + "AnimationClips/@EllenDeath.fbx");
            pal.clipHit = LoadClip(Ellen + "AnimationClips/@EllenHitFront.fbx");

            pal.groundTiles = Pack(
                Kit + "Environment/Structures/Platform4x4.prefab",
                Kit + "Environment/Structures/Platform3x3.prefab",
                Kit + "Environment/Structures/Platform2x2.prefab",
                Kit + "Environment/Rock/RockLedge01.prefab",
                Kit + "Environment/Rock/RockLedge02.prefab");

            pal.vegetation = Pack(
                Kit + "Environment/VegetationLarge/VegetationLarge01.prefab",
                Kit + "Environment/VegetationLarge/VegetationLarge03.prefab",
                Kit + "Environment/VegetationMedium/VegetationMedium01.prefab",
                Kit + "Environment/VegetationMedium/VegetationMedium03.prefab",
                Kit + "Environment/VegetationSmall/VegetationSmall02.prefab");

            pal.props = Pack(
                Kit + "Environment/VegetationSmall/Fungus01.prefab",
                Kit + "Environment/VegetationSmall/FungusClump.prefab",
                Kit + "Environment/VegetationSmall/VegetationSmall01.prefab",
                Kit + "Environment/Rock/SmallRock01.prefab");

            pal.rocks = Pack(
                Kit + "Environment/Rock/RockChunk01.prefab",
                Kit + "Environment/Rock/RockFloating01.prefab",
                Kit + "Environment/Rock/RockFloating02.prefab",
                Kit + "Environment/Rock/CliffBig01.prefab");

            pal.crystalPrefab = Load<GameObject>(Kit + "Interactables/Crystal.prefab");
            pal.boxPrefab = Load<GameObject>(Kit + "Interactables/DestructibleBox.prefab");
            pal.hurdlePrefab = Load<GameObject>(Kit + "Environment/Rock/RockChunk01.prefab");
            pal.gatePrefab = Load<GameObject>(Kit + "Environment/Structures/GateWayHuge.prefab");

            pal.skyboxPrefab = Load<GameObject>(Kit + "Environment/Skybox.prefab");
            pal.cloudsPrefab = Load<GameObject>(Kit + "Environment/Clouds.prefab");
            pal.distantTerrainPrefab = Load<GameObject>(Kit + "Environment/Rock/DistantTerrain.prefab");
            pal.firefliesPrefab = Load<GameObject>(Kit + "VFX/Environment/FireFlies.prefab");
            pal.dustPrefab = Load<GameObject>(Kit + "VFX/Environment/DustMotes.prefab");
            pal.butterflyPrefab = Load<GameObject>(Kit + "VFX/Environment/Butterfly.prefab");

            EditorUtility.SetDirty(pal);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[RingPark] 调色板就绪 " + (created ? "（新建）" : "（更新）") +
                      " run=" + (pal.clipRun != null) + " idle=" + (pal.clipIdle != null) +
                      " jump=" + (pal.clipJump != null) + " land=" + (pal.clipLand != null) +
                      " avatar=" + (pal.ellenAvatar != null) + " model=" + (pal.ellenModel != null) +
                      " tiles=" + (pal.groundTiles != null ? pal.groundTiles.Length : 0));
        }

        [MenuItem("RingPark/2 生成空场景", false, 2)]
        public static void CreateScene()
        {
            EnsureFolder("Assets/RingPark/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[RingPark] 场景已生成 " + ScenePath);
        }

        [MenuItem("RingPark/3 一键打包 Windows", false, 3)]
        public static void BuildAll()
        {
            BuildPalette();
            CreateScene();

            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.productName = "RingLeap";
            PlayerSettings.companyName = "RingPark";

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Build/RingLeap");
            Directory.CreateDirectory(outDir);

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(outDir, "RingLeap.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[RingPark] 打包结果 " + report.summary.result + " 大小 " + report.summary.totalSize + " 字节");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.LogError("[RingPark] 打包失败");
                return;
            }

            PostBuild(outDir);
        }

        static void PostBuild(string outDir)
        {
            string bridgeSrc = Path.Combine(Directory.GetCurrentDirectory(), "Build/RingPulseBridge.exe");
            if (File.Exists(bridgeSrc)) File.Copy(bridgeSrc, Path.Combine(outDir, "RingPulseBridge.exe"), true);

            File.WriteAllText(Path.Combine(outDir, "1_StartSensorBridge.bat"),
                "@echo off\r\ncd /d \"%~dp0\"\r\nstart \"RingPulseBridge\" RingPulseBridge.exe\r\n");
            File.WriteAllText(Path.Combine(outDir, "2_RingLeap.bat"),
                "@echo off\r\ncd /d \"%~dp0\"\r\nstart \"\" RingLeap.exe\r\n");
            Debug.Log("[RingPark] 启动器已生成：" + outDir);
        }

        // ------------------------------------------------------------ 诊断
        [MenuItem("RingPark/9 诊断预制体尺寸", false, 9)]
        public static void Diag()
        {
            LogBounds("Skybox", Kit + "Environment/Skybox.prefab");
            LogBounds("Clouds", Kit + "Environment/Clouds.prefab");
            LogBounds("DistantTerrain", Kit + "Environment/Rock/DistantTerrain.prefab");
            LogBounds("Platform4x4", Kit + "Environment/Structures/Platform4x4.prefab");
            LogBounds("Platform3x3", Kit + "Environment/Structures/Platform3x3.prefab");
            LogBounds("Platform2x2", Kit + "Environment/Structures/Platform2x2.prefab");
            LogBounds("RockLedge01", Kit + "Environment/Rock/RockLedge01.prefab");
            LogBounds("RockLedge02", Kit + "Environment/Rock/RockLedge02.prefab");
            LogBounds("RockChunk01", Kit + "Environment/Rock/RockChunk01.prefab");
            LogBounds("RockFloating01", Kit + "Environment/Rock/RockFloating01.prefab");
            LogBounds("CliffBig01", Kit + "Environment/Rock/CliffBig01.prefab");
            LogBounds("GateWayHuge", Kit + "Environment/Structures/GateWayHuge.prefab");
            LogBounds("Crystal", Kit + "Interactables/Crystal.prefab");
            LogBounds("DestructibleBox", Kit + "Interactables/DestructibleBox.prefab");
            LogBounds("VegetationLarge01", Kit + "Environment/VegetationLarge/VegetationLarge01.prefab");
            LogBounds("Ellen", Ellen + "Models/Ellen.fbx");
        }

        static void LogBounds(string label, string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) { Debug.LogError("[Diag] missing " + path); return; }
            var inst = Object.Instantiate(prefab);
            var rends = inst.GetComponentsInChildren<MeshRenderer>(true);
            bool has = false;
            Bounds b = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var r in rends)
            {
                if (r == null) continue;
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            bool hitsCam = b.Contains(new Vector3(0f, 3.45f, -2f));
            bool hitsStart = b.Contains(new Vector3(0f, 1f, 4f));
            Debug.Log("[Diag] " + label + " size=(" + b.size.x.ToString("0.0") + "," + b.size.y.ToString("0.0") + "," + b.size.z.ToString("0.0") +
                      ") center=(" + b.center.x.ToString("0.0") + "," + b.center.y.ToString("0.0") + "," + b.center.z.ToString("0.0") +
                      ") camInside=" + hitsCam + " startInside=" + hitsStart + " rends=" + rends.Length);
            Object.DestroyImmediate(inst);
        }

        // ------------------------------------------------------------ 工具
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        static T Load<T>(string path) where T : Object
        {
            var o = AssetDatabase.LoadAssetAtPath<T>(path);
            if (o == null) Debug.LogWarning("[RingPark] 资源缺失：" + path);
            return o;
        }

        static GameObject[] Pack(params string[] paths)
        {
            var list = new System.Collections.Generic.List<GameObject>();
            foreach (var p in paths)
            {
                var g = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (g != null) list.Add(g);
                else Debug.LogWarning("[RingPark] 资源缺失：" + p);
            }
            return list.ToArray();
        }

        static AnimationClip LoadClip(string fbx)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbx))
            {
                var c = o as AnimationClip;
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            }
            Debug.LogWarning("[RingPark] 动作缺失：" + fbx);
            return null;
        }

        static Avatar LoadAvatar(string fbx)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbx))
            {
                var a = o as Avatar;
                if (a != null && a.isValid) return a;
            }
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbx))
            {
                var a = o as Avatar;
                if (a != null) return a;
            }
            Debug.LogWarning("[RingPark] Avatar 缺失：" + fbx);
            return null;
        }
    }
}
#endif
