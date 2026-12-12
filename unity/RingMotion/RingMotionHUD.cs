using UnityEngine;
using UnityEngine.UI;

namespace RingMotion
{
    /// <summary>
    /// 屏幕 HUD（全部用 uGUI 在运行时生成，中文走系统「微软雅黑」动态字体，不会出现乱码/方块）。
    ///   F1  显示 / 隐藏左下角信息条
    ///   实时显示：传感器连接状态、挤压量、pitch / yaw、手势状态
    ///   实时反馈：R 重新标定的进度与结果、Y 归零提示
    /// 准星：平时淡白十字，攻击瞬间放大变橙色（第一视角看不到自己身体，得给反馈）
    /// </summary>
    public class RingMotionHUD : MonoBehaviour
    {
        public RingSerialLink link;
        public RingMotionGestures gestures;
        public RingMotionBootstrap bootstrap;
        public RingInteraction interaction;

        public bool show = true;
        public KeyCode toggleKey = KeyCode.F1;

        [Header("字号（1920x1080 基准下的像素）")]
        public int infoFontSize = 20;
        public int hintFontSize = 15;
        public int toastFontSize = 24;

        Canvas m_Canvas;
        RectTransform m_Panel;
        Text m_Info;
        Text m_Hint;
        Text m_Toast;
        RawImage m_ToastBg;
        RawImage m_CrossH, m_CrossV;
        RawImage m_BarBg, m_BarFill;
        float m_Flash;

        static Font s_Font;
        static Texture2D s_White;

        // ---------------- 字体 ----------------
        /// <summary>取系统里的中文字体（雅黑优先），动态字体可以直接渲染中文</summary>
        static Font GetFont()
        {
            if (s_Font != null) return s_Font;
            string[] names = { "Microsoft YaHei UI", "Microsoft YaHei", "微软雅黑", "SimHei", "黑体", "SimSun", "宋体", "DengXian", "Segoe UI" };
            try { s_Font = Font.CreateDynamicFontFromOSFont(names, 32); } catch { }
            if (s_Font == null)
            {
                try { s_Font = Font.CreateDynamicFontFromOSFont("Arial", 32); } catch { }
            }
            if (s_Font == null)
            {
                try { s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            }
            if (s_Font == null)
            {
                try { s_Font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            }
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

        // ---------------- 构建 ----------------
        void Awake()
        {
            Build();
        }

        RectTransform NewRect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        Text NewText(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
                     int size2, Color color, TextAnchor align, FontStyle style)
        {
            var rt = NewRect(name, parent, anchor, pivot, pos, size);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = GetFont();
            t.fontSize = size2;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 1.15f;
            t.raycastTarget = false;
            return t;
        }

        void Build()
        {
            var canvasGO = new GameObject("HUDCanvas", typeof(RectTransform));
            canvasGO.transform.SetParent(transform, false);
            m_Canvas = canvasGO.AddComponent<Canvas>();
            m_Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            m_Canvas.sortingOrder = 32000;
            var scaler = canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // ---- 左下角信息面板 ----
            var panel = NewRect("InfoPanel", canvasGO.transform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                                new Vector2(24f, 24f), new Vector2(980f, 150f));
            m_Panel = panel;
            var bg = panel.gameObject.AddComponent<RawImage>();
            bg.texture = White();
            bg.color = new Color(0f, 0f, 0f, 0.55f);
            bg.raycastTarget = false;

            m_Info = NewText("Info", panel, new Vector2(0f, 1f), new Vector2(0f, 1f),
                             new Vector2(18f, -14f), new Vector2(940f, 96f),
                             infoFontSize, Color.white, TextAnchor.UpperLeft, FontStyle.Normal);
            m_Hint = NewText("Hint", panel, new Vector2(0f, 0f), new Vector2(0f, 0f),
                             new Vector2(18f, 12f), new Vector2(940f, 26f),
                             hintFontSize, new Color(0.72f, 0.76f, 0.8f, 1f), TextAnchor.LowerLeft, FontStyle.Normal);

            // ---- 准星 ----
            var h = NewRect("CrossH", canvasGO.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 2f));
            m_CrossH = h.gameObject.AddComponent<RawImage>();
            m_CrossH.texture = White(); m_CrossH.raycastTarget = false;

            var v = NewRect("CrossV", canvasGO.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 18f));
            m_CrossV = v.gameObject.AddComponent<RawImage>();
            m_CrossV.texture = White(); m_CrossV.raycastTarget = false;

            // ---- 中下方提示（标定 / 连接状态）----
            var toastBgRT = NewRect("ToastBg", canvasGO.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 352f), new Vector2(1400f, 46f));
            m_ToastBg = toastBgRT.gameObject.AddComponent<RawImage>();
            m_ToastBg.texture = White();
            m_ToastBg.color = new Color(0f, 0f, 0f, 0.45f);
            m_ToastBg.raycastTarget = false;

            m_Toast = NewText("Toast", canvasGO.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                              new Vector2(0f, 352f), new Vector2(1400f, 40f),
                              toastFontSize, new Color(1f, 0.85f, 0.3f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold);

            var barBg = NewRect("BarBg", canvasGO.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 330f), new Vector2(420f, 8f));
            m_BarBg = barBg.gameObject.AddComponent<RawImage>();
            m_BarBg.texture = White(); m_BarBg.raycastTarget = false;
            m_BarBg.color = new Color(0f, 0f, 0f, 0.5f);

            var barFill = NewRect("BarFill", barBg, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 8f));
            m_BarFill = barFill.gameObject.AddComponent<RawImage>();
            m_BarFill.texture = White(); m_BarFill.raycastTarget = false;
            m_BarFill.color = new Color(0.4f, 1f, 0.5f, 1f);
        }

        // ---------------- 每帧刷新 ----------------
        void Update()
        {
            if (Input.GetKeyDown(toggleKey)) show = !show;
            if (m_Panel != null && m_Panel.gameObject.activeSelf != show) m_Panel.gameObject.SetActive(show);

            m_Flash = Mathf.Max(0f, m_Flash - Time.unscaledDeltaTime);
            if (gestures != null && gestures.Attack) m_Flash = 0.2f;

            RefreshCrosshair();
            RefreshInfo();
            RefreshToast();
        }

        void RefreshCrosshair()
        {
            if (m_CrossH == null) return;
            float f = Mathf.Clamp01(m_Flash / 0.2f);
            float len = Mathf.Lerp(18f, 54f, f);
            float th = Mathf.Lerp(2f, 4f, f);
            m_CrossH.rectTransform.sizeDelta = new Vector2(len, th);
            m_CrossV.rectTransform.sizeDelta = new Vector2(th, len);
            var c = Color.Lerp(new Color(1f, 1f, 1f, 0.5f), new Color(1f, 0.72f, 0.15f, 1f), f);
            m_CrossH.color = c;
            m_CrossV.color = c;
        }

        void RefreshInfo()
        {
            if (m_Info == null) return;
            m_Info.text = Line1() + "\n" + Line2() + "\n" + Line3();
            if (m_Hint != null) m_Hint.text = Line4();
        }

        string Line1()
        {
            string who;
            if (bootstrap == null) who = "初始化中…";
            else if (bootstrap.PlayerFound) who = bootstrap.PlayerName;
            else who = "<color=#ffcc44>等待 Ellen 生成…</color>";
            return "<b>RingMotion 体感</b>　人物：" + who;
        }

        string Line2()
        {
            if (link == null) return "传感器：—";
            if (!link.Connected)
                return "传感器：<color=#ff6b6b>未连接</color>　（先运行 RingPulseBridge，或按 1_启动传感器桥接.bat）　键盘兜底：A/D 转　W 走　S 蹲　空格 跳　左键 攻击　E/Q 交互";
            string hrc = link.HeartDanger ? "<color=#ff5050>{0} bpm !!</color>"
                       : link.HeartWarn ? "<color=#ffcc44>{0} bpm</color>"
                       : (link.FingerOn ? "<color=#66ff66>{0} bpm</color>" : "<color=#8899aa>--</color>");
            string hr = string.Format(hrc, link.HeartRate);
            return string.Format("传感器：<color=#66ff66>已连接</color> {0}ms　挤压 {1:0.00}　pitch {2:+0;-0;0}°　yaw {3:+0;-0;0}°　步频 {4}步/分　心率 {5}",
                link.AgeMs, link.Deform, link.Pitch, link.Yaw, link.StepCadence, hr);
        }

        string Line3()
        {
            if (gestures == null) return "";
            string tgt = interaction != null && interaction.HasTarget
                ? "　交互目标：<color=#7fd4ff>" + interaction.TargetName + "</color>"
                : "";
            return string.Format("状态：<b>{0}</b>　转向 {1:+0;-0;0}°/s　前进 {2:0.0}　跳跃 {3}　下蹲 {4}{5}",
                gestures.StateText, gestures.TurnRate, gestures.Forward,
                gestures.Jump ? "<color=#66ff66>是</color>" : "否",
                gestures.Crouch ? "<color=#66ff66>是</color>" : "否", tgt);
        }

        string Line4()
        {
            string zero = link != null ? ("pitch 零点 " + link.PitchZero.ToString("0") + "°　") : "";
            string signs = gestures != null
                ? ("P 翻上下(" + (gestures.pitchSign > 0 ? "+" : "-") + ")　T 翻左右(" + (gestures.yawSign > 0 ? "+" : "-") + ")　")
                : "";
            string sensors = link != null && link.Connected
                ? ("环MPU" + (link.RingMpuOk ? "✓" : "✗") + " 腿MPU" + (link.LegMpuOk ? "✓" : "✗")
                   + " 心率" + (link.HeartSensorOk ? "✓" : "✗") + " 应变" + (link.StrainOk ? "✓" : "✗") + "　")
                : "";
            return sensors + zero + signs + "<b>R 标定</b>　<b>Y yaw归零</b>　V 视角　F1 隐藏";
        }

        void RefreshToast()
        {
            if (m_Toast == null) return;

            bool calibrating = link != null && link.Calibrating;
            if (m_BarBg != null) m_BarBg.gameObject.SetActive(calibrating);

            if (calibrating)
            {
                float p = Mathf.Clamp01(link.CalibProgress);
                if (m_BarFill != null) m_BarFill.rectTransform.sizeDelta = new Vector2(420f * p, 8f);
                m_Toast.color = new Color(0.55f, 1f, 0.6f, 1f);
                m_Toast.text = string.Format("重新标定中… 保持环竖直静止　{0:0}%", p * 100f);
                if (m_ToastBg != null) m_ToastBg.enabled = true;
                return;
            }

            if (link != null && Time.unscaledTime < link.StatusUntil && !string.IsNullOrEmpty(link.StatusText))
            {
                m_Toast.color = new Color(1f, 0.87f, 0.35f, 1f);
                m_Toast.text = link.StatusText;
                if (m_ToastBg != null) m_ToastBg.enabled = true;
                return;
            }

            if (link != null && !link.Connected)
            {
                m_Toast.color = new Color(1f, 0.72f, 0.72f, 1f);
                m_Toast.text = "传感器未连接：先开 RingPulseBridge，再按 R 重新标定";
                if (m_ToastBg != null) m_ToastBg.enabled = true;
                return;
            }

            m_Toast.text = "";
            if (m_ToastBg != null) m_ToastBg.enabled = false;
        }
    }
}
