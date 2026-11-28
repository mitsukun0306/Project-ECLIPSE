using UnityEngine;

namespace Eclipse.Client
{
    /// <summary>
    /// IMGUI helpers for the prototype UI: one Japanese-capable font, resolution-independent
    /// sizing (S = pixels per design unit) and a small set of military-display styles.
    /// </summary>
    public static class Ui
    {
        public static float S { get; private set; } = 1f;
        public static Font Font { get; private set; }
        public static Font FontBold { get; private set; }
        private static Texture2D _white;
        private static GUIStyle _label, _button, _field, _box;
        private static int _styledFor = -1;

        public static readonly Color Ink = new Color(0.86f, 0.95f, 1f, 1f);
        public static readonly Color Dim = new Color(0.62f, 0.72f, 0.78f, 1f);
        public static readonly Color Panel = new Color(0.02f, 0.06f, 0.09f, 0.72f);
        public static readonly Color PanelLine = new Color(0.45f, 0.75f, 0.9f, 0.55f);
        public static readonly Color Good = new Color(0.45f, 1f, 0.6f, 1f);
        public static readonly Color Warn = new Color(1f, 0.78f, 0.25f, 1f);
        public static readonly Color Bad = new Color(1f, 0.32f, 0.25f, 1f);
        public static readonly Color Friendly = new Color(0.4f, 0.75f, 1f, 1f);
        public static readonly Color Hostile = new Color(1f, 0.38f, 0.3f, 1f);

        public static Texture2D White
        {
            get
            {
                if (_white != null) return _white;
                _white = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
                return _white;
            }
        }

        /// <summary>Call at the start of every OnGUI.</summary>
        public static void Begin()
        {
            float s = Mathf.Min(Screen.height / 900f, Screen.width / 1500f);
            if (Application.isMobilePlatform) s *= 1.3f;
            S = Mathf.Max(0.55f, s);
            if (Font == null)
            {
                Font = Resources.Load<Font>("Fonts/MPLUS1p-Regular");
                FontBold = Resources.Load<Font>("Fonts/MPLUS1p-Bold");
                if (FontBold == null) FontBold = Font;
            }
            int key = Mathf.RoundToInt(S * 100f);
            if (key == _styledFor && _label != null) return;
            _styledFor = key;
            _styles.Clear();

            _label = new GUIStyle(GUI.skin.label) { font = Font, fontSize = Px(16), wordWrap = false, richText = true, clipping = TextClipping.Overflow };
            _label.normal.textColor = Ink;
            _button = new GUIStyle(GUI.skin.button) { font = FontBold, fontSize = Px(18), alignment = TextAnchor.MiddleCenter, richText = true };
            var bg = MakeTex(new Color(0.06f, 0.16f, 0.22f, 0.92f));
            var bgHover = MakeTex(new Color(0.1f, 0.3f, 0.4f, 0.95f));
            var bgActive = MakeTex(new Color(0.2f, 0.45f, 0.55f, 1f));
            _button.normal.background = bg; _button.hover.background = bgHover; _button.active.background = bgActive;
            _button.focused.background = bg; _button.onNormal.background = bgActive; _button.onHover.background = bgActive;
            _button.normal.textColor = Ink; _button.hover.textColor = Color.white; _button.active.textColor = Color.white;
            _button.onNormal.textColor = Color.white; _button.onHover.textColor = Color.white;
            _field = new GUIStyle(GUI.skin.textField) { font = Font, fontSize = Px(18), alignment = TextAnchor.MiddleLeft, padding = new RectOffset(Px(8), Px(8), Px(4), Px(4)) };
            _field.normal.background = MakeTex(new Color(0.01f, 0.04f, 0.06f, 0.95f));
            _field.focused.background = MakeTex(new Color(0.02f, 0.1f, 0.14f, 1f));
            _field.normal.textColor = Ink; _field.focused.textColor = Color.white;
            _box = new GUIStyle(GUI.skin.box);
        }

        private static Texture2D MakeTex(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        public static int Px(float designPixels) => Mathf.Max(1, Mathf.RoundToInt(designPixels * S));
        public static float U(float designPixels) => designPixels * S;

        private static readonly System.Collections.Generic.Dictionary<(int, Color, TextAnchor, bool), GUIStyle> _styles =
            new System.Collections.Generic.Dictionary<(int, Color, TextAnchor, bool), GUIStyle>();

        /// <summary>Cached label style (IMGUI styles are expensive to allocate every frame).</summary>
        public static GUIStyle Style(float size, Color color, TextAnchor align = TextAnchor.UpperLeft, bool bold = false)
        {
            var key = (Px(size), color, align, bold);
            if (_styles.TryGetValue(key, out var st)) return st;
            st = new GUIStyle(_label) { fontSize = key.Item1, alignment = align };
            if (bold) st.font = FontBold;
            st.normal.textColor = color;
            _styles[key] = st;
            return st;
        }

        public static void Text(Rect r, string text, float size = 16, TextAnchor align = TextAnchor.UpperLeft, Color? color = null, bool bold = false, bool shadow = true)
        {
            var st = Style(size, color ?? Ink, align, bold);
            if (shadow)
            {
                var sh = Style(size, new Color(0, 0, 0, 0.75f * (color?.a ?? 1f)), align, bold);
                string plain = text.IndexOf("<color", System.StringComparison.Ordinal) >= 0 ? StripColor(text) : text;
                GUI.Label(new Rect(r.x + Mathf.Max(1, S), r.y + Mathf.Max(1, S), r.width, r.height), plain, sh);
            }
            GUI.Label(r, text, st);
        }

        private static string StripColor(string s) => System.Text.RegularExpressions.Regex.Replace(s, "<color=[^>]*>|</color>", "");

        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, White);
            GUI.color = old;
        }

        public static void Frame(Rect r, Color c, float thickness = 1f)
        {
            float t = Mathf.Max(1f, thickness * S);
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c);
            Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        public static void PanelBox(Rect r)
        {
            Fill(r, Panel);
            Frame(r, PanelLine);
            // Corner ticks for a "display" look.
            float c = U(8);
            Fill(new Rect(r.x, r.y, c, U(2)), Ink);
            Fill(new Rect(r.x, r.y, U(2), c), Ink);
            Fill(new Rect(r.xMax - c, r.yMax - U(2), c, U(2)), Ink);
            Fill(new Rect(r.xMax - U(2), r.yMax - c, U(2), c), Ink);
        }

        public static void Bar(Rect r, float value, Color fill, Color? back = null)
        {
            Fill(r, back ?? new Color(0, 0, 0, 0.5f));
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), fill);
        }

        public static bool Button(Rect r, string text, bool selected = false)
        {
            bool clicked = GUI.Toggle(r, selected, text, _button) != selected;
            if (clicked && SoundBank.Instance != null) SoundBank.Instance.PlayUi(Sfx.Click);
            return clicked;
        }

        public static string Field(Rect r, string value, int maxLength = 64) => GUI.TextField(r, value ?? "", maxLength, _field);

        public static float Slider(Rect r, float value, float min, float max) => GUI.HorizontalSlider(r, value, min, max);

        public static void Line(Vector2 a, Vector2 b, Color c, float width = 1f)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, a);
            Fill(new Rect(a.x, a.y - width * S * 0.5f, len, Mathf.Max(1f, width * S)), c);
            GUI.matrix = m;
        }

        public static void Circle(Vector2 c, float radius, Color col, int segments = 48, float width = 1f)
        {
            Vector2 prev = c + new Vector2(radius, 0);
            for (int i = 1; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector2 p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                Line(prev, p, col, width);
                prev = p;
            }
        }

        /// <summary>Corner brackets around a screen point (target designators).</summary>
        public static void Brackets(Vector2 c, float size, Color col, float width = 1.5f)
        {
            float h = size * 0.5f, l = size * 0.28f;
            float w = Mathf.Max(1f, width * S);
            Fill(new Rect(c.x - h, c.y - h, l, w), col); Fill(new Rect(c.x - h, c.y - h, w, l), col);
            Fill(new Rect(c.x + h - l, c.y - h, l, w), col); Fill(new Rect(c.x + h - w, c.y - h, w, l), col);
            Fill(new Rect(c.x - h, c.y + h - w, l, w), col); Fill(new Rect(c.x - h, c.y + h - l, w, l), col);
            Fill(new Rect(c.x + h - l, c.y + h - w, l, w), col); Fill(new Rect(c.x + h - w, c.y + h - l, w, l), col);
        }
    }
}
