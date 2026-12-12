using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RingMotion
{
    /// <summary>
    /// 把 3DGameKit 原来的「英文 TMP 对话」接管成中文对话框。
    ///
    /// 为什么这么做：Level01InformationZones/DialogueCanvas 里的文字是 TextMeshPro + Rajdhani 字体，
    /// 打包后字形出图异常（整行显示成一排白条），而且内容是英文（Where am I? Can I even move my legs?...）。
    /// 这里保留原对话框的立绘、底板和弹出动画，只把文字部分换成「微软雅黑 + 中文」的 uGUI 文本，
    /// 中文台词按原文案一一对应翻译；遇到没收录的句子就原样显示英文（至少不会是乱码）。
    /// </summary>
    public class RingMotionDialogue : MonoBehaviour
    {
        [Header("扫描间隔")]
        public float scanInterval = 0.4f;

        [Header("文本框（1920x1080 基准）")]
        public Vector2 boxSize = new Vector2(1320f, 96f);
        public Vector2 boxOffset = new Vector2(0f, 210f);
        public int fontSize = 26;

        [Header("开场旁白")]
        [Tooltip("进关后自动播一段中文旁白（相当于自己演示一次中文对话）")]
        public bool showIntroOnStart = true;
        public float introDelay = 4f;
        public float introSeconds = 9f;

        float m_IntroEnd = -1f;

        Gamekit3D.DialogueCanvasController m_Ctrl;
        GameObject m_Blur;
        Canvas m_Canvas;
        RectTransform m_Root;
        Text m_Body;
        float m_NextScan;
        string m_Shown = "";

        static Font s_Font;
        static Texture2D s_White;

        // ---------------- 中文台词表（按 3DGameKit 的英文原文关键词匹配）----------------
        static readonly (string key, string cn)[] s_Lines =
        {
            ("Where am I", "我这是在哪？腿还能动吗……试试 W、A、S、D，也许走着走着就找回感觉了。"),
            ("Can I jump", "按空格键应该能跳过这里，试试看？"),
            ("smash stuff", "看起来很适合砸东西！按下鼠标左键，让法杖尝尝力量。"),
            ("weird stepping stone", "这块会动的石台有点意思，踩上去看看会发生什么。"),
            ("This must open somehow", "这里应该能打开，四处走走找找机关。"),
            ("massive door crystals", "那些巨大的门水晶是干什么用的？附近应该还有别的开关。"),
        };

        static Font GetFont()
        {
            if (s_Font != null) return s_Font;
            string[] names = { "Microsoft YaHei UI", "Microsoft YaHei", "微软雅黑", "SimHei", "黑体", "SimSun", "宋体", "DengXian", "Segoe UI" };
            try { s_Font = Font.CreateDynamicFontFromOSFont(names, 32); } catch { }
            if (s_Font == null) { try { s_Font = Font.CreateDynamicFontFromOSFont("Arial", 32); } catch { } }
            if (s_Font == null) { try { s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { } }
            return s_Font;
        }

        static Texture2D White()
        {
            if (s_White != null) return s_White;
            s_White = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            s_White.SetPixel(0, 0, Color.white);
            s_White.Apply();
            s_White.hideFlags = HideFlags.HideAndDontSave;
            return s_White;
        }

        void Awake()
        {
            Build();
        }

        void Build()
        {
            var canvasGO = new GameObject("DialogueCanvasCN", typeof(RectTransform));
            canvasGO.transform.SetParent(transform, false);
            m_Canvas = canvasGO.AddComponent<Canvas>();
            m_Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            m_Canvas.sortingOrder = 31900;         // 压在 3DGameKit 对话框之上、我们的 HUD 之下
            var scaler = canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            m_Root = new GameObject("Box", typeof(RectTransform)).GetComponent<RectTransform>();
            m_Root.SetParent(canvasGO.transform, false);
            m_Root.anchorMin = new Vector2(0.5f, 0f);
            m_Root.anchorMax = new Vector2(0.5f, 0f);
            m_Root.pivot = new Vector2(0.5f, 0f);
            m_Root.anchoredPosition = boxOffset;
            m_Root.sizeDelta = boxSize;

            var bg = m_Root.gameObject.AddComponent<RawImage>();
            bg.texture = White();
            bg.color = new Color(0f, 0f, 0f, 0.62f);
            bg.raycastTarget = false;

            var textRT = new GameObject("Text", typeof(RectTransform)).GetComponent<RectTransform>();
            textRT.SetParent(m_Root, false);
            textRT.anchorMin = Vector2.zero;
            textRT.anchorMax = Vector2.one;
            textRT.offsetMin = new Vector2(20f, 10f);
            textRT.offsetMax = new Vector2(-20f, -10f);

            m_Body = textRT.gameObject.AddComponent<Text>();
            m_Body.font = GetFont();
            m_Body.fontSize = fontSize;
            m_Body.color = Color.white;
            m_Body.alignment = TextAnchor.MiddleCenter;
            m_Body.horizontalOverflow = HorizontalWrapMode.Wrap;
            m_Body.verticalOverflow = VerticalWrapMode.Overflow;
            m_Body.lineSpacing = 1.15f;
            m_Body.supportRichText = true;
            m_Body.raycastTarget = false;

            m_Root.gameObject.SetActive(false);
        }

        void Update()
        {
            if (Time.unscaledTime >= m_NextScan)
            {
                m_NextScan = Time.unscaledTime + Mathf.Max(0.1f, scanInterval);
                if (m_Ctrl == null) Scan();
            }

            // 不管有没有开旁白，原对话框的文字和白条都要关掉
            if (m_Ctrl != null) SuppressOriginal();

            // 开场旁白优先
            if (showIntroOnStart && m_IntroEnd < 0f && Time.unscaledTime > introDelay)
            {
                m_IntroEnd = Time.unscaledTime + introSeconds;
                m_Shown = s_Lines[0].cn;
                m_Body.text = m_Shown;
                Debug.Log("[RingMotion] 开场旁白（中文）：" + m_Shown);
            }
            if (m_IntroEnd > 0f)
            {
                bool on = Time.unscaledTime < m_IntroEnd;
                if (!on) m_IntroEnd = float.MaxValue;
                SetVisible(on);
                if (on) return;
            }

            if (m_Ctrl == null) { SetVisible(false); return; }

            bool visible = m_Ctrl.gameObject.activeInHierarchy;
            if (!visible) { SetVisible(false); return; }

            var tmpText = m_Ctrl.textMeshProUGUI;
            string en = tmpText != null ? tmpText.text : "";
            string cn = Translate(en);
            if (cn != m_Shown)
            {
                m_Shown = cn;
                m_Body.text = cn;
            }
            SetVisible(true);
        }

        void SetVisible(bool v)
        {
            if (m_Root != null && m_Root.gameObject.activeSelf != v) m_Root.gameObject.SetActive(v);
        }

        /// <summary>把 3DGameKit 原对话框的 TMP 文字关掉（打包后是一排白条），顺便关花屏的毛玻璃</summary>
        void SuppressOriginal()
        {
            var tmpText = m_Ctrl.textMeshProUGUI;
            if (tmpText != null && tmpText.enabled)
            {
                tmpText.enabled = false;
                Debug.Log("[RingMotion] 已关闭原对话框的 TMP 文字（打包后显示为白条）");
            }
            HideBlur();
        }

        void HideBlur()
        {
            if (m_Blur != null) return;
            string[] paths = { "UIBlur", "BG/UIBlur" };
            for (int i = 0; i < paths.Length; i++)
            {
                var t = m_Ctrl.transform.Find(paths[i]);
                if (t != null)
                {
                    t.gameObject.SetActive(false);
                    m_Blur = t.gameObject;
                    Debug.Log("[RingMotion] 已关闭对话框的 UIBlur（打包后花屏成白条）");
                    return;
                }
            }
        }

        void Scan()
        {
            m_Ctrl = FindObjectOfType<Gamekit3D.DialogueCanvasController>();
            if (m_Ctrl == null) return;
            Debug.Log("[RingMotion] 已接管对话框：" + m_Ctrl.name);
            SuppressOriginal();
        }

        static string Translate(string en)
        {
            if (string.IsNullOrEmpty(en)) return "";
            for (int i = 0; i < s_Lines.Length; i++)
            {
                if (en.IndexOf(s_Lines[i].key, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return s_Lines[i].cn;
            }
            return en;
        }
    }
}
