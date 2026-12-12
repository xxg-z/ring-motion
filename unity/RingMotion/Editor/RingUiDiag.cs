using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace RingMotion.EditorTools
{
    /// <summary>诊断：打开 Level1，打印所有 UI 文字组件 / TMP 字体 / 本地化设置。</summary>
    public static class RingUiDiag
    {
        public static void DumpUI()
        {
            var scene = EditorSceneManager.OpenScene("Assets/3DGamekit/Scripts/Scenes/GamePlay/Level1.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();
            sb.AppendLine("=== DIAG scene: " + scene.name + " ===");

            foreach (var t in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                sb.AppendLine(string.Format("[TMP] {0}  active={1}  font={2}  text=\"{3}\"",
                    Path(t.transform), t.gameObject.activeInHierarchy,
                    t.font == null ? "NULL" : t.font.name,
                    Short(t.text)));
            }

            foreach (var t in Object.FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                sb.AppendLine(string.Format("[UIText] {0}  active={1}  font={2}  text=\"{3}\"",
                    Path(t.transform), t.gameObject.activeInHierarchy,
                    t.font == null ? "NULL" : t.font.name,
                    Short(t.text)));
            }

            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine("[Canvas] " + Path(c.transform) + "  active=" + c.gameObject.activeInHierarchy + "  sort=" + c.sortingOrder);

            var tr = Object.FindObjectOfType<Gamekit3D.Translator>();
            if (tr == null) sb.AppendLine("[Translator] 场景里没有 Translator（运行时会在 Resources 里找）");
            else
            {
                sb.AppendLine("[Translator] " + Path(tr.transform) + "  index=" + tr.phrases.Count);
                for (int i = 0; i < tr.phrases.Count; i++)
                {
                    var p = tr.phrases[i];
                    sb.AppendLine(string.Format("   [{0}] {1}  ({2} 条)", i, p == null ? "NULL" : p.name + " / lang=" + p.language, p == null ? 0 : p.phrases.Count));
                }
            }

            var dz = Object.FindObjectsByType<Gamekit3D.DialogueCanvasController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var d in dz)
                sb.AppendLine("[DialogueCtrl] " + Path(d.transform) + " active=" + d.gameObject.activeInHierarchy);

            Debug.Log(sb.ToString());
            EditorApplication.Exit(0);
        }

        static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\n", " ");
            return s.Length > 60 ? s.Substring(0, 60) + "…" : s;
        }

        static string Path(Transform t)
        {
            var s = t.name;
            while (t.parent != null) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }
    }
}
