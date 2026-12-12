using System.Collections.Generic;
using UnityEngine;

namespace RingPark
{
    /// <summary>一关的全部参数与文案。目标可以是组合，UI 会逐条显示并跟踪进度。</summary>
    public class LevelDef
    {
        public int index;             // 1 起
        public string name;           // 关卡名
        public string subtitle;       // 一句副标题
        public string tip;            // 初始界面的操作提示

        public float baseSpeed = 9f;  // 基础前进速度 m/s
        public float length = 260f;   // 跑道总长
        public float timeLimit;       // 0 = 不限时

        public int needCrystals;      // 需要收集的水晶数
        public int needBreaks;        // 需要击破的石障数
        public bool noDamage;         // 本关不能受伤

        // 生成权重
        public float gapChance = 0.18f;
        public float hurdleChance = 0.24f;
        public float wallChance = 0.12f;
        public float moverChance = 0.06f;

        public Color fogColor = new Color(0.62f, 0.80f, 0.78f);
        public Color sunColor = new Color(1f, 0.96f, 0.86f);
        public float sunIntensity = 1.25f;
        public float fogDensity = 0.012f;

        public int Stars => Mathf.Clamp(index <= 3 ? index : 2 + index / 2, 1, 10);

        public static List<LevelDef> All()
        {
            var list = new List<LevelDef>();

            list.Add(new LevelDef
            {
                index = 1, name = "晨光林地", subtitle = "溪谷的清晨，风从花丛里穿过",
                tip = "上抬健身环跳过石头，左右倾斜变道",
                baseSpeed = 9f, length = 250f,
                needCrystals = 0, needBreaks = 0,
                gapChance = 0.10f, hurdleChance = 0.18f, wallChance = 0.0f, moverChance = 0f,
                fogColor = new Color(0.72f, 0.86f, 0.82f), sunColor = new Color(1f, 0.97f, 0.88f)
            });

            list.Add(new LevelDef
            {
                index = 2, name = "苔石小径", subtitle = "长满青苔的石阶，一直通向山谷深处",
                tip = "环下压可以冲刺一段距离，冲刺更快到达",
                baseSpeed = 10f, length = 290f,
                needCrystals = 8,
                gapChance = 0.14f, hurdleChance = 0.22f, wallChance = 0.04f, moverChance = 0f,
                fogColor = new Color(0.66f, 0.82f, 0.74f), sunColor = new Color(0.98f, 1f, 0.90f)
            });

            list.Add(new LevelDef
            {
                index = 3, name = "断桥峡道", subtitle = "吊桥已经断了，只能纵身跃过",
                tip = "缺口上方常有水晶，跳过去顺手收集",
                baseSpeed = 10.6f, length = 320f,
                needCrystals = 12,
                gapChance = 0.26f, hurdleChance = 0.20f, wallChance = 0.05f, moverChance = 0f,
                fogColor = new Color(0.58f, 0.76f, 0.80f), sunColor = new Color(1f, 0.96f, 0.90f)
            });

            list.Add(new LevelDef
            {
                index = 4, name = "迷雾古墙", subtitle = "雾里藏着废弃的石墙，别走神",
                tip = "限时关：中途别停，冲刺能省下不少时间",
                baseSpeed = 11.4f, length = 350f, timeLimit = 72f,
                needCrystals = 0,
                gapChance = 0.20f, hurdleChance = 0.24f, wallChance = 0.10f, moverChance = 0.05f,
                fogColor = new Color(0.62f, 0.70f, 0.72f), sunColor = new Color(0.95f, 0.95f, 1f), fogDensity = 0.02f
            });

            list.Add(new LevelDef
            {
                index = 5, name = "悬崖回廊", subtitle = "脚下就是深谷，一步都不能错",
                tip = "受伤关：本关不能掉血，看准再跳",
                baseSpeed = 12.2f, length = 380f, noDamage = true,
                needCrystals = 10,
                gapChance = 0.28f, hurdleChance = 0.26f, wallChance = 0.06f, moverChance = 0.05f,
                fogColor = new Color(0.70f, 0.80f, 0.78f), sunColor = new Color(1f, 0.92f, 0.82f)
            });

            list.Add(new LevelDef
            {
                index = 6, name = "熔火裂谷", subtitle = "岩缝里透出暖光，石障需要用环去砸",
                tip = "挤压健身环＝猛冲砸墙，能撞碎前方石障",
                baseSpeed = 13f, length = 400f,
                needBreaks = 6,
                gapChance = 0.20f, hurdleChance = 0.24f, wallChance = 0.24f, moverChance = 0.06f,
                fogColor = new Color(0.86f, 0.68f, 0.55f), sunColor = new Color(1f, 0.86f, 0.68f), fogDensity = 0.016f
            });

            list.Add(new LevelDef
            {
                index = 7, name = "星落高台", subtitle = "浮空的石台在云海里起伏",
                tip = "左右晃动健身环可以给自己充能，满格就是超驱",
                baseSpeed = 13.8f, length = 430f, timeLimit = 88f,
                needCrystals = 25,
                gapChance = 0.30f, hurdleChance = 0.22f, wallChance = 0.10f, moverChance = 0.10f,
                fogColor = new Color(0.55f, 0.62f, 0.86f), sunColor = new Color(0.90f, 0.94f, 1f), fogDensity = 0.014f
            });

            list.Add(new LevelDef
            {
                index = 8, name = "荒风长阶", subtitle = "风把石阶吹得发白，节奏越来越快",
                tip = "受伤＋限时：宁可慢半拍，也别撞上去",
                baseSpeed = 14.6f, length = 450f, timeLimit = 86f, noDamage = true,
                needCrystals = 0,
                gapChance = 0.26f, hurdleChance = 0.28f, wallChance = 0.12f, moverChance = 0.10f,
                fogColor = new Color(0.80f, 0.82f, 0.78f), sunColor = new Color(1f, 0.95f, 0.85f), fogDensity = 0.018f
            });

            list.Add(new LevelDef
            {
                index = 9, name = "深渊之门", subtitle = "门前最后一段路，全是陷阱",
                tip = "冲刺砸墙＋收集水晶，两样都要顾上",
                baseSpeed = 15.4f, length = 470f,
                needCrystals = 30, needBreaks = 8,
                gapChance = 0.28f, hurdleChance = 0.28f, wallChance = 0.22f, moverChance = 0.12f,
                fogColor = new Color(0.42f, 0.48f, 0.62f), sunColor = new Color(0.82f, 0.88f, 1f), fogDensity = 0.02f
            });

            list.Add(new LevelDef
            {
                index = 10, name = "环之终点", subtitle = "把所有练过的东西，一次用出来",
                tip = "最终关：不限时之外，全部目标都可能出现",
                baseSpeed = 16.2f, length = 500f, timeLimit = 130f, noDamage = true,
                needCrystals = 35, needBreaks = 6,
                gapChance = 0.30f, hurdleChance = 0.28f, wallChance = 0.18f, moverChance = 0.14f,
                fogColor = new Color(0.48f, 0.60f, 0.70f), sunColor = new Color(1f, 0.94f, 0.90f), fogDensity = 0.016f
            });

            return list;
        }

        /// <summary>返回本关目标列表（用于初始界面与 HUD）。</summary>
        public List<string> GoalTexts()
        {
            var g = new List<string>();
            if (needCrystals > 0) g.Add("收集水晶 " + needCrystals + " 个");
            if (needBreaks > 0) g.Add("挤压冲撞击破石障 " + needBreaks + " 面");
            if (noDamage) g.Add("全程不受伤（生命值不掉）");
            if (timeLimit > 0f) g.Add("在 " + Mathf.RoundToInt(timeLimit) + " 秒内抵达终点");
            if (g.Count == 0) g.Add("抵达终点即过关");
            else g.Add("抵达终点");
            return g;
        }
    }
}
