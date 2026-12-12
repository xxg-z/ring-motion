using UnityEngine;

namespace RingMotion
{
    /// <summary>
    /// 健身环 -> 游戏动作 的静态数据通道。
    /// PlayerInput（3DGameKit 的人物输入脚本）每帧从这里读取。
    ///   Move        : (0, forward)，forward 0~1，永远是「沿人物正向」
    ///                 —— v6 起 forward 由【腿上 MPU 的踏步步频】驱动，不踏步就不走
    ///   Jump        : 环上旋（pitch 高）且保持时为 true
    ///   Crouch      : 环下旋（pitch 低）且保持时为 true
    ///   AttackPulse : 挤应变片时置 true，被 PlayerInput 读掉后自动清零
    ///   InteractA/B : 两个 FSR 的按下脉冲，被 RingInteraction 读掉后自动清零
    ///   HeartRate   : 心率 bpm（HUD 显示 + 危险时游戏减速）
    /// </summary>
    public static class RingMotionInput
    {
        /// <summary>健身环是否已接管输入（没接管时游戏照旧用键盘鼠标）</summary>
        public static bool Active;

        public static Vector2 Move;
        public static bool Jump;
        public static bool Crouch;
        public static bool AttackPulse;

        /// <summary>FSR A 按下：交互/开（开开关、开门、按按钮）</summary>
        public static bool InteractA;
        /// <summary>FSR B 按下：取消/关（关门、复位开关）</summary>
        public static bool InteractB;

        /// <summary>步频（步/分），HUD 用</summary>
        public static int StepCadence;
        /// <summary>心率 bpm / 告警等级</summary>
        public static int HeartRate;
        public static bool HeartWarn;
        public static bool HeartDanger;

        public static void Clear()
        {
            Move = Vector2.zero;
            Jump = false;
            Crouch = false;
            AttackPulse = false;
            InteractA = false;
            InteractB = false;
            StepCadence = 0;
            HeartRate = 0;
            HeartWarn = false;
            HeartDanger = false;
        }
    }
}
