using UnityEngine;

namespace Eclipse.Client
{
    public enum Sfx { Boom, BigBoom, Gun, Launch, Splash, Ciws, Ping, Lock, Warning, Click, Hit }

    /// <summary>
    /// Procedurally synthesised placeholder sounds (no audio assets needed) and a pool of 3D
    /// sources. Distant sounds arrive late: sound travels at 340 m/s.
    /// </summary>
    public sealed class SoundBank : MonoBehaviour
    {
        public static SoundBank Instance { get; private set; }
        private const int Rate = 22050;
        private const float SpeedOfSound = 340f;

        private AudioClip[] _clips;
        private AudioSource[] _pool;
        private int _next;
        private AudioSource _ui, _engine;
        private AudioClip _shipLoop, _jetLoop, _subLoop;
        private float _masterVolume = 0.8f;

        public float MasterVolume
        {
            get => _masterVolume;
            set { _masterVolume = Mathf.Clamp01(value); AudioListener.volume = _masterVolume; }
        }

        public static SoundBank Create()
        {
            var go = new GameObject("SoundBank");
            var sb = go.AddComponent<SoundBank>();
            sb.Build();
            return sb;
        }

        private void Build()
        {
            Instance = this;
            var rng = new System.Random(1234);
            float Noise() => (float)(rng.NextDouble() * 2.0 - 1.0);

            _clips = new AudioClip[System.Enum.GetValues(typeof(Sfx)).Length];
            _clips[(int)Sfx.Boom] = Synth("Boom", 2.6f, (t, n) => LowNoise(ref _lp1, Noise(), Mathf.Lerp(0.25f, 0.02f, t / 2.6f)) * Env(t, 0.005f, 1.6f) * 1.8f);
            _clips[(int)Sfx.BigBoom] = Synth("BigBoom", 4.5f, (t, n) => (LowNoise(ref _lp1, Noise(), Mathf.Lerp(0.18f, 0.01f, t / 4.5f)) * 2f + Mathf.Sin(t * 2f * Mathf.PI * 38f) * 0.3f) * Env(t, 0.01f, 1.2f));
            _clips[(int)Sfx.Gun] = Synth("Gun", 1.2f, (t, n) => (LowNoise(ref _lp1, Noise(), 0.3f) * 1.4f + Mathf.Sin(t * 2f * Mathf.PI * (70f - 40f * t)) * 0.6f) * Env(t, 0.002f, 5f));
            _clips[(int)Sfx.Launch] = Synth("Launch", 2.4f, (t, n) => LowNoise(ref _lp1, Noise(), 0.35f + 0.2f * Mathf.Sin(t * 3f)) * Mathf.Clamp01(t * 8f) * Mathf.Exp(-t * 1.1f) * 1.2f);
            _clips[(int)Sfx.Splash] = Synth("Splash", 1.6f, (t, n) => (Noise() - LowNoise(ref _lp1, Noise(), 0.1f)) * 0.5f * Env(t, 0.01f, 2.6f));
            _clips[(int)Sfx.Ciws] = Synth("Ciws", 0.4f, (t, n) => (Mathf.Sign(Mathf.Sin(t * 2f * Mathf.PI * 75f)) * 0.35f + Noise() * 0.25f) * Env(t, 0.005f, 6f));
            _clips[(int)Sfx.Ping] = Synth("Ping", 2.6f, (t, n) =>
                Mathf.Sin(t * 2f * Mathf.PI * 1350f) * (Env(t, 0.004f, 2.2f) * 0.5f + (t > 1.1f ? Env(t - 1.1f, 0.004f, 3f) * 0.15f : 0f)));
            _clips[(int)Sfx.Lock] = Synth("Lock", 0.12f, (t, n) => Mathf.Sin(t * 2f * Mathf.PI * 1760f) * 0.3f * Mathf.Clamp01((0.12f - t) * 40f));
            _clips[(int)Sfx.Warning] = Synth("Warning", 0.5f, (t, n) => Mathf.Sin(t * 2f * Mathf.PI * (t < 0.25f ? 880f : 660f)) * 0.25f);
            _clips[(int)Sfx.Click] = Synth("Click", 0.05f, (t, n) => Mathf.Sin(t * 2f * Mathf.PI * 1200f) * 0.2f * (1f - t / 0.05f));
            _clips[(int)Sfx.Hit] = Synth("Hit", 0.25f, (t, n) => (Mathf.Sin(t * 2f * Mathf.PI * 520f) + Noise() * 0.3f) * 0.3f * Env(t, 0.002f, 14f));

            _shipLoop = Loop("ShipLoop", 3f, () => LowNoise(ref _lp2, Noise(), 0.03f) * 2.2f);
            _jetLoop = Loop("JetLoop", 3f, () => LowNoise(ref _lp2, Noise(), 0.4f) * 0.6f);
            _subLoop = Loop("SubLoop", 3f, () => LowNoise(ref _lp2, Noise(), 0.012f) * 2.5f);

            _pool = new AudioSource[20];
            for (int i = 0; i < _pool.Length; i++)
            {
                var go = new GameObject("Sfx" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.dopplerLevel = 0.3f;
                _pool[i] = src;
            }
            _ui = gameObject.AddComponent<AudioSource>();
            _ui.spatialBlend = 0f;
            _ui.playOnAwake = false;
            _engine = gameObject.AddComponent<AudioSource>();
            _engine.spatialBlend = 0f;
            _engine.loop = true;
            _engine.playOnAwake = false;
            AudioListener.volume = _masterVolume;
        }

        private float _lp1, _lp2;
        private static float LowNoise(ref float state, float input, float k)
        {
            state += (input - state) * Mathf.Clamp01(k);
            return state;
        }

        private static float Env(float t, float attack, float decay) =>
            t < attack ? t / attack : Mathf.Exp(-(t - attack) * decay);

        private static AudioClip Synth(string name, float seconds, System.Func<float, int, float> f)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            float peak = 0.0001f;
            for (int i = 0; i < n; i++)
            {
                data[i] = f(i / (float)Rate, i);
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            float norm = peak > 1f ? 1f / peak : 1f;
            for (int i = 0; i < n; i++) data[i] *= norm;
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Seamless loop: synthesise, then cross-fade the tail into the head.</summary>
        private static AudioClip Loop(string name, float seconds, System.Func<float> f)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            int fade = Rate / 4;
            var raw = new float[n + fade];
            for (int i = 0; i < raw.Length; i++) raw[i] = f();
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = raw[i];
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                data[i] = raw[i] * k + raw[n + i] * (1f - k);
            }
            float peak = 0.0001f;
            foreach (var s in data) peak = Mathf.Max(peak, Mathf.Abs(s));
            for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.5f;
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Play a 3D one-shot at a world position, delayed by sound travel time from the listener.</summary>
        public void PlayAt(Sfx sfx, Vector3 pos, float volume = 1f, float maxDistance = 6000f, Vector3? listener = null)
        {
            var src = _pool[_next];
            _next = (_next + 1) % _pool.Length;
            src.transform.position = pos;
            src.clip = _clips[(int)sfx];
            src.volume = volume;
            src.minDistance = maxDistance * 0.04f;
            src.maxDistance = maxDistance;
            src.pitch = Random.Range(0.92f, 1.06f);
            float delay = 0f;
            if (listener.HasValue)
            {
                float d = Vector3.Distance(listener.Value, pos);
                if (d > maxDistance) return;
                delay = Mathf.Min(d / SpeedOfSound, 6f);
            }
            if (delay > 0.02f) src.PlayDelayed(delay);
            else src.Play();
        }

        public void PlayUi(Sfx sfx, float volume = 0.6f) => _ui.PlayOneShot(_clips[(int)sfx], volume);

        /// <summary>Continuous engine/propulsion bed for the player's own unit.</summary>
        public void SetEngine(Eclipse.Core.UnitKind? kind, float level)
        {
            if (kind == null) { if (_engine.isPlaying) _engine.Stop(); return; }
            AudioClip want = kind == Eclipse.Core.UnitKind.Fighter ? _jetLoop : kind == Eclipse.Core.UnitKind.Submarine ? _subLoop : _shipLoop;
            if (_engine.clip != want) { _engine.clip = want; _engine.Play(); }
            if (!_engine.isPlaying) _engine.Play();
            level = Mathf.Clamp01(level);
            _engine.volume = Mathf.Lerp(0.12f, 0.45f, level);
            _engine.pitch = kind == Eclipse.Core.UnitKind.Fighter ? Mathf.Lerp(0.8f, 1.35f, level) : Mathf.Lerp(0.75f, 1.15f, level);
        }
    }
}
