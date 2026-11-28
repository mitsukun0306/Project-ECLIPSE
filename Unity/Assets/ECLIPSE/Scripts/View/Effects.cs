using UnityEngine;

namespace Eclipse.Client
{
    /// <summary>
    /// All particle effects go through a handful of shared world-space particle systems; callers
    /// emit individual particles with explicit position/velocity/size. One draw call per system.
    /// </summary>
    public sealed class Effects : MonoBehaviour
    {
        public static Effects Instance { get; private set; }

        private ParticleSystem _fire, _smoke, _spray, _foam, _spark, _flash, _bubble;

        public static Effects Create()
        {
            var go = new GameObject("Effects");
            var fx = go.AddComponent<Effects>();
            fx.Build();
            return fx;
        }

        private void Build()
        {
            Instance = this;
            _fire = MakeSystem("Fire", Materials.ParticleAdditive, 1500, -0.06f,
                Grad(new Color(1f, 0.95f, 0.7f, 1f), new Color(1f, 0.55f, 0.15f, 0.9f), new Color(0.6f, 0.15f, 0.05f, 0f)),
                Curve(0.6f, 1f, 1.6f));
            _smoke = MakeSystem("Smoke", Materials.ParticleAlpha, 3000, -0.025f,
                Grad(new Color(1f, 1f, 1f, 0f), new Color(1f, 1f, 1f, 0.75f), new Color(1f, 1f, 1f, 0f), 0.12f),
                Curve(0.5f, 1.6f, 3.2f));
            _spray = MakeSystem("Spray", Materials.ParticleAlpha, 2500, 1f,
                Grad(new Color(1f, 1f, 1f, 0.9f), new Color(0.95f, 0.97f, 1f, 0.6f), new Color(0.9f, 0.95f, 1f, 0f)),
                Curve(0.6f, 1.2f, 2.2f));
            _foam = MakeSystem("Foam", Materials.ParticleAlpha, 6000, 0f,
                Grad(new Color(1f, 1f, 1f, 0f), new Color(0.95f, 0.98f, 1f, 0.55f), new Color(0.9f, 0.96f, 1f, 0f), 0.08f),
                Curve(0.5f, 1.3f, 2.4f));
            _spark = MakeSystem("Spark", Materials.ParticleAdditive, 1500, 0.25f,
                Grad(new Color(1f, 0.95f, 0.75f, 1f), new Color(1f, 0.7f, 0.3f, 0.9f), new Color(1f, 0.4f, 0.1f, 0f)),
                Curve(1f, 1f, 0.6f));
            var sparkRenderer = _spark.GetComponent<ParticleSystemRenderer>();
            sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            sparkRenderer.velocityScale = 0.04f;
            sparkRenderer.lengthScale = 2f;
            _flash = MakeSystem("Flash", Materials.ParticleAdditive, 200, 0f,
                Grad(new Color(1f, 1f, 0.9f, 1f), new Color(1f, 0.8f, 0.5f, 0.6f), new Color(1f, 0.5f, 0.2f, 0f)),
                Curve(0.7f, 1.2f, 1.4f));
            _bubble = MakeSystem("Bubble", Materials.ParticleAlpha, 1500, -0.08f,
                Grad(new Color(0.8f, 0.95f, 1f, 0.7f), new Color(0.8f, 0.95f, 1f, 0.5f), new Color(0.8f, 0.95f, 1f, 0f)),
                Curve(0.6f, 1f, 1.4f));
        }

        private ParticleSystem MakeSystem(string name, Material mat, int max, float gravity, Gradient color, AnimationCurve size)
        {
            var go = new GameObject("FX_" + name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true; // keeps the system "playing" forever; emission module is off, we Emit() manually
            main.playOnAwake = false;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.startLifetime = 1f;
            main.startSpeed = 0f;
            main.startSize = 1f;
            main.scalingMode = ParticleSystemScalingMode.Shape;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(color);

            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, size);

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.drag = 0.6f;
            limit.multiplyDragByParticleSize = false;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.maxParticleSize = 4f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        private static Gradient Grad(Color a, Color b, Color c, float midTime = 0.3f)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, midTime), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(a.a, 0f), new GradientAlphaKey(b.a, midTime), new GradientAlphaKey(c.a, 1f) });
            return g;
        }

        private static AnimationCurve Curve(float start, float mid, float end) =>
            new AnimationCurve(new Keyframe(0f, start), new Keyframe(0.3f, mid), new Keyframe(1f, end));

        private static void Emit(ParticleSystem ps, Vector3 pos, Vector3 vel, float size, float life, Color color)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = vel,
                startSize = size,
                startLifetime = life,
                startColor = color,
                rotation = Random.Range(0f, 360f),
                applyShapeToPosition = false,
            };
            ps.Emit(p, 1);
        }

        // ------------------------------------------------------------------ public effects

        public void Explosion(Vector3 pos, float scale, bool water)
        {
            scale = Mathf.Max(0.15f, scale);
            int fire = Mathf.RoundToInt(14 * Mathf.Sqrt(scale)) + 4;
            for (int i = 0; i < fire; i++)
                Emit(_fire, pos + Random.insideUnitSphere * 3f * scale, Random.insideUnitSphere * 22f * scale + Vector3.up * 6f * scale,
                    Random.Range(6f, 14f) * scale, Random.Range(0.4f, 1.1f), Color.white);
            Emit(_flash, pos, Vector3.zero, 40f * scale, 0.25f, Color.white);
            for (int i = 0; i < fire; i++)
                Emit(_smoke, pos + Random.insideUnitSphere * 4f * scale, Random.insideUnitSphere * 8f * scale + Vector3.up * 5f,
                    Random.Range(10f, 20f) * scale, Random.Range(4f, 9f), new Color(0.18f, 0.17f, 0.16f));
            int sparks = Mathf.RoundToInt(20 * scale) + 6;
            for (int i = 0; i < sparks; i++)
                Emit(_spark, pos, Random.insideUnitSphere * 60f * Mathf.Sqrt(scale) + Vector3.up * 20f, Random.Range(0.5f, 1.2f), Random.Range(0.6f, 1.6f), Color.white);
            if (water) Splash(new Vector3(pos.x, 0, pos.z), scale * 1.4f);
        }

        public void Splash(Vector3 pos, float scale)
        {
            scale = Mathf.Max(0.2f, scale);
            int n = Mathf.RoundToInt(18 * Mathf.Sqrt(scale)) + 6;
            for (int i = 0; i < n; i++)
            {
                Vector2 r = Random.insideUnitCircle * 2.5f * scale;
                Vector3 v = new Vector3(r.x * 2f, Random.Range(18f, 34f) * Mathf.Sqrt(scale), r.y * 2f);
                Emit(_spray, pos + new Vector3(r.x, 0.5f, r.y), v, Random.Range(3f, 7f) * scale, Random.Range(1.6f, 3f), Color.white);
            }
            for (int i = 0; i < 10; i++)
            {
                Vector2 r = Random.insideUnitCircle.normalized;
                Emit(_foam, pos + new Vector3(r.x, 0.3f, r.y) * 3f * scale, new Vector3(r.x, 0, r.y) * 6f * scale, Random.Range(6f, 10f) * scale, Random.Range(4f, 7f), Color.white);
            }
        }

        public void Muzzle(Vector3 pos, Vector3 dir, float scale)
        {
            Emit(_flash, pos + dir * 2f * scale, dir * 10f, 10f * scale, 0.12f, Color.white);
            for (int i = 0; i < 4; i++)
                Emit(_fire, pos + dir * (2f + i * 2f) * scale, dir * 30f + Random.insideUnitSphere * 5f, Random.Range(2f, 4f) * scale, 0.2f, Color.white);
            for (int i = 0; i < 6; i++)
                Emit(_smoke, pos + dir * (3f + i) * scale, dir * Random.Range(8f, 20f) + Random.insideUnitSphere * 3f, Random.Range(4f, 7f) * scale, Random.Range(2f, 4f), new Color(0.75f, 0.74f, 0.72f));
        }

        public void LaunchPlume(Vector3 pos, Vector3 dir)
        {
            for (int i = 0; i < 18; i++)
                Emit(_smoke, pos + Random.insideUnitSphere * 2f, -dir * Random.Range(5f, 25f) + Random.insideUnitSphere * 6f, Random.Range(5f, 10f), Random.Range(3f, 6f), new Color(0.85f, 0.84f, 0.82f));
            Emit(_flash, pos, Vector3.zero, 14f, 0.2f, Color.white);
        }

        public void TrailSmoke(Vector3 pos, Vector3 vel, float size, float life, Color color) =>
            Emit(_smoke, pos, vel + Random.insideUnitSphere * 0.8f, size * Random.Range(0.8f, 1.2f), life, color);

        public void Fire(Vector3 pos, Vector3 vel, float size) =>
            Emit(_fire, pos, vel, size * Random.Range(0.7f, 1.3f), Random.Range(0.3f, 0.7f), Color.white);

        public void Glow(Vector3 pos, float size, float life, Color color) => Emit(_flash, pos, Vector3.zero, size, life, color);

        public void Foam(Vector3 pos, Vector3 vel, float size, float life) =>
            Emit(_foam, pos, vel, size * Random.Range(0.8f, 1.2f), life * Random.Range(0.8f, 1.2f), Color.white);

        public void Spray(Vector3 pos, Vector3 vel, float size, float life) =>
            Emit(_spray, pos, vel, size, life, Color.white);

        public void Bubble(Vector3 pos, float size) =>
            Emit(_bubble, pos + Random.insideUnitSphere * size, Vector3.up * Random.Range(1f, 3f), size * Random.Range(0.4f, 1f), Random.Range(1.5f, 3f), Color.white);

        public void Tracer(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist < 1f) return;
            Vector3 dir = d / dist;
            const float speed = 1100f;
            for (int i = 0; i < 3; i++)
                Emit(_spark, from + Random.insideUnitSphere * 0.5f, dir * speed + Random.insideUnitSphere * 25f, 0.6f, Mathf.Min(dist / speed, 1.5f), new Color(1f, 0.85f, 0.5f));
        }
    }
}
