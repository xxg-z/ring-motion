using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace RingMotion.EditorTools
{
    /// <summary>
    /// Level1 / Level2 的 NavMesh 重新烘焙 + 场景资源体检。
    /// 命令行：-executeMethod RingMotion.EditorTools.NavMeshBake.BakeAll
    /// </summary>
    public static class NavMeshBake
    {
        public const string Level1 = "Assets/3DGamekit/Scripts/Scenes/GamePlay/Level1.unity";
        public const string Level2 = "Assets/3DGamekit/Scripts/Scenes/GamePlay/Level2.unity";

        [MenuItem("RingMotion/NavMesh/重新烘焙 Level1 + Level2")]
        public static void BakeAll()
        {
            Bake(Level1);
            Bake(Level2);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("RingMotion/NavMesh/只烘焙 Level1")]
        public static void BakeLevel1() { Bake(Level1); AssetDatabase.SaveAssets(); }

        [MenuItem("RingMotion/NavMesh/场景体检 (缺脚本/缺资源)")]
        public static void Diagnose()
        {
            Report(Level1);
            Report(Level2);
        }

        static void Bake(string path)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Debug.Log("[NavBake] ==== " + path + " ====");

            int navStatic = 0, total = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    total++;
                    if (GameObjectUtility.AreStaticEditorFlagsSet(t.gameObject, StaticEditorFlags.NavigationStatic)) navStatic++;
                    else if (t.gameObject.isStatic) navStatic++;   // isStatic 也常常带着 NavigationStatic
                }
            }
            Debug.Log("[NavBake] 对象 " + total + " 个，其中导航静态 " + navStatic + " 个");

            UnityEditor.AI.NavMeshBuilder.ClearAllNavMeshes();
            UnityEditor.AI.NavMeshBuilder.BuildNavMesh();

            var tri = NavMesh.CalculateTriangulation();
            Debug.Log("[NavBake] 烘焙结果：顶点 " + tri.vertices.Length + "，三角索引 " + tri.indices.Length / 3 + " 个三角形");

            EditorSceneManager.MarkSceneDirty(scene);
            bool ok = EditorSceneManager.SaveScene(scene);
            Debug.Log("[NavBake] 场景保存 " + (ok ? "成功" : "失败"));
        }

        static void Report(string path)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var sb = new StringBuilder();
            sb.AppendLine("[Diag] ==== " + path + " ====");

            int missingScripts = 0, missingPrefabs = 0, agents = 0;
            var missingNames = new HashSet<string>();

            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    var comps = t.gameObject.GetComponents<Component>();
                    foreach (var c in comps)
                    {
                        if (c == null)
                        {
                            missingScripts++;
                            missingNames.Add(t.gameObject.name);
                        }
                    }
                    if (t.GetComponent<NavMeshAgent>() != null) agents++;
#if UNITY_EDITOR
                    var src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                    if (src == null && PrefabUtility.IsPartOfPrefabInstance(t.gameObject) && t.parent == null)
                        missingPrefabs++;
#endif
                }
            }

            sb.AppendLine("[Diag] 缺脚本的物体数: " + missingScripts + "，NavMeshAgent 数: " + agents + "，疑似缺预制体: " + missingPrefabs);
            int i = 0;
            foreach (var n in missingNames) { if (i++ < 15) sb.AppendLine("[Diag]   缺脚本物体: " + n); }

            var navDataField = typeof(NavMesh).Assembly;
            sb.AppendLine("[Diag] NavMesh 数据: " + (NavMesh.CalculateTriangulation().vertices.Length > 0 ? "有效" : "空/无效"));
            Debug.Log(sb.ToString());
        }
    }
}
