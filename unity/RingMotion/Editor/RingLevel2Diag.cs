using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RingMotion.EditorTools
{
    /// <summary>诊断：Level2 的出生点候选对象（Start / FloorStart / Checkpoint1 / 任何 Spawn 名字）</summary>
    public static class RingLevel2Diag
    {
        public static void DumpSpawn()
        {
            EditorSceneManager.OpenScene("Assets/3DGamekit/Scripts/Scenes/GamePlay/Level2.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();
            sb.AppendLine("=== LEVEL2 SPAWN DIAG ===");

            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string n = t.name;
                if (n.IndexOf("Start", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    n.IndexOf("Spawn", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    !n.Equals("Checkpoint1", System.StringComparison.OrdinalIgnoreCase)) continue;

                var comps = t.GetComponents<Component>();
                var names = new StringBuilder();
                foreach (var c in comps)
                {
                    if (c == null) continue;
                    names.Append(c.GetType().Name).Append(',');
                }
                sb.AppendLine(string.Format("{0}\n   world pos={1}  euler={2}  components={3}",
                    Path(t), t.position.ToString("0.0"), t.eulerAngles.ToString("0.0"), names));
            }

            var dests = Object.FindObjectsByType<Gamekit3D.SceneTransitionDestination>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            sb.AppendLine("SceneTransitionDestination 数量 = " + dests.Length);
            foreach (var d in dests)
                sb.AppendLine(string.Format("  DEST {0}  pos={1}  euler={2}  tag={3}  active={4}",
                    Path(d.transform), d.transform.position.ToString("0.0"), d.transform.eulerAngles.ToString("0.0"),
                    d.destinationTag, d.gameObject.activeInHierarchy));

            Debug.Log(sb.ToString());
            EditorApplication.Exit(0);
        }

        static string Path(Transform t)
        {
            var s = t.name;
            while (t.parent != null) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }
    }
}
