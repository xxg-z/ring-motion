using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace RingMotion.EditorTools
{
    public static class NavMeshProbe
    {
        public const string Level1 = "Assets/3DGamekit/Scripts/Scenes/GamePlay/Level1.unity";

        [MenuItem("RingMotion/NavMesh/探测敌人与网格距离")]
        public static void Probe()
        {
            var scene = EditorSceneManager.OpenScene(Level1, OpenSceneMode.Single);
            var agents = Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None);
            var tri = NavMesh.CalculateTriangulation();

            var sb = new StringBuilder();
            sb.AppendLine("[Probe] 顶点 " + tri.vertices.Length);
            if (tri.vertices.Length > 0)
            {
                Vector3 min = tri.vertices[0], max = tri.vertices[0];
                foreach (var v in tri.vertices) { min = Vector3.Min(min, v); max = Vector3.Max(max, v); }
                sb.AppendLine("[Probe] 网格包围盒 min=" + min.ToString("0.0") + " max=" + max.ToString("0.0"));
            }

            int inside = 0;
            foreach (var a in agents)
            {
                var p = a.transform.position;
                NavMeshHit hit;
                bool ok = NavMesh.SamplePosition(p, out hit, 5f, NavMesh.AllAreas);
                float d = ok ? Vector3.Distance(p, hit.position) : -1f;
                if (ok && d < 0.5f) inside++;
                NavMeshHit hitExact;
                bool exact = NavMesh.SamplePosition(p, out hitExact, 0.2f, NavMesh.AllAreas);
                sb.AppendLine("[Probe] " + a.gameObject.name + " pos=" + p.ToString("0.00")
                    + " agentType=" + a.agentTypeID
                    + (ok ? (" 最近网格点距=" + d.ToString("0.00") + (exact ? " (0.2m内有)" : " (0.2m内没有)")) : " 5m 内无网格"));
            }
            sb.AppendLine("[Probe] 距离<0.5m 的敌人: " + inside + "/" + agents.Length);
            Debug.Log(sb.ToString());
        }
    }
}
