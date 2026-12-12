using UnityEngine;

namespace RingGame
{
    /// <summary>IMGUI HUD for every screen. Virtual canvas 1920x1080, scaled to the real screen.</summary>
    public class RingHUD : MonoBehaviour
    {
        public RingGameDirector director;
        public RingGestures gestures;
        public RingLink link;
        public RingCalibration calibration;

        Font font;
        Texture2D white, round, heart;
        GUIStyle stTitle, stBig, stH1, stBody, stSmall;
        bool m_ShowDebug;
        static bool showDebug;

        static readonly Color C_Ink = new Color(0.96f, 0.97f, 1f);
        static readonly Color C_Dim = new Color(0.70f, 0.75f, 0.85f);
        static readonly Color C_Gold = new Color(1f, 0.80f, 0.35f);
        static readonly Color C_Mint = new Color(0.45f, 0.95f, 0.72f);
        static readonly Color C_Rose = new Color(1f, 0.38f, 0.48f);
        static readonly Color C_Blue = new Color(0.45f, 0.72f, 1f);
        static readonly Color C_Panel = new Color(0.05f, 0.07f, 0.12f, 0.88f);

        void Awake()
        {
            if (director == null) director = GetComponent<RingGameDirector>();
            if (gestures == null) gestures = GetComponent<RingGestures>();
            if (link == null) link = GetComponent<RingLink>();
            if (calibration == null) calibration = GetComponent<RingCalibration>();
        }

        void Update()
        {
            if (SafeInput.KeyDown(KeyCode.F3)) m_ShowDebug = !m_ShowDebug;
        }

        void EnsureStyle()
        {
            if (white == null)
            {
                white = new Texture2D(1, 1);
                white.SetPixel(0, 0, Color.white);
                white.Apply();
            }
            if (round == null)
            {
                int S = 24, R = 10;
                round = new Texture2D(S, S, TextureFormat.RGBA32, false);
                var px = new Color[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float dx = Mathf.Max(0, Mathf.Max(R - x, x - (S - 1 - R)));
                        float dy = Mathf.Max(0, Mathf.Max(R - y, y - (S - 1 - R)));
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        px[y * S + x] = new Color(1, 1, 1, Mathf.Clamp01(R - d + 0.5f));
                    }
                round.SetPixels(px);
                round.Apply();
                round.wrapMode = TextureWrapMode.Clamp;
            }
            if (heart == null)
            {
                int S = 128;
                heart = new Texture2D(S, S, TextureFormat.RGBA32, false);
                var px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                {
                    for (int x = 0; x < S; x++)
                    {
                        float nx = ((x + 0.5f) / S * 2f - 1f) * 1.22f;
                        float ny = ((y + 0.5f) / S * 2f - 1f) * 1.22f;
                        float a = nx * nx + ny * ny - 1f;
                        float f = a * a * a - nx * nx * ny * ny * ny;
                        float alpha = Mathf.Clamp01(-f * 26f);
                        px[y * S + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                    }
                }
                heart.SetPixels32(px);
                heart.Apply();
                heart.wrapMode = TextureWrapMode.Clamp;
                heart.filterMode = FilterMode.Bilinear;
            }
            if (font == null)
            {
                try { font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" }, 24); }
                catch { font = null; }
            }
            if (stTitle == null)
            {
                stTitle = Mk(56, C_Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
                stBig = Mk(40, C_Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
                stH1 = Mk(28, C_Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                stBody = Mk(22, C_Ink, TextAnchor.MiddleLeft);
                stSmall = Mk(19, C_Dim, TextAnchor.MiddleLeft);
            }
        }

        GUIStyle Mk(int size, Color c, TextAnchor anchor, FontStyle fs = FontStyle.Normal)
        {
            var s = new GUIStyle(GUI.skin.label);
            if (font != null) s.font = font;
            s.fontSize = size;
            s.normal.textColor = c;
            s.alignment = anchor;
            s.fontStyle = fs;
            s.wordWrap = false;
            s.richText = true;
            return s;
        }

        void OnGUI()
        {
            EnsureStyle();
            if (SafeInput.KeyDown(KeyCode.F3)) showDebug = !showDebug;
            float scale = Screen.height / 1080f;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1920f * scale) * 0.5f, 0f, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));

            if (director == null) { GUI.matrix = old; return; }
            switch (director.State)
            {
                case RingGameDirector.Phase.Calibrate: DrawCalibration(); break;
                case RingGameDirector.Phase.Title: DrawTitle(); break;
                case RingGameDirector.Phase.Intro: DrawIntro(); break;
                case RingGameDirector.Phase.Playing: DrawPlayHud(); break;
                case RingGameDirector.Phase.Cleared: DrawCleared(); break;
                case RingGameDirector.Phase.Failed: DrawFailed(); break;
                case RingGameDirector.Phase.Won: DrawWon(); break;
            }
            if (m_ShowDebug) DrawDebug();
            GUI.matrix = old;
        }

        // ------------------------------------------------------------------ primitives
        void Panel(Rect r, Color c, float radius = 14f)
        {
            var prev = GUI.color;
            GUI.color = c;
            if (radius <= 0.5f) GUI.DrawTexture(r, white);
            else
            {
                var inner = new Rect(r.x + radius, r.y + radius, r.width - radius * 2, r.height - radius * 2);
                GUI.DrawTexture(inner, white);
                GUI.DrawTexture(new Rect(r.x, r.y, r.width, radius), white);
                GUI.DrawTexture(new Rect(r.x, r.yMax - radius, r.width, radius), white);
                GUI.DrawTexture(new Rect(r.x, inner.y, radius, inner.height), white);
                GUI.DrawTexture(new Rect(r.xMax - radius, inner.y, radius, inner.height), white);
                for (int i = 0; i < 4; i++)
                {
                    float cx = (i % 2 == 0) ? r.x : r.xMax - radius * 2;
                    float cy = (i < 2) ? r.y : r.yMax - radius * 2;
                    GUI.DrawTextureWithTexCoords(new Rect(cx, cy, radius * 2, radius * 2), round, new Rect(0, 0, 1, 1));
                }
            }
            GUI.color = prev;
        }

        void Bar(Rect r, float value, Color fill, Color bg)
        {
            Panel(r, bg, 6f);
            value = Mathf.Clamp01(value);
            if (value > 0.001f) Panel(new Rect(r.x, r.y, r.width * value, r.height), fill, 6f);
        }

        void Lbl(Rect r, string text, GUIStyle style) { GUI.Label(r, text, style); }
        float Pulse(float speed = 3.2f) { return 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * speed)); }
        void Dim(Color c) { var prev = GUI.color; GUI.color = c; GUI.DrawTexture(new Rect(0, 0, 1920, 1080), white); GUI.color = prev; }

        void Stars(Rect r, int n, int total)
        {
            for (int i = 0; i < total; i++)
                Lbl(new Rect(r.x + i * 40f, r.y, 34f, r.height), "★",
                    Mk(30, i < n ? C_Gold : new Color(1, 1, 1, 0.15f), TextAnchor.MiddleCenter));
        }

        void Hearts(Rect r, int cur, int max)
        {
            if (heart == null) return;
            float size = Mathf.Min(r.height, 46f);
            float gap = size * 0.14f;
            for (int i = 0; i < max; i++)
            {
                var rr = new Rect(r.x + i * (size + gap), r.y + (r.height - size) * 0.5f, size, size);
                var prev = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.42f);
                GUI.DrawTexture(new Rect(rr.x + 2f, rr.y + 3f, rr.width, rr.height), heart, ScaleMode.ScaleToFit, true);
                GUI.color = i < cur ? new Color(1f, 0.32f, 0.42f, 1f) : new Color(1f, 1f, 1f, 0.15f);
                GUI.DrawTexture(rr, heart, ScaleMode.ScaleToFit, true);
                GUI.color = prev;
            }
        }

        // ------------------------------------------------------------------ calibration
        void DrawCalibration()
        {
            Panel(new Rect(0, 0, 1920, 1080), new Color(0.02f, 0.04f, 0.08f, 0.90f), 0f);
            Panel(new Rect(430, 190, 1060, 690), C_Panel, 22f);
            Panel(new Rect(430, 190, 1060, 5f), C_Mint, 0f);

            Lbl(new Rect(450, 220, 1020, 50), "健身环标定", Mk(42, C_Mint, TextAnchor.MiddleCenter, FontStyle.Bold));
            Lbl(new Rect(450, 272, 1020, 34), "五步：静止 → 向左 → 回竖直 → 向右 → 向下", stSmall);

            if (calibration == null) { Lbl(new Rect(450, 340, 1020, 44), "标定组件缺失", stBody); return; }

            string big = calibration.Step == 1 ? "① 保持环竖直静止"
                       : calibration.Step == 2 ? "② 抱着环，身体向左转一下"
                       : calibration.Step == 3 ? "③ 把环转回竖直静止"
                       : calibration.Step == 4 ? "④ 抱着环，身体向右转一下"
                       : "⑤ 把环向下压到底";
            Lbl(new Rect(450, 340, 1020, 60), big, Mk(40, C_Ink, TextAnchor.MiddleCenter, FontStyle.Bold));
            Bar(new Rect(560, 424, 800, 20), calibration.StepProgress, C_Mint, new Color(1, 1, 1, 0.12f));

            string live = link != null && link.Connected
                ? $"roll {link.Roll:0}°   pitch {link.Pitch:0}°   力度 {link.Force:0.00}"
                : "未连接健身环：可用键盘测试（空格=发射）";
            Lbl(new Rect(450, 470, 1020, 34), live, Mk(22, link != null && link.Connected ? C_Mint : C_Gold, TextAnchor.MiddleCenter));

            Lbl(new Rect(450, 540, 1020, 34), "抱着环把整个身体向左/右转一下 → 人物转 45°，向下压环 > 40° 才前进", stSmall);
            Lbl(new Rect(450, 580, 1020, 34), "标定后的竖直方向就是这一整局的静止基准", stSmall);
            if (!string.IsNullOrEmpty(calibration.Warning))
                Lbl(new Rect(450, 640, 1020, 34), calibration.Warning, Mk(22, C_Rose, TextAnchor.MiddleCenter, FontStyle.Bold));
            Lbl(new Rect(430, 800, 1060, 40), "按【发射键】或 空格 可跳过标定", Mk(20, C_Dim, TextAnchor.MiddleCenter));
        }

        // ------------------------------------------------------------------ title
        void DrawTitle()
        {
            Panel(new Rect(0, 0, 1920, 1080), new Color(0.02f, 0.04f, 0.08f, 0.84f), 0f);
            Panel(new Rect(330, 96, 1260, 888), C_Panel, 22f);
            Panel(new Rect(330, 96, 1260, 5f), C_Gold, 0f);

            Lbl(new Rect(350, 124, 1220, 86), "环 力 远 征", stTitle);
            Lbl(new Rect(350, 208, 1220, 36), "Ring Odyssey · 3D 健身环闯关", Mk(24, C_Dim, TextAnchor.MiddleCenter));
            Lbl(new Rect(350, 252, 1220, 32), "5 关 · 越往后越难 · 失败从当前这一关重来", Mk(21, C_Mint, TextAnchor.MiddleCenter));

            float y = 312f;
            float tFwd = gestures != null ? gestures.forwardThreshold : 55f;
            float tJump = gestures != null ? gestures.jumpThreshold : 40f;
            string[,] rows =
            {
                { "身体向左转一下", "人物和视角左转 45°" },
                { "身体向右转一下", "人物和视角右转 45°" },
                { "向下压环 > " + tFwd.ToString("0") + "°", "向前行走" },
                { "上抬环 > " + tJump.ToString("0") + "°", "跳跃" },
                { "挤压环（发射键）", "攻击；关卡界面用来进入 / 重开" },
                { "大幅左右摇环", "攒狂暴能量，满 100% 无敌 6 秒" },
                { "C / T", "C 重新标定竖直，T 反转左右" },
            };
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                float ry = y + i * 48f;
                Panel(new Rect(390, ry, 420, 44), new Color(1f, 1f, 1f, 0.06f), 8f);
                Lbl(new Rect(408, ry, 400, 44), rows[i, 0], Mk(21, C_Gold, TextAnchor.MiddleLeft, FontStyle.Bold));
                Lbl(new Rect(836, ry, 700, 44), rows[i, 1], stBody);
            }

            string dev = link != null && link.Connected ? $"健身环已连接（{link.Source}）" : "健身环未连接 · 键盘测试：A/D 转向 W 前进 K 跳 J 攻击 空格 发射";
            Lbl(new Rect(390, 700, 1140, 32), dev, Mk(20, link != null && link.Connected ? C_Mint : C_Gold, TextAnchor.MiddleLeft));
            Lbl(new Rect(390, 736, 1140, 32), $"最高分 {director.BestScore}    当前进度 第 {director.LevelIndex + 1} / {director.LevelCount} 关", Mk(20, C_Dim, TextAnchor.MiddleLeft));
            if (!string.IsNullOrEmpty(director.CalibrationWarning))
                Lbl(new Rect(390, 772, 1140, 32), director.CalibrationWarning, Mk(20, C_Rose, TextAnchor.MiddleLeft));

            Lbl(new Rect(330, 866, 1260, 56), "按【发射键】开始", Mk(32, new Color(1f, 0.95f, 0.6f, Pulse()), TextAnchor.MiddleCenter, FontStyle.Bold));
        }

        // ------------------------------------------------------------------ intro
        void DrawIntro()
        {
            var lv = director.Current;
            if (lv == null) return;
            Panel(new Rect(0, 0, 1920, 1080), new Color(0.02f, 0.04f, 0.08f, 0.76f), 0f);
            Panel(new Rect(400, 150, 1120, 780), C_Panel, 22f);
            Panel(new Rect(400, 150, 1120, 5f), C_Blue, 0f);

            Lbl(new Rect(420, 178, 1080, 36), director.RetriedLastRun ? "本 关 重 新 开 始" : "第 " + (director.LevelIndex + 1) + " 关", Mk(22, C_Blue, TextAnchor.MiddleCenter));
            Lbl(new Rect(420, 216, 1080, 66), lv.title, Mk(46, C_Ink, TextAnchor.MiddleCenter, FontStyle.Bold));
            Stars(new Rect(900, 286, 200, 36), lv.difficulty, 5);

            Panel(new Rect(440, 340, 1040, 128), new Color(1f, 1f, 1f, 0.07f), 12f);
            Lbl(new Rect(466, 354, 220, 30), "本关目标", Mk(19, C_Mint, TextAnchor.MiddleLeft, FontStyle.Bold));
            Lbl(new Rect(466, 386, 990, 44), lv.objective, Mk(32, C_Ink, TextAnchor.MiddleLeft, FontStyle.Bold));
            string limits = lv.timeLimit > 0f ? $"限时 {lv.timeLimit:0} 秒" : "不限时";
            Lbl(new Rect(466, 432, 990, 30), $"水晶 {lv.crystals} · 击杀 {lv.kills} · {limits} · 血量 {director.MaxHearts} 颗心", stBody);

            Lbl(new Rect(440, 486, 1040, 30), "怎么玩", Mk(19, C_Gold, TextAnchor.MiddleLeft, FontStyle.Bold));
            Lbl(new Rect(440, 518, 1040, 70), string.IsNullOrEmpty(lv.howTo) ? lv.tip : lv.howTo, Mk(23, C_Ink, TextAnchor.UpperLeft));
            Lbl(new Rect(440, 592, 1040, 34), "提示：" + lv.tip, Mk(20, C_Dim, TextAnchor.MiddleLeft));

            Lbl(new Rect(400, 790, 1120, 52), "按【发射键】进入本关", Mk(30, new Color(1f, 0.95f, 0.6f, Pulse()), TextAnchor.MiddleCenter, FontStyle.Bold));
        }

        // ------------------------------------------------------------------ play hud
        void DrawPlayHud()
        {
            var lv = director.Current;
            if (lv == null) return;

            Panel(new Rect(36, 30, 380, 92), C_Panel, 14f);
            Hearts(new Rect(56, 38, 340, 52), director.Hearts, director.MaxHearts);

            Panel(new Rect(560, 26, 800, 132), C_Panel, 14f);
            Lbl(new Rect(582, 34, 760, 32), lv.title + (lv.timeLimit > 0f ? "" : "  ·  不限时"), Mk(21, C_Blue, TextAnchor.MiddleLeft, FontStyle.Bold));
            float cy = 74f;
            if (lv.crystals > 0)
            {
                Lbl(new Rect(582, cy, 190, 28), $"水晶 {director.CrystalsGot}/{lv.crystals}", Mk(19, C_Ink, TextAnchor.MiddleLeft));
                Bar(new Rect(790, cy + 3, 260, 20), (float)director.CrystalsGot / Mathf.Max(1, lv.crystals), C_Blue, new Color(1, 1, 1, 0.12f));
                cy += 34f;
            }
            if (lv.kills > 0)
            {
                Lbl(new Rect(582, cy, 190, 28), $"击杀 {director.Kills}/{lv.kills}", Mk(19, C_Ink, TextAnchor.MiddleLeft));
                Bar(new Rect(790, cy + 3, 260, 20), (float)director.Kills / Mathf.Max(1, lv.kills), C_Rose, new Color(1, 1, 1, 0.12f));
            }
            Lbl(new Rect(1090, 52, 250, 58), $"{director.Score}", Mk(38, C_Gold, TextAnchor.MiddleRight, FontStyle.Bold));

            if (lv.timeLimit > 0f)
            {
                bool warn = director.TimeLeft < 15f;
                Panel(new Rect(1420, 30, 460, 92), warn ? new Color(0.38f, 0.05f, 0.1f, 0.92f) : C_Panel, 14f);
                var col = warn ? (Pulse(6f) > 0.6f ? C_Rose : C_Ink) : C_Ink;
                Lbl(new Rect(1442, 46, 420, 50), $"{Mathf.Max(0f, director.TimeLeft):0} s", Mk(40, col, TextAnchor.MiddleLeft, FontStyle.Bold));
            }

            Vector3 pos;
            string label;
            float dist;
            if (director.NearestObjective(out pos, out label, out dist))
            {
                string arrow = DirectionArrow(pos);
                Panel(new Rect(600, 176, 720, 60), new Color(0.05f, 0.07f, 0.12f, 0.8f), 12f);
                Lbl(new Rect(620, 176, 680, 60), $"最近的{label}   {dist:0} 米   {arrow}", Mk(24, C_Mint, TextAnchor.MiddleLeft, FontStyle.Bold));
            }

            Panel(new Rect(36, 966, 300, 44), C_Panel, 10f);
            Lbl(new Rect(44, 962, 44, 48), "⚡", Mk(26, C_Gold, TextAnchor.MiddleCenter, FontStyle.Bold));
            Bar(new Rect(94, 981, 230, 14), gestures != null ? gestures.Energy : 0f, C_Gold, new Color(1, 1, 1, 0.12f));

            if (director.Raging)
            {
                Dim(new Color(1f, 0.55f, 0.2f, 0.06f + 0.04f * Pulse(8f)));
                Lbl(new Rect(0, 250, 1920, 70), "狂 暴", Mk(56, new Color(1f, 0.75f, 0.35f, Pulse(7f)), TextAnchor.MiddleCenter, FontStyle.Bold));
            }

            if (showDebug && link != null && gestures != null)
            {
                Panel(new Rect(1350, 946, 534, 108), new Color(0f, 0f, 0f, 0.72f), 10f);
                Lbl(new Rect(1366, 952, 510, 26), "F3 debug", Mk(17, C_Dim, TextAnchor.MiddleLeft));
                Lbl(new Rect(1366, 976, 510, 26), $"pitch {link.Pitch:0.0}  roll {link.Roll:0.0}  force {link.Force:0.00}", Mk(19, C_Ink, TextAnchor.MiddleLeft));
                Lbl(new Rect(1366, 1002, 510, 26),
                    $"steer {gestures.Steer:0.00} (thr {gestures.ActiveTurnThreshold:0})   fwd {gestures.Forward:0.00} (thr {gestures.forwardThreshold:0})",
                    Mk(18, C_Mint, TextAnchor.MiddleLeft));
            }
        }

        string DirectionArrow(Vector3 target)
        {
            var cam = Camera.main;
            if (cam == null) return "";
            Vector3 to = target - cam.transform.position;
            float ang = Vector3.SignedAngle(cam.transform.forward, to, Vector3.up);
            float a = Mathf.Abs(ang);
            if (a < 30f) return "▲ 正前方";
            if (a > 150f) return "▼ 在你身后";
            return ang > 0f ? "▶ 右侧" : "◀ 左侧";
        }

        void DrawDebug()
        {
            if (link == null || gestures == null) return;
            string txt = $"roll {link.Roll:0.0}°  dev {gestures.Dev:0.0}°  speed {gestures.RollSpeed:0}/s\n" +
                         $"pitch {link.Pitch:0.0}°   force {link.Force:0.00}   {(link.Connected ? "连接" : "未连接")}\n" +
                         $"steer {gestures.Steer:0.00}  pendingYaw {gestures.PendingYaw:0}  side {gestures.LastFlickSide}  fwd {gestures.Forward:0.00}\n" +
                         $"sign {gestures.steerSign:0}/{gestures.forwardSign:0}   fps {(1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)):0}";
            Panel(new Rect(1300, 600, 580, 200), new Color(0f, 0f, 0f, 0.78f), 10f);
            GUI.Label(new Rect(1320, 612, 560, 180), txt, Mk(22, Color.white, TextAnchor.UpperLeft));
        }

        // ------------------------------------------------------------------ result screens
        void DrawCleared()
        {
            Panel(new Rect(0, 0, 1920, 1080), new Color(0.02f, 0.05f, 0.08f, 0.80f), 0f);
            Panel(new Rect(520, 260, 880, 560), C_Panel, 22f);
            Panel(new Rect(520, 260, 880, 5f), C_Mint, 0f);
            Lbl(new Rect(540, 300, 840, 70), "过 关", Mk(54, C_Mint, TextAnchor.MiddleCenter, FontStyle.Bold));
            var lv = director.Current;
            Lbl(new Rect(540, 378, 840, 40), lv != null ? lv.title : "", Mk(26, C_Ink, TextAnchor.MiddleCenter));
            Lbl(new Rect(560, 450, 800, 40), $"本关得分  {director.Score}     用时 {director.Elapsed:0.0}s     剩余心心 {director.Hearts}", Mk(24, C_Ink, TextAnchor.MiddleCenter));
            Lbl(new Rect(560, 496, 800, 40), $"累计 {director.TotalScore}     最高分 {director.BestScore}", Mk(22, C_Dim, TextAnchor.MiddleCenter));

            bool last = director.LevelIndex + 1 >= director.LevelCount;
            Lbl(new Rect(540, 570, 840, 34), last ? "全部关卡完成" : $"下一关：第 {director.LevelIndex + 2} 关", Mk(22, C_Blue, TextAnchor.MiddleCenter));
            Lbl(new Rect(520, 700, 880, 52), last ? "按【发射键】查看结果" : "按【发射键】进入下一关", Mk(30, new Color(1f, 0.95f, 0.6f, Pulse()), TextAnchor.MiddleCenter, FontStyle.Bold));
        }

        void DrawFailed()
        {
            Panel(new Rect(0, 0, 1920, 1080), new Color(0.10f, 0.02f, 0.04f, 0.82f), 0f);
            Panel(new Rect(520, 300, 880, 460), C_Panel, 22f);
            Panel(new Rect(520, 300, 880, 5f), C_Rose, 0f);
            Lbl(new Rect(540, 340, 840, 70), "失 败", Mk(52, C_Rose, TextAnchor.MiddleCenter, FontStyle.Bold));
            Lbl(new Rect(540, 424, 840, 40), "原因：" + (string.IsNullOrEmpty(director.FailReason) ? "未达成目标" : director.FailReason), Mk(26, C_Ink, TextAnchor.MiddleCenter));
            var lv = director.Current;
            Lbl(new Rect(540, 478, 840, 36), $"失败关卡：{(lv != null ? lv.title : "")}", Mk(21, C_Dim, TextAnchor.MiddleCenter));
            Lbl(new Rect(540, 520, 840, 36), $"本关进度：水晶 {director.CrystalsGot}/{lv?.crystals} · 击杀 {director.Kills}/{lv?.kills}", Mk(21, C_Dim, TextAnchor.MiddleCenter));
            Lbl(new Rect(520, 620, 880, 52), "按【发射键】重新开始本轮游戏", Mk(30, new Color(1f, 0.95f, 0.6f, Pulse()), TextAnchor.MiddleCenter, FontStyle.Bold));
        }

        void DrawWon()
        {
            Panel(new Rect(0, 0, 1920, 1080), new Color(0.03f, 0.03f, 0.09f, 0.88f), 0f);
            Panel(new Rect(460, 220, 1000, 620), C_Panel, 24f);
            Panel(new Rect(460, 220, 1000, 6f), C_Gold, 0f);
            Lbl(new Rect(480, 258, 960, 80), "远 征 完 成", Mk(56, C_Gold, TextAnchor.MiddleCenter, FontStyle.Bold));
            Lbl(new Rect(480, 348, 960, 44), "五关全部通过", Mk(26, C_Ink, TextAnchor.MiddleCenter));
            Lbl(new Rect(480, 424, 960, 64), $"总得分  {director.TotalScore}", Mk(42, C_Ink, TextAnchor.MiddleCenter, FontStyle.Bold));
            Lbl(new Rect(480, 500, 960, 40), $"历史最高  {director.BestScore}", Mk(24, C_Dim, TextAnchor.MiddleCenter));
            Lbl(new Rect(460, 700, 1000, 52), "按【发射键】回到标题重新开始", Mk(28, new Color(1f, 0.95f, 0.6f, Pulse()), TextAnchor.MiddleCenter, FontStyle.Bold));
        }
    }
}
