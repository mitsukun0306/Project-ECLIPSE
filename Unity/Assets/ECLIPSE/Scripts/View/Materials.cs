using Eclipse.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Eclipse.Client
{
    /// <summary>Shared materials and textures. Shaders live in Resources/Shaders so builds include them.</summary>
    public static class Materials
    {
        private static Material _lit, _ocean, _sky, _alpha, _additive, _glow;
        private static Texture2D _soft, _smoke;

        public static readonly Color BlueAccent = new Color(0.25f, 0.62f, 1f);
        public static readonly Color RedAccent = new Color(1f, 0.36f, 0.25f);
        public static Color TeamColor(Team t) => t == Team.Blue ? BlueAccent : RedAccent;

        public static Shader FindShader(string name)
        {
            var s = Shader.Find(name);
            if (s == null) Debug.LogError($"[ECLIPSE] Shader '{name}' not found. Is Resources/Shaders present?");
            return s;
        }

        public static Material Lit => _lit != null ? _lit : (_lit = new Material(FindShader("Eclipse/Lit")) { name = "EclipseLit", enableInstancing = true });

        /// <summary>Per-instance lit material (for flashing / emission effects on one object).</summary>
        public static Material NewLit() => new Material(Lit);

        public static Material Ocean => _ocean != null ? _ocean : (_ocean = new Material(FindShader("Eclipse/Ocean")) { name = "EclipseOcean" });
        public static Material Sky => _sky != null ? _sky : (_sky = new Material(FindShader("Eclipse/Sky")) { name = "EclipseSky" });

        public static Material ParticleAlpha
        {
            get
            {
                if (_alpha != null) return _alpha;
                _alpha = new Material(FindShader("Eclipse/Particle")) { name = "ParticleAlpha", mainTexture = SmokeTexture };
                _alpha.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                _alpha.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                return _alpha;
            }
        }

        public static Material ParticleAdditive
        {
            get
            {
                if (_additive != null) return _additive;
                _additive = new Material(FindShader("Eclipse/Particle")) { name = "ParticleAdditive", mainTexture = SoftTexture };
                _additive.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                _additive.SetFloat("_DstBlend", (float)BlendMode.One);
                _additive.renderQueue = 3100;
                return _additive;
            }
        }

        /// <summary>Soft round sprite (additive glows: engines, flares, muzzle flashes).</summary>
        public static Material Glow
        {
            get
            {
                if (_glow != null) return _glow;
                _glow = new Material(ParticleAdditive) { name = "Glow" };
                return _glow;
            }
        }

        public static Texture2D SoftTexture
        {
            get
            {
                if (_soft != null) return _soft;
                const int n = 64;
                _soft = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Soft", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                        float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                        a = a * a * (3f - 2f * a);
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                    }
                _soft.SetPixels32(px);
                _soft.Apply(false, true);
                return _soft;
            }
        }

        /// <summary>Lumpy smoke puff sprite (value noise inside a soft disc).</summary>
        public static Texture2D SmokeTexture
        {
            get
            {
                if (_smoke != null) return _smoke;
                const int n = 64;
                _smoke = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Smoke", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float noise = Mathf.PerlinNoise(x * 0.12f, y * 0.12f) * 0.6f + Mathf.PerlinNoise(x * 0.31f + 7f, y * 0.31f + 3f) * 0.4f;
                        float a = Mathf.Clamp01((1f - r) * 1.6f) * Mathf.Lerp(0.55f, 1f, noise);
                        a = Mathf.Clamp01(a * a * 1.3f);
                        byte l = (byte)(Mathf.Lerp(0.82f, 1f, noise) * 255);
                        px[y * n + x] = new Color32(l, l, l, (byte)(a * 255));
                    }
                _smoke.SetPixels32(px);
                _smoke.Apply(false, true);
                return _smoke;
            }
        }
    }
}
