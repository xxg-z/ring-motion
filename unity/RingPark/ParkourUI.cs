using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RingPark
{
    /// <summary>全部界面：标题、每关初始界面、倒计时、游戏 HUD、失败、过关、通关结算。</summary>
    public class ParkourUI : MonoBehaviour
    {
        public ParkourGame game;
        public ParkourInput input;
        public RingGame.RingLink link;

        // 配色
        static readonly Color C_Panel = new Color(0.043f, 0.129f, 0.137f, 0.93f);
        static readonly Color C_PanelSoft = new Color(0.07f, 0.18f, 0.19f, 0.86f);
        static readonly Color C_Mint = new Color(0.49f, 0.92f, 0.76f);
        static readonly Color C_Gold = new Color(1f, 0.85f, 0.47f);
        static readonly Color C_Ink = new Color(0.93f, 0.97f, 0.96f);
        static readonly Color C_Dim = new Color(0.66f, 0.78f, 0.77f);
        static readonly Color C_Rose = new Color(1f, 0.44f, 0.46f);
        static readonly Color C_Blue = new Color(0.55f, 0.85f, 1f);

        Canvas canvas;
        GameObject hudRoot, titleRoot, introRoot, countRoot, failRoot, clearRoot, winRoot;
        CanvasGroup titleCg, introCg, countCg, failCg, clearCg, winCg, hudCg;

        Text hudScore, hudLevelName, hudTimer, hudSpeed, hudGoal1Text, hudGoal2Text, hudHint, hudRingState;
        RectTransform hudGoal1Bar, hudGoal2Bar, hudProgress, hudRage;
        Image[] hearts = new Image[3];
        GameObject goal1Root, goal2Root;
        Text countText;
        Text titlePrompt, titleStatus, titleBest;
        Text introBadge, introName, introSub, introGoals, introTip, introPrompt, introInfo, introStars;
        Text failReason, failInfo, failPrompt;
        Text clearTitle, clearStats, clearPrompt;
        Text winInfo, winPrompt;
        Image hitFlash;
        float flash, pulseT;

        void Awake()
        {
            BuildCanvas();
            BuildHud();
            BuildTitle();
            BuildIntro();
            BuildCountdown();
            BuildFail();
            BuildClear();
            BuildWin();
            HideAll();
        }

        // ------------------------------------------------------------ 基础
        void BuildCanvas()
        {
            var go = new GameObject("RingParkCanvas");
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
        }

        RectTransform FullScreen(string name, out CanvasGroup cg)
        {
            var rt = UiKit.Node(canvas.transform, name);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            cg = rt.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 1f;
            cg.blocksRaycasts = false;
            cg.interactable = false;
            return rt;
        }

        Image Dim(RectTransform parent, Color c)
        {
            var img = UiKit.Panel(parent, "Dim", c, 2);
            UiKit.Place(img.rectTransform, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            img.rectTransform.anchorMin = Vector2.zero;
            img.rectTransform.anchorMax = Vector2.one;
            img.rectTransform.offsetMin = Vector2.zero;
            img.rectTransform.offsetMax = Vector2.zero;
            return img;
        }

        RectTransform CenterCard(RectTransform parent, string name, float w, float h, Color color, int radius = 26)
        {
            var panel = UiKit.Panel(parent, name, color, radius);
            UiKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
            return panel.rectTransform;
        }

        void HideAll()
        {
            titleRoot.SetActive(false);
            introRoot.SetActive(false);
            countRoot.SetActive(false);
            failRoot.SetActive(false);
            clearRoot.SetActive(false);
            winRoot.SetActive(false);
            hudRoot.SetActive(false);
        }

        // ------------------------------------------------------------ HUD
        void BuildHud()
        {
            hudRoot = FullScreen("HUD", out hudCg).gameObject;

            // 顶部细进度条
            var topBack = UiKit.Bar(canvas.transform, "TopProgress", new Color(1f, 1f, 1f, 0.10f), C_Mint, out hudProgress, 0f);
            UiKit.Place(topBack, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(1920f, 8f));
            UiKit.SetBar(hudProgress, 0f);

            // 左上：生命 + 分数
            var left = UiKit.Panel(hudRoot.transform, "LeftCard", C_Panel, 20);
            UiKit.Place(left.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -30f), new Vector2(452f, 186f));

            for (int i = 0; i < 3; i++)
            {
                var h = UiKit.Icon(left.transform, "Heart" + i, UiKit.Heart(), C_Rose);
                UiKit.Place(h.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f + i * 46f, -22f), new Vector2(38f, 38f));
                hearts[i] = h;
            }

            hudScore = UiKit.Label(left.transform, "Score", "00000", 34, C_Gold, TextAnchor.MiddleRight, true);
            UiKit.Place(hudScore.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -18f), new Vector2(240f, 44f));

            // 目标行 1（水晶）
            goal1Root = UiKit.Node(left.transform, "Goal1").gameObject;
            var g1icon = UiKit.Icon(goal1Root.transform, "Ico", UiKit.Diamond(), C_Blue);
            UiKit.Place(g1icon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -74f), new Vector2(26f, 26f));
            hudGoal1Text = UiKit.Label(goal1Root.transform, "Txt", "水晶 0/0", 24, C_Ink, TextAnchor.MiddleLeft, true);
            UiKit.Place(hudGoal1Text.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(58f, -68f), new Vector2(250f, 34f));
            var g1back = UiKit.Bar(goal1Root.transform, "Bar", new Color(1f, 1f, 1f, 0.12f), C_Blue, out hudGoal1Bar, 0f);
            UiKit.Place(g1back, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(268f, -78f), new Vector2(160f, 10f));

            // 目标行 2（石障）
            goal2Root = UiKit.Node(left.transform, "Goal2").gameObject;
            var g2icon = UiKit.Icon(goal2Root.transform, "Ico", UiKit.Round(4), C_Gold);
            UiKit.Place(g2icon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -116f), new Vector2(26f, 26f));
            hudGoal2Text = UiKit.Label(goal2Root.transform, "Txt", "石障 0/0", 24, C_Ink, TextAnchor.MiddleLeft, true);
            UiKit.Place(hudGoal2Text.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(58f, -110f), new Vector2(250f, 34f));
            var g2back = UiKit.Bar(goal2Root.transform, "Bar", new Color(1f, 1f, 1f, 0.12f), C_Gold, out hudGoal2Bar, 0f);
            UiKit.Place(g2back, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(268f, -120f), new Vector2(160f, 10f));

            // 顶部中间：关卡名
            var midCard = UiKit.Panel(hudRoot.transform, "MidCard", C_PanelSoft, 18);
            UiKit.Place(midCard.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(560f, 78f));
            hudLevelName = UiKit.Label(midCard.transform, "Name", "第 1 关 · 晨光林地", 30, C_Ink, TextAnchor.MiddleCenter, true);
            UiKit.Place(hudLevelName.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 40f));

            // 右上：计时
            var rightCard = UiKit.Panel(hudRoot.transform, "RightCard", C_Panel, 20);
            UiKit.Place(rightCard.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -30f), new Vector2(300f, 108f));
            hudTimer = UiKit.Label(rightCard.transform, "Timer", "00:00", 46, C_Ink, TextAnchor.MiddleCenter, true);
            UiKit.Place(hudTimer.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(280f, 56f));
            hudSpeed = UiKit.Label(rightCard.transform, "Speed", "0.0 m/s", 22, C_Dim, TextAnchor.MiddleCenter);
            UiKit.Place(hudSpeed.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(280f, 28f));

            // 左下：超驱 + 环状态
            var rageCard = UiKit.Panel(hudRoot.transform, "RageCard", C_Panel, 18);
            UiKit.Place(rageCard.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 30f), new Vector2(430f, 108f));
            var rageLabel = UiKit.Label(rageCard.transform, "Lbl", "超驱能量", 20, C_Gold, TextAnchor.MiddleLeft, true);
            UiKit.Place(rageLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -14f), new Vector2(180f, 28f));
            var rageBack = UiKit.Bar(rageCard.transform, "Rage", new Color(1f, 1f, 1f, 0.12f), C_Gold, out hudRage, 0f);
            UiKit.Place(rageBack, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -46f), new Vector2(384f, 14f));
            hudRingState = UiKit.Label(rageCard.transform, "Ring", "健身环未连接", 19, C_Dim, TextAnchor.MiddleLeft);
            UiKit.Place(hudRingState.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(22f, 12f), new Vector2(390f, 26f));

            // 底部提示
            hudHint = UiKit.Label(hudRoot.transform, "Hint", "上抬＝跳　下压＝冲刺　挤压＝发射·砸墙　倾斜＝变道", 22,
                                  new Color(0.88f, 0.96f, 0.94f, 0.72f));
            UiKit.Place(hudHint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(1100f, 30f));

            // 受伤红闪
            hitFlash = Dim(UiKit.Node(canvas.transform, "Flash") as RectTransform, new Color(0.9f, 0.15f, 0.2f, 0f));
            UiKit.Place(hitFlash.rectTransform, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            hitFlash.rectTransform.anchorMin = Vector2.zero;
            hitFlash.rectTransform.anchorMax = Vector2.one;
            hitFlash.rectTransform.offsetMin = Vector2.zero;
            hitFlash.rectTransform.offsetMax = Vector2.zero;
        }

        // ------------------------------------------------------------ 标题
        void BuildTitle()
        {
            var root = FullScreen("Title", out titleCg);
            titleRoot = root.gameObject;
            Dim(root, new Color(0.02f, 0.10f, 0.11f, 0.72f));

            var t = UiKit.Label(root, "Big", "环跃之旅", 104, C_Gold, TextAnchor.MiddleCenter, true);
            UiKit.Place(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 268f), new Vector2(1100f, 130f));

            var en = UiKit.Label(root, "En", "R I N G   L E A P   ·   3D 跑 酷", 28, C_Mint, TextAnchor.MiddleCenter, true);
            UiKit.Place(en.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 186f), new Vector2(1100f, 40f));

            var sub = UiKit.Label(root, "Sub", "用健身环，跑完十段古道 —— 上抬跳、下压冲刺、挤压砸墙", 26, C_Dim);
            UiKit.Place(sub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 136f), new Vector2(1200f, 36f));

            // 控制说明
            var keys = UiKit.Panel(root, "Keys", C_Panel, 22);
            UiKit.Place(keys.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(1240f, 168f));

            string[,] rows =
            {
                { "上抬健身环", "跳跃 · 跨过缺口" },
                { "向下压环", "蹬地冲刺" },
                { "左右倾斜", "横向变道" },
                { "挤压健身环", "发射 / 撞碎石障" },
            };
            for (int i = 0; i < 4; i++)
            {
                float x = -450f + i * 300f;
                var cap = UiKit.Panel(keys.transform, "Cap" + i, new Color(1f, 0.85f, 0.47f, 0.16f), 12);
                UiKit.Place(cap.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 34f), new Vector2(250f, 48f));
                var ct = UiKit.Label(cap.transform, "T", rows[i, 0], 24, C_Gold, TextAnchor.MiddleCenter, true);
                UiKit.Place(ct.rectTransform, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(240f, 40f));
                ct.rectTransform.anchorMin = Vector2.zero; ct.rectTransform.anchorMax = Vector2.one;
                ct.rectTransform.offsetMin = Vector2.zero; ct.rectTransform.offsetMax = Vector2.zero;

                var ct2 = UiKit.Label(keys.transform, "S" + i, rows[i, 1], 21, C_Dim);
                UiKit.Place(ct2.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, -28f), new Vector2(280f, 30f));
            }

            titleStatus = UiKit.Label(root, "Status", "", 24, C_Dim);
            UiKit.Place(titleStatus.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -136f), new Vector2(1200f, 34f));

            titleBest = UiKit.Label(root, "Best", "", 26, C_Mint, TextAnchor.MiddleCenter, true);
            UiKit.Place(titleBest.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -180f), new Vector2(1200f, 34f));

            titlePrompt = UiKit.Label(root, "Prompt", "按【发射键】开始旅程", 40, C_Gold, TextAnchor.MiddleCenter, true);
            UiKit.Place(titlePrompt.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -270f), new Vector2(1200f, 58f));

            var kb = UiKit.Label(root, "KB", "键盘：A / D 变道　空格 跳　S 冲刺　Enter 发射　R 重标定", 20, new Color(0.7f, 0.8f, 0.79f, 0.85f));
            UiKit.Place(kb.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(1400f, 28f));
        }

        // ------------------------------------------------------------ 关卡初始界面
        void BuildIntro()
        {
            var root = FullScreen("Intro", out introCg);
            introRoot = root.gameObject;
            Dim(root, new Color(0.02f, 0.09f, 0.10f, 0.62f));

            var card = CenterCard(root, "Card", 1160f, 800f, C_Panel);
            var accent = UiKit.Panel(card, "Accent", C_Mint, 22);
            UiKit.Place(accent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(1120f, 6f));

            var badge = UiKit.Panel(card, "Badge", new Color(0.49f, 0.92f, 0.76f, 0.16f), 14);
            UiKit.Place(badge.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(56f, -56f), new Vector2(190f, 46f));
            introBadge = UiKit.Label(badge.transform, "T", "第 1 关", 26, C_Mint, TextAnchor.MiddleCenter, true);
            UiKit.Place(introBadge.rectTransform, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            introBadge.rectTransform.anchorMin = Vector2.zero; introBadge.rectTransform.anchorMax = Vector2.one;
            introBadge.rectTransform.offsetMin = Vector2.zero; introBadge.rectTransform.offsetMax = Vector2.zero;

            introStars = UiKit.Label(card, "Stars", "", 26, C_Gold, TextAnchor.MiddleRight, true);
            UiKit.Place(introStars.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-56f, -56f), new Vector2(420f, 46f));

            introName = UiKit.Label(card, "Name", "晨光林地", 66, C_Ink, TextAnchor.MiddleLeft, true);
            UiKit.Place(introName.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(56f, -120f), new Vector2(1000f, 80f));

            introSub = UiKit.Label(card, "Sub", "", 26, C_Dim, TextAnchor.MiddleLeft);
            UiKit.Place(introSub.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(58f, -202f), new Vector2(1040f, 34f));

            var line = UiKit.Panel(card, "Line", new Color(1f, 1f, 1f, 0.10f), 2);
            UiKit.Place(line.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -252f), new Vector2(1048f, 2f));

            var goalHead = UiKit.Label(card, "GoalHead", "本关目标", 24, C_Mint, TextAnchor.MiddleLeft, true);
            UiKit.Place(goalHead.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(58f, -276f), new Vector2(300f, 32f));

            introGoals = UiKit.Label(card, "Goals", "", 30, C_Ink, TextAnchor.UpperLeft);
            UiKit.Place(introGoals.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(58f, -318f), new Vector2(1040f, 170f));

            var tipHead = UiKit.Label(card, "TipHead", "操作要点", 24, C_Gold, TextAnchor.MiddleLeft, true);
            UiKit.Place(tipHead.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(58f, -496f), new Vector2(300f, 32f));

            introTip = UiKit.Label(card, "Tip", "", 26, C_Dim, TextAnchor.UpperLeft);
            UiKit.Place(introTip.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(58f, -534f), new Vector2(1040f, 74f));

            introInfo = UiKit.Label(card, "Info", "", 24, C_Dim, TextAnchor.MiddleLeft);
            UiKit.Place(introInfo.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(58f, 132f), new Vector2(1040f, 32f));

            introPrompt = UiKit.Label(card, "Prompt", "按【发射键】进入第 1 关", 38, C_Gold, TextAnchor.MiddleCenter, true);
            UiKit.Place(introPrompt.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 56f), new Vector2(1000f, 54f));
        }

        // ------------------------------------------------------------ 倒计时
        void BuildCountdown()
        {
            var root = FullScreen("Countdown", out countCg);
            countRoot = root.gameObject;
            countText = UiKit.Label(root, "Num", "3", 190, C_Gold, TextAnchor.MiddleCenter, true);
            UiKit.Place(countText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(600f, 240f));
        }

        // ------------------------------------------------------------ 失败
        void BuildFail()
        {
            var root = FullScreen("Fail", out failCg);
            failRoot = root.gameObject;
            Dim(root, new Color(0.16f, 0.02f, 0.04f, 0.66f));

            var card = CenterCard(root, "Card", 980f, 560f, new Color(0.13f, 0.045f, 0.06f, 0.95f));
            var head = UiKit.Label(card, "Head", "本关失败", 72, C_Rose, TextAnchor.MiddleCenter, true);
            UiKit.Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(900f, 90f));

            failReason = UiKit.Label(card, "Reason", "", 30, C_Ink, TextAnchor.MiddleCenter);
            UiKit.Place(failReason.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -186f), new Vector2(880f, 80f));

            failInfo = UiKit.Label(card, "Info", "", 24, C_Dim, TextAnchor.MiddleCenter);
            UiKit.Place(failInfo.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -276f), new Vector2(880f, 40f));

            var line = UiKit.Panel(card, "Line", new Color(1f, 1f, 1f, 0.10f), 2);
            UiKit.Place(line.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -330f), new Vector2(860f, 2f));

            failPrompt = UiKit.Label(card, "Prompt", "按【发射键】重新挑战本关", 38, C_Gold, TextAnchor.MiddleCenter, true);
            UiKit.Place(failPrompt.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 66f), new Vector2(900f, 54f));
        }

        // ------------------------------------------------------------ 过关
        void BuildClear()
        {
            var root = FullScreen("Clear", out clearCg);
            clearRoot = root.gameObject;
            Dim(root, new Color(0.01f, 0.12f, 0.10f, 0.60f));

            var card = CenterCard(root, "Card", 1000f, 660f, C_Panel);
            var head = UiKit.Label(card, "Head", "过关！", 74, C_Mint, TextAnchor.MiddleCenter, true);
            UiKit.Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -66f), new Vector2(900f, 92f));

            clearTitle = UiKit.Label(card, "Name", "", 30, C_Ink, TextAnchor.MiddleCenter, true);
            UiKit.Place(clearTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -168f), new Vector2(900f, 40f));

            clearStats = UiKit.Label(card, "Stats", "", 28, C_Dim, TextAnchor.UpperCenter);
            UiKit.Place(clearStats.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -226f), new Vector2(880f, 250f));

            clearPrompt = UiKit.Label(card, "Prompt", "", 38, C_Gold, TextAnchor.MiddleCenter, true);
            UiKit.Place(clearPrompt.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(940f, 54f));
        }

        // ------------------------------------------------------------ 通关
        void BuildWin()
        {
            var root = FullScreen("Win", out winCg);
            winRoot = root.gameObject;
            Dim(root, new Color(0.10f, 0.08f, 0.01f, 0.70f));

            var card = CenterCard(root, "Card", 1100f, 640f, C_Panel);
            var head = UiKit.Label(card, "Head", "全部通关！", 88, C_Gold, TextAnchor.MiddleCenter, true);
            UiKit.Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(1000f, 110f));

            var sub = UiKit.Label(card, "Sub", "十段古道，你从晨光一直跑到了终焉花园", 30, C_Ink, TextAnchor.MiddleCenter);
            UiKit.Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -206f), new Vector2(1000f, 44f));

            winInfo = UiKit.Label(card, "Info", "", 34, C_Mint, TextAnchor.MiddleCenter, true);
            UiKit.Place(winInfo.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -290f), new Vector2(1000f, 150f));

            winPrompt = UiKit.Label(card, "Prompt", "按【发射键】再来一轮", 40, C_Gold, TextAnchor.MiddleCenter, true);
            UiKit.Place(winPrompt.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 66f), new Vector2(900f, 56f));
        }

        // ------------------------------------------------------------ 对外方法
        public void ShowTitle(int best, int bestLevel, int levelCount)
        {
            HideAll();
            titleRoot.SetActive(true);
            titleStatus.text = link != null && link.Connected
                ? "健身环已连接（" + link.Source + "）　传感器就绪"
                : "等待健身环连接… 也可以先用键盘试玩";
            titleBest.text = best > 0
                ? "最高分 " + best + "　·　最远 " + Mathf.Clamp(bestLevel, 1, levelCount) + " / " + levelCount + " 关"
                : "共 " + levelCount + " 关，难度逐级递增";
        }

        public void ShowIntro(LevelDef lv, int score, int best)
        {
            HideAll();
            introRoot.SetActive(true);
            introBadge.text = "第 " + lv.index + " 关";
            introName.text = lv.name;
            introSub.text = lv.subtitle;
            introStars.text = new string('★', Mathf.Clamp(lv.Stars, 1, 5)) + new string('☆', Mathf.Max(0, 5 - Mathf.Clamp(lv.Stars, 1, 5))) +
                              "　难度";
            introGoals.text = FormatGoals(lv);
            introTip.text = lv.tip;
            introInfo.text = "速度 " + lv.baseSpeed.ToString("0.0") + " m/s　·　跑道 " + Mathf.RoundToInt(lv.length) + " 米" +
                             (lv.timeLimit > 0f ? "　·　限时 " + Mathf.RoundToInt(lv.timeLimit) + " 秒" : "　·　不限时") +
                             "　·　当前总分 " + score + "（最高 " + best + "）";
            introPrompt.text = "按【发射键】进入第 " + lv.index + " 关";
        }

        public void ShowCountdown()
        {
            HideAll();
            countRoot.SetActive(true);
            hudRoot.SetActive(true);
            countText.text = "3";
        }

        public void HideCards()
        {
            titleRoot.SetActive(false);
            introRoot.SetActive(false);
            countRoot.SetActive(false);
            failRoot.SetActive(false);
            clearRoot.SetActive(false);
            winRoot.SetActive(false);
            hudRoot.SetActive(true);
        }

        public void ShowFail(string reason, int level, int levelCount, int score)
        {
            titleRoot.SetActive(false); introRoot.SetActive(false); countRoot.SetActive(false);
            clearRoot.SetActive(false); winRoot.SetActive(false);
            failRoot.SetActive(true);
            hudRoot.SetActive(true);

            failReason.text = reason;
            failInfo.text = "第 " + level + " / " + levelCount + " 关　·　本轮得分 " + score + "　·　生命值已耗尽或目标未达成";
            failPrompt.text = "按【发射键】重新挑战第 " + level + " 关";
        }

        public void ShowClear(LevelDef lv, float time, int crystals, int breaks, bool hasNext,
                              int level, int levelCount, int bonus, int heartBonus, int timeBonus, int total)
        {
            titleRoot.SetActive(false); introRoot.SetActive(false); countRoot.SetActive(false);
            failRoot.SetActive(false); winRoot.SetActive(false);
            clearRoot.SetActive(true);
            hudRoot.SetActive(false);

            clearTitle.text = "第 " + level + " 关 · " + lv.name;
            clearStats.text =
                "用时 " + time.ToString("0.0") + " 秒　　水晶 " + crystals + " 个　　石障 " + breaks + " 面\n" +
                "关卡奖励 +" + bonus + "　　生命奖励 +" + heartBonus + (timeBonus > 0 ? "　　时间奖励 +" + timeBonus : "") + "\n" +
                "<size=44><color=#FFD978>本轮总分 " + total + "</color></size>";
            clearPrompt.text = hasNext
                ? "按【发射键】进入第 " + (level + 1) + " 关"
                : "按【发射键】见证最终结算";
        }

        public void ShowWin(int total, int best)
        {
            HideAll();
            winRoot.SetActive(true);
            winInfo.text = "<size=52><color=#FFD978>总分 " + total + "</color></size>\n<size=26>历史最高 " + best + "</size>";
        }

        public void FlashHit() { flash = 1f; }

        string FormatGoals(LevelDef lv)
        {
            var g = lv.GoalTexts();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < g.Count; i++)
                sb.Append("<color=#7BEBC4>◆</color>  ").Append(g[i]).Append(i < g.Count - 1 ? "\n" : "");
            return sb.ToString();
        }

        // ------------------------------------------------------------ 每帧刷新
        void Update()
        {
            pulseT += Time.unscaledDeltaTime;
            float pulse = 0.65f + 0.35f * Mathf.Sin(pulseT * 4.2f);

            if (titleRoot.activeSelf && titlePrompt != null) titlePrompt.color = new Color(C_Gold.r, C_Gold.g, C_Gold.b, pulse);
            if (introRoot.activeSelf && introPrompt != null) introPrompt.color = new Color(C_Gold.r, C_Gold.g, C_Gold.b, pulse);
            if (failRoot.activeSelf && failPrompt != null) failPrompt.color = new Color(C_Gold.r, C_Gold.g, C_Gold.b, pulse);
            if (clearRoot.activeSelf && clearPrompt != null) clearPrompt.color = new Color(C_Gold.r, C_Gold.g, C_Gold.b, pulse);
            if (winRoot.activeSelf && winPrompt != null) winPrompt.color = new Color(C_Gold.r, C_Gold.g, C_Gold.b, pulse);

            if (titleRoot.activeSelf && link != null && titleStatus != null && Time.frameCount % 20 == 0)
            {
                bool conn = link.Connected;
                titleStatus.text = conn ? "健身环已连接（" + link.Source + "）　传感器就绪"
                                        : "等待健身环连接… 也可以先用键盘试玩";
                titleStatus.color = conn ? C_Mint : C_Dim;
            }

            if (flash > 0f)
            {
                flash = Mathf.Max(0f, flash - Time.unscaledDeltaTime * 2.2f);
                if (hitFlash != null) hitFlash.color = new Color(0.9f, 0.15f, 0.2f, flash * 0.34f);
            }

            if (game == null) return;

            if (game.state == ParkourGame.State.Countdown && countRoot.activeSelf && countText != null)
            {
                float t = game.StateTimer;
                string s = t < 0.7f ? "3" : t < 1.3f ? "2" : "1";
                countText.text = s;
                float k = 1f + 0.18f * Mathf.Max(0f, (0.7f - (t % 0.65f)) / 0.7f);
                countText.rectTransform.localScale = new Vector3(k, k, 1f);
            }

            if (hudRoot.activeSelf && (game.state == ParkourGame.State.Playing || game.state == ParkourGame.State.Countdown))
                RefreshHud();
        }

        void RefreshHud()
        {
            var lv = game.Level;
            if (lv == null) return;

            for (int i = 0; i < hearts.Length; i++)
            {
                if (hearts[i] == null) continue;
                bool on = i < game.Hearts;
                hearts[i].color = on ? C_Rose : new Color(1f, 1f, 1f, 0.16f);
            }

            hudScore.text = game.RunScore.ToString("00000");
            hudLevelName.text = "第 " + lv.index + " 关 · " + lv.name;

            if (lv.timeLimit > 0f)
            {
                float tl = Mathf.Max(0f, game.TimeLeft);
                hudTimer.text = tl.ToString("0.0") + " s";
                hudTimer.color = tl < 10f ? C_Rose : C_Ink;
            }
            else
            {
                hudTimer.text = game.Elapsed.ToString("0.0") + " s";
                hudTimer.color = C_Ink;
            }

            hudSpeed.text = (game.PlayerSpeed).ToString("0.0") + " m/s";

            bool showC = lv.needCrystals > 0;
            goal1Root.SetActive(showC);
            if (showC)
            {
                hudGoal1Text.text = "水晶 " + game.Crystals + " / " + lv.needCrystals;
                UiKit.SetBar(hudGoal1Bar, lv.needCrystals <= 0 ? 1f : (float)game.Crystals / lv.needCrystals);
            }
            bool showB = lv.needBreaks > 0;
            goal2Root.SetActive(showB);
            if (showB)
            {
                hudGoal2Text.text = "石障 " + game.Breaks + " / " + lv.needBreaks;
                UiKit.SetBar(hudGoal2Bar, lv.needBreaks <= 0 ? 1f : (float)game.Breaks / lv.needBreaks);
            }

            UiKit.SetBar(hudProgress, game.LevelProgress);
            float rage = input != null ? input.RageEnergy : 0f;
            UiKit.SetBar(hudRage, rage);

            if (hudRingState != null)
            {
                bool conn = link != null && link.Connected;
                bool raging = input != null && input.RageActive;
                hudRingState.text = raging ? "★ 超驱中：无敌＋高速，撞碎石障！"
                                  : conn ? "健身环已连接　·　使劲晃环可以充能超驱"
                                         : "健身环未连接（键盘：A/D 变道，空格跳，S 冲刺）";
                hudRingState.color = raging ? C_Gold : conn ? C_Dim : new Color(1f, 0.6f, 0.55f);
            }
        }
    }
}
