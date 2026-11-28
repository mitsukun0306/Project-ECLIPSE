using UnityEngine;
using UnityEngine.Rendering;

namespace Eclipse.Client
{
    /// <summary>
    /// Ocean surface, sky, sun and fog. Wave parameters are shared between the shader and
    /// SampleHeight() so ships ride the same waves the player sees.
    /// </summary>
    public sealed class SeaEnvironment : MonoBehaviour
    {
        // xy = direction, z = steepness, w = wavelength (m)
        private static readonly Vector4[] Waves =
        {
            new Vector4(1f, 0.35f, 0.10f, 95f),
            new Vector4(0.7f, 0.9f, 0.12f, 52f),
            new Vector4(-0.4f, 1f, 0.10f, 31f),
            new Vector4(0.9f, -0.5f, 0.07f, 17f),
        };
        private const float WaveFade = 3500f;

        public static float WaveTime { get; private set; }
        public static SeaEnvironment Instance { get; private set; }

        private Transform _oceanTf;
        private Material _ocean;
        private Light _sun;
        private Color _airFog = new Color(0.72f, 0.80f, 0.87f);
        private readonly Color _waterFog = new Color(0.03f, 0.17f, 0.22f);
        private bool _underwater;

        public Light Sun => _sun;
        public bool Underwater => _underwater;

        public static SeaEnvironment Create()
        {
            var go = new GameObject("SeaEnvironment");
            var env = go.AddComponent<SeaEnvironment>();
            env.Build();
            return env;
        }

        private void Build()
        {
            Instance = this;

            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(transform, false);
            sunGo.transform.rotation = Quaternion.Euler(28f, -35f, 0f);
            _sun = sunGo.AddComponent<Light>();
            _sun.type = LightType.Directional;
            _sun.color = new Color(1f, 0.95f, 0.86f);
            _sun.intensity = 1.15f;
            _sun.shadows = LightShadows.None;
            RenderSettings.sun = _sun;

            RenderSettings.skybox = Materials.Sky;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.56f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = _airFog;
            RenderSettings.fogDensity = 0.000045f;

            _ocean = Materials.Ocean;
            for (int i = 0; i < Waves.Length; i++) _ocean.SetVector("_Wave" + i, Waves[i]);
            _ocean.SetFloat("_WaveFade", WaveFade);

            var oceanGo = new GameObject("Ocean");
            oceanGo.transform.SetParent(transform, false);
            oceanGo.AddComponent<MeshFilter>().sharedMesh = BuildOceanMesh();
            var mr = oceanGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _ocean;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _oceanTf = oceanGo.transform;
        }

        /// <summary>
        /// Camera-centred grid with spacing that grows with distance: ~6 m near the camera,
        /// hundreds of metres at the horizon, 241x241 vertices (fits 16-bit indices).
        /// </summary>
        private static Mesh BuildOceanMesh()
        {
            const int half = 120;
            const int n = half * 2 + 1;
            var verts = new Vector3[n * n];
            float Map(int i)
            {
                float t = Mathf.Abs(i);
                return Mathf.Sign(i) * (6f * t + 0.0075f * t * t * t);
            }
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    verts[z * n + x] = new Vector3(Map(x - half), 0, Map(z - half));
            var tris = new int[(n - 1) * (n - 1) * 6];
            int k = 0;
            for (int z = 0; z < n - 1; z++)
                for (int x = 0; x < n - 1; x++)
                {
                    int i = z * n + x;
                    tris[k++] = i; tris[k++] = i + n; tris[k++] = i + 1;
                    tris[k++] = i + 1; tris[k++] = i + n; tris[k++] = i + n + 1;
                }
            var m = new Mesh { name = "OceanGrid" };
            m.vertices = verts;
            m.triangles = tris;
            m.RecalculateNormals();
            // Waves displace vertices in the shader: give culling generous bounds.
            m.bounds = new Bounds(Vector3.zero, new Vector3(60000f, 200f, 60000f));
            return m;
        }

        /// <summary>Approximate surface height at a world position (Gerstner vertical component).</summary>
        public static float SampleHeight(float x, float z, float distanceFromCamera = 0f)
        {
            float fade = Mathf.Clamp01(1f - distanceFromCamera / WaveFade);
            float h = 0f;
            foreach (var w in Waves)
            {
                float k = 2f * Mathf.PI / w.w;
                float c = Mathf.Sqrt(9.81f / k);
                Vector2 d = new Vector2(w.x, w.y).normalized;
                float f = k * (d.x * x + d.y * z - c * WaveTime);
                h += w.z / k * fade * Mathf.Sin(f);
            }
            return h;
        }

        /// <summary>Surface slope (for pitching/rolling hulls), as height differences over a span.</summary>
        public static Vector2 SampleSlope(Vector3 pos, float heading, float length, float beam)
        {
            Vector3 fwd = new Vector3(Mathf.Sin(heading), 0, Mathf.Cos(heading));
            Vector3 right = new Vector3(Mathf.Cos(heading), 0, -Mathf.Sin(heading));
            float bow = SampleHeight(pos.x + fwd.x * length * 0.4f, pos.z + fwd.z * length * 0.4f);
            float stern = SampleHeight(pos.x - fwd.x * length * 0.4f, pos.z - fwd.z * length * 0.4f);
            float stb = SampleHeight(pos.x + right.x * beam * 0.5f, pos.z + right.z * beam * 0.5f);
            float port = SampleHeight(pos.x - right.x * beam * 0.5f, pos.z - right.z * beam * 0.5f);
            return new Vector2(Mathf.Atan2(bow - stern, length * 0.8f), Mathf.Atan2(port - stb, beam));
        }

        public void Follow(Camera cam, float dt)
        {
            WaveTime += dt;
            _ocean.SetFloat("_WaveTime", WaveTime);
            if (cam == null) return;
            Vector3 p = cam.transform.position;
            // Snap to the inner grid spacing so the near field doesn't swim.
            _oceanTf.position = new Vector3(Mathf.Round(p.x / 6f) * 6f, 0, Mathf.Round(p.z / 6f) * 6f);

            bool under = p.y < SampleHeight(p.x, p.z) - 0.3f;
            if (under != _underwater)
            {
                _underwater = under;
                RenderSettings.fogColor = under ? _waterFog : _airFog;
                RenderSettings.fogDensity = under ? 0.012f : 0.000045f;
                cam.clearFlags = under ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
                cam.backgroundColor = _waterFog;
            }
            if (under)
            {
                // Light fades with depth.
                float depth = Mathf.Clamp01(-p.y / 250f);
                Color c = Color.Lerp(_waterFog, new Color(0.005f, 0.03f, 0.05f), depth);
                RenderSettings.fogColor = c;
                cam.backgroundColor = c;
            }
        }
    }
}
