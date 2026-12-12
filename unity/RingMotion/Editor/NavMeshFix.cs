using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace RingMotion.EditorTools
{
    /// <summary>
    /// 修复敌人不动的问题：
    /// 3DGameKit 的敌人在 NavMeshAgent 上用了一个项目自定义的 Agent Type（ID = -1372625422），
    /// 这个 Type 原本定义在 ProjectSettings/NavMeshAreas.asset，随原工程一起丢了，
    /// 于是敌人找不到属于自己的导航网格。这里把 Type 补回来，并用它重新烘焙场景。
    /// </summary>
    public static class NavMeshFix
    {
        public const string Level1 = "Assets/3DGamekit/Scripts/Scenes/GamePlay/Level1.unity";
        public const string Level2 = "Assets/3DGamekit/Scripts/Scenes/GamePlay/Level2.unity";
        public const int EnemyAgentTypeID = -1372625422;

        [MenuItem("RingMotion/NavMesh/② 补敌人AgentType并重烘")]
        public static void FixAndBake()
        {
            EnsureAgentType();
            BakeForEnemyType(Level1);
            BakeForEnemyType(Level2);
            AssetDatabase.SaveAssets();
        }

        static void EnsureAgentType()
        {
            var found = NavMesh.GetSettingsByID(EnemyAgentTypeID);
            if (found.agentTypeID == EnemyAgentTypeID)
                Debug.Log("[NavFix] 敌人 Agent Type 已存在（radius=" + found.agentRadius + " height=" + found.agentHeight + "）");
            else
                Debug.LogError("[NavFix] 敌人 Agent Type 仍然没读到！检查 ProjectSettings/NavMeshAreas.asset");
        }

        static void BakeForEnemyType(string scenePath)
        {
            // 先把场景里 NavMeshSettings 的 agentTypeID 改成敌人的 Type（文本直接改，最稳）
            string full = Path.GetFullPath(scenePath);
            string text = File.ReadAllText(full);
            int idx = text.IndexOf("NavMeshSettings:");
            if (idx >= 0)
            {
                int gt = text.IndexOf("agentTypeID:", idx);
                if (gt > 0)
                {
                    int lineEnd = text.IndexOf('\n', gt);
                    string oldLine = text.Substring(gt, lineEnd - gt).TrimEnd();
                    text = text.Substring(0, gt) + "agentTypeID: " + EnemyAgentTypeID + text.Substring(lineEnd - 1 + 1);
                    File.WriteAllText(full, text);
                    Debug.Log("[NavFix] " + Path.GetFileName(scenePath) + " 的烘焙 Agent Type 改为 " + EnemyAgentTypeID + "（原为 " + oldLine + "）");
                }
            }
            AssetDatabase.ImportAsset(scenePath, ImportAssetOptions.ForceUpdate);

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            UnityEditor.AI.NavMeshBuilder.ClearAllNavMeshes();
            UnityEditor.AI.NavMeshBuilder.BuildNavMesh();

            var tri = NavMesh.CalculateTriangulation();
            Debug.Log("[NavFix] " + Path.GetFileName(scenePath) + " 烘焙完成：顶点 " + tri.vertices.Length);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // 复查
            int total = 0, ok2 = 0;
            foreach (var a in Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
            {
                total++;
                if (a.isOnNavMesh) ok2++;
            }
            Debug.Log("[NavFix] " + Path.GetFileName(scenePath) + " 复查：Agent " + total + " 个，已站在网格上的 " + ok2 + " 个");
        }
    }
}
