using UnityEngine;

namespace RingGame
{
    public static class RingKitBridge
    {
        public static bool Active;
        public static Vector2 Move;
        public static bool Jump;
        public static bool AttackPulse;

        public static void Clear()
        {
            Active = false;
            Move = Vector2.zero;
            Jump = false;
            AttackPulse = false;
        }
    }

    /// <summary>
    /// Feeds Ellen's PlayerInput and rotates the character directly,
    /// so the camera can stay rigidly behind her (straight-ahead view).
    /// </summary>
    [DefaultExecutionOrder(-180)]
    public class RingPlayerBridge : MonoBehaviour
    {
        public RingGestures gestures;

        void Update()
        {
            var g = gestures;
            if (g == null) { RingKitBridge.Clear(); return; }

            var director = RingGameDirector.I;
            bool playing = director != null && director.IsPlaying;
            RingKitBridge.Active = playing;
            if (!playing)
            {
                RingKitBridge.Move = Vector2.zero;
                RingKitBridge.Jump = false;
                RingKitBridge.AttackPulse = false;
                return;
            }

            // move forward only, always along the character's own facing
            RingKitBridge.Move = new Vector2(0f, g.Forward);
            RingKitBridge.Jump = g.JumpHeld;
            if (g.AttackPressed) RingKitBridge.AttackPulse = true;

            // yaw is driven only by RingCameraRig so the view never spins twice
        }
    }
}
