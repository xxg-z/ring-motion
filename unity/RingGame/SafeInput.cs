using UnityEngine;

namespace RingGame
{
    /// <summary>统一封住新旧输入 API，避免 Edit > Project Settings > Player 的输入设置不同导致抛异常。</summary>
    public static class SafeInput
    {
        public static bool Key(KeyCode k)
        {
            try { return Input.GetKey(k); } catch { return false; }
        }

        public static bool KeyDown(KeyCode k)
        {
            try { return Input.GetKeyDown(k); } catch { return false; }
        }

        public static bool Mouse(int button)
        {
            try { return Input.GetMouseButton(button); } catch { return false; }
        }

        public static bool MouseDown(int button)
        {
            try { return Input.GetMouseButtonDown(button); } catch { return false; }
        }
    }
}
