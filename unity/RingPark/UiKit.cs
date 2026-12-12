using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RingPark
{
    /// <summary>代码搭 UGUI 的小工具：程序化圆角贴图、心形、菱形、面板与文字。</summary>
    public static class UiKit
    {
        static Font font;
        static readonly Dictionary<int, Sprite> roundCache = new Dictionary<int, Sprite>();
        static Sprite heart, diamond, circle, star;

        public static Font Font
        {
            get
            {
                if (font == null)
                {
                    try
                    {
                        font = UnityEngine.Font.CreateDynamicFontFromOSFont(
                            new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Arial" }, 28);
                    }
                    catch { }
                    if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                }
                return font;
            }
        }

        // ---------------------------------------------------------------- 贴图
        static Sprite Build(int size, System.Func<float, float, float> alpha, Vector4 border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float v = (y + 0.5f) / size;
                    float a = Mathf.Clamp01(alpha(u, v));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                 SpriteMeshType.FullRect, border);
        }

        public static Sprite Round(int radius)
        {
            int r = Mathf.Clamp(radius, 1, 30);
            Sprite s;
            if (roundCache.TryGetValue(r, out s) && s != null) return s;
            int size = 64;
            float rr = r / (float)size;
            var b = new Vector4(r, r, r, r);
            s = Build(size, (u, v) =>
            {
                // 圆角矩形：到内缩矩形边界的有向距离
                float dx = Mathf.Max(Mathf.Abs(u - 0.5f) - (0.5f - rr), 0f);
                float dy = Mathf.Max(Mathf.Abs(v - 0.5f) - (0.5f - rr), 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                return Mathf.Clamp01((rr - d) / (1f / size) * 1.2f + 0.5f);
            }, b);
            roundCache[r] = s;
            return s;
        }

        public static Sprite Heart()
        {
            if (heart != null) return heart;
            heart = Build(64, (u, v) =>
            {
                float x = (u - 0.5f) * 2.35f;
                float y = (v - 0.47f) * 2.35f;
                float t = x * x + y * y - 0.62f;
                float f = t * t * t - x * x * y * y * y * 1.4f;
                return f <= 0f ? 1f : 0f;
            }, Vector4.zero);
            return heart;
        }

        public static Sprite Diamond()
        {
            if (diamond != null) return diamond;
            diamond = Build(64, (u, v) =>
            {
                float x = Mathf.Abs(u - 0.5f) * 2f;
                float y = Mathf.Abs(v - 0.5f) * 2.4f;
                return (x + y) <= 1f ? 1f : 0f;
            }, Vector4.zero);
            return diamond;
        }

        public static Sprite Circle()
        {
            if (circle != null) return circle;
            circle = Build(64, (u, v) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                return Mathf.Clamp01((0.48f - d) * 64f);
            }, Vector4.zero);
            return circle;
        }

        public static Sprite Star()
        {
            if (star != null) return star;
            var pts = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float ang = Mathf.PI / 2f + i * Mathf.PI / 5f;
                float rad = (i % 2 == 0) ? 0.48f : 0.20f;
                pts[i] = new Vector2(0.5f + Mathf.Cos(ang) * rad, 0.5f + Mathf.Sin(ang) * rad);
            }
            star = Build(64, (u, v) =>
            {
                bool inside = false;
                for (int i = 0, j = 9; i < 10; j = i++)
                {
                    if (((pts[i].y > v) != (pts[j].y > v)) &&
                        (u < (pts[j].x - pts[i].x) * (v - pts[i].y) / (pts[j].y - pts[i].y) + pts[i].x))
                        inside = !inside;
                }
                return inside ? 1f : 0f;
            }, Vector4.zero);
            return star;
        }

        // ---------------------------------------------------------------- 节点
        public static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(200f, 100f);
            return rt;
        }

        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static Image Panel(Transform parent, string name, Color color, int radius = 18)
        {
            var rt = Node(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Round(radius);
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Image Icon(Transform parent, string name, Sprite sprite, Color color)
        {
            var rt = Node(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            img.preserveAspect = true;
            return img;
        }

        public static Text Label(Transform parent, string name, string content, int size, Color color,
                                 TextAnchor anchor = TextAnchor.MiddleCenter, bool bold = false, bool shadow = true)
        {
            var rt = Node(parent, name);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.fontSize = size;
            t.text = content;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            if (shadow)
            {
                var sh = rt.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.55f);
                sh.effectDistance = new Vector2(1.5f, -2f);
            }
            return t;
        }

        /// <summary>生成一个进度条：返回外框（自己用 Place 定位），填充条通过 out 拿到（用 anchorMax.x 表示进度）。</summary>
        public static RectTransform Bar(Transform parent, string name, Color bg, Color fill, out RectTransform fillRt, float value = 1f)
        {
            var back = Panel(parent, name, bg, 6);
            var fillImg = Panel(back.transform, "Fill", fill, 6);
            fillRt = fillImg.rectTransform;
            var frt = fillImg.rectTransform;
            frt.anchorMin = new Vector2(0f, 0f);
            frt.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
            frt.pivot = new Vector2(0f, 0.5f);
            frt.offsetMin = new Vector2(2f, 2f);
            frt.offsetMax = new Vector2(-2f, -2f);
            return back.rectTransform;
        }

        public static void SetBar(RectTransform fill, float v)
        {
            if (fill == null) return;
            fill.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
            fill.offsetMax = new Vector2(-2f, -2f);
        }
    }
}
