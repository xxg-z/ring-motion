using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RingGame.EditorTools
{
    /// <summary>
    /// 一键准备：复制 3D Game Kit 的 Level1/Level2 成 RingLevel1/RingLevel2、
    /// 把敌人和水晶预制体放进 Resources、写好 Build Settings。
    /// 菜单：RingGame/一键准备关卡
    /// </summary>
    public static class RingGameSetup
    {
        const string Root = "Assets/RingGame";
        const string SceneDir = Root + "/Scenes";
        const string ResDir = Root + "/Resources/RingGame";

        [MenuItem("RingGame/一键准备关卡")]
        public static void BuildAll()
        {
            EnsureFolder("Assets", "RingGame");
            EnsureFolder(Root, "Scenes");
            EnsureFolder(Root, "Resources");
            EnsureFolder(Root + "/Resources", "RingGame");

            Copy("Assets/3DGamekit/Prefabs/Characters/Enemies/Chomper/Chomper.prefab", ResDir + "/Chomper.prefab");
            Copy("Assets/3DGamekit/Prefabs/Characters/Enemies/Spitter/Spitter.prefab", ResDir + "/Spitter.prefab");
            Copy("Assets/3DGamekit/Prefabs/Characters/Enemies/Grenadier/Grenadier.prefab", ResDir + "/Grenadier.prefab");
            Copy("Assets/3DGamekit/Prefabs/Interactables/Crystal.prefab", ResDir + "/Crystal.prefab");

            MakeLevel("Assets/3DGamekit/Scripts/Scenes/GamePlay/Level1.unity", SceneDir + "/RingLevel1.unity");
            MakeLevel("Assets/3DGamekit/Scripts/Scenes/GamePlay/Level2.unity", SceneDir + "/RingLevel2.unity");

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(SceneDir + "/RingLevel1.unity", true),
                new EditorBuildSettingsScene(SceneDir + "/RingLevel2.unity", true)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RingGame] 关卡准备完成：RingLevel1 / RingLevel2 已加入 Build Settings");
        }

        static void Copy(string src, string dst)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(src) == null)
            {
                Debug.LogWarning("[RingGame] 找不到 " + src);
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(dst) != null) return;
            AssetDatabase.CopyAsset(src, dst);
        }

        static void MakeLevel(string src, string dst)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(src) == null) { Debug.LogError("缺场景 " + src); return; }
            AssetDatabase.DeleteAsset(dst);
            if (!AssetDatabase.CopyAsset(src, dst)) { Debug.LogError("复制失败 " + dst); return; }
            var scene = EditorSceneManager.OpenScene(dst, OpenSceneMode.Single);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, dst);
        }

        static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name))
                AssetDatabase.CreateFolder(parent, name);
        }
    }
}
