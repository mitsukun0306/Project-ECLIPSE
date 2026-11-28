using System.Collections.Generic;
using Eclipse.Core;
using UnityEngine;

namespace Eclipse.Client
{
    /// <summary>Visual for one unit: interpolated transform, wave riding, wakes, damage effects.</summary>
    public sealed class UnitView
    {
        public int Id;
        public UnitKind Kind;
        public Team Team;
        public string Name;
        public ModelRig Rig;
        public UnitSnap State;        // interpolated state this frame
        public bool SeenThisFrame;
        public float LastSeenTime;
        public Vector3 Position => Rig.Root.transform.position;
        public Quaternion Rotation => Rig.Root.transform.rotation;
        public Vector3 Velocity;
        public bool Alive => State.Alive;
        public Vector3 TurretAim;     // world point for own turret (optional)

        private float _wakeAcc, _smokeAcc, _bubbleAcc;
        private float _bob, _bobVel;
        private Vector3 _lastPos;
        private bool _hasLast;
        private bool _splashedDown;

        public Vector3 WorldPoint(Vector3 local) => Rig.Root.transform.TransformPoint(local);

        public void Apply(UnitSnap s, float dt, Vector3 cameraPos)
        {
            State = s;
            var spec = Specs.Of(Kind);
            Vector3 pos = new Vector3(s.Pos.x, s.Pos.y, s.Pos.z);
            float pitch = s.Pitch, roll = s.Roll;

            if (spec.Domain != Domain.Air)
            {
                // Ride the waves: heave follows the surface (damped), pitch/roll from local slope.
                // Big hulls average out short waves, so scale the response with length.
                bool surfaced = s.Pos.y > -4f;
                if (surfaced)
                {
                    float dist = Vector3.Distance(cameraPos, pos);
                    float h = SeaEnvironment.SampleHeight(pos.x, pos.z, dist);
                    float k = Mathf.Clamp01(60f / spec.Length);
                    _bobVel += ((h * Mathf.Lerp(0.35f, 1f, k)) - _bob) * 4f * dt;
                    _bobVel *= 1f - 2.5f * dt;
                    _bob += _bobVel * dt;
                    var slope = SeaEnvironment.SampleSlope(pos, s.Heading, spec.Length, spec.Beam);
                    pitch += slope.x * Mathf.Lerp(0.3f, 0.9f, k);
                    roll += slope.y * Mathf.Lerp(0.25f, 0.8f, k);
                    pos.y += _bob;
                }
            }

            var tf = Rig.Root.transform;
            tf.position = pos;
            tf.rotation = Quaternion.Euler(-pitch * Mathf.Rad2Deg, s.Heading * Mathf.Rad2Deg, -roll * Mathf.Rad2Deg);

            if (_hasLast && dt > 1e-4f) Velocity = Vector3.Lerp(Velocity, (pos - _lastPos) / dt, 0.3f);
            _lastPos = pos;
            _hasLast = true;

            Animate(s, spec, dt, cameraPos);
        }

        private void Animate(UnitSnap s, UnitSpec spec, float dt, Vector3 cameraPos)
        {
            if (Rig.Radar != null && s.Alive) Rig.Radar.Rotate(0, 120f * dt, 0, Space.Self);
            if (Rig.Propeller != null) Rig.Propeller.Rotate(0, 0, s.Speed * 40f * dt, Space.Self);
            if (Rig.Turret != null && TurretAim != Vector3.zero && s.Alive)
            {
                Vector3 local = Rig.Root.transform.InverseTransformPoint(TurretAim);
                float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                if (Mathf.Abs(yaw) < 155f)
                {
                    var target = Quaternion.Euler(0, yaw, 0);
                    Rig.Turret.localRotation = Quaternion.RotateTowards(Rig.Turret.localRotation, target, 25f * dt);
                }
            }

            var fx = Effects.Instance;
            if (fx == null) return;
            // Skip fine effects far from the camera (they would be sub-pixel anyway).
            float camDist = Vector3.Distance(cameraPos, Position);
            bool near = camDist < 9000f;
            Vector3 fwd = Rig.Root.transform.forward;

            if (spec.Domain != Domain.Air && s.Alive && near)
            {
                bool surfaceWake = s.Pos.y > -12f;
                float speed = Mathf.Abs(s.Speed);
                if (surfaceWake && speed > 0.8f)
                {
                    // Stern wash + spreading Kelvin arms + bow wave.
                    _wakeAcc += dt * (4f + speed * 1.2f) * (camDist < 3000f ? 1f : 0.4f);
                    while (_wakeAcc >= 1f)
                    {
                        _wakeAcc -= 1f;
                        Vector3 stern = WorldPoint(Rig.Stern);
                        stern.y = 0.4f;
                        Vector3 right = Rig.Root.transform.right;
                        float w = spec.Beam * 0.6f;
                        fx.Foam(stern + right * Random.Range(-w, w) * 0.4f, -fwd * speed * 0.3f, w * 0.9f, 9f + speed * 0.4f);
                        fx.Foam(stern + right * w * 0.5f, right * speed * 0.18f - fwd * speed * 0.15f, w * 0.5f, 7f);
                        fx.Foam(stern - right * w * 0.5f, -right * speed * 0.18f - fwd * speed * 0.15f, w * 0.5f, 7f);
                        if (s.Kind != UnitKind.Submarine || s.Pos.y > -2f)
                        {
                            Vector3 bow = WorldPoint(Rig.Bow);
                            bow.y = 0.8f;
                            float side = Random.value < 0.5f ? -1f : 1f;
                            fx.Foam(bow + right * side * spec.Beam * 0.3f, right * side * speed * 0.45f, spec.Beam * 0.35f, 4f);
                            if (speed > 9f && Random.value < 0.25f)
                                fx.Spray(bow + right * side * spec.Beam * 0.4f, right * side * 4f + Vector3.up * Random.Range(3f, 7f), spec.Beam * 0.2f, 1.2f);
                        }
                    }
                }
                if (s.Kind == UnitKind.Submarine && s.Pos.y < -2f && camDist < 1500f)
                {
                    _bubbleAcc += dt * speed * 1.5f;
                    while (_bubbleAcc >= 1f) { _bubbleAcc -= 1f; fx.Bubble(WorldPoint(Rig.Stern), 1.2f); }
                }
                if (spec.Domain == Domain.Surface && Rig.Funnel != Vector3.zero && s.Throttle > 0.6f)
                {
                    _smokeAcc += dt * 1.2f;
                    while (_smokeAcc >= 1f) { _smokeAcc -= 1f; fx.TrailSmoke(WorldPoint(Rig.Funnel), Vector3.up * 4f, 4f, 4f, new Color(0.55f, 0.55f, 0.55f, 0.4f)); }
                }
            }

            // Damage: fires and smoke columns.
            if (near && (s.Burning || (!s.Alive && spec.Domain != Domain.Air && s.Pos.y > -15f) || (s.Alive && s.Hp < 0.5f)))
            {
                float rate = s.Burning || !s.Alive ? 10f : 3f;
                _smokeAcc += dt * rate;
                while (_smokeAcc >= 1f)
                {
                    _smokeAcc -= 1f;
                    Vector3 p = WorldPoint(new Vector3(Random.Range(-0.3f, 0.3f) * spec.Beam, spec.Domain == Domain.Air ? 0f : 4f, Random.Range(-0.3f, 0.3f) * spec.Length));
                    if (spec.Domain == Domain.Air) p = WorldPoint(Rig.Engine);
                    Color smoke = new Color(0.1f, 0.1f, 0.1f);
                    fx.TrailSmoke(p, Vector3.up * 6f, spec.Domain == Domain.Air ? 4f : 9f, spec.Domain == Domain.Air ? 3f : 12f, smoke);
                    if (s.Burning || !s.Alive) fx.Fire(p, Vector3.up * 4f, spec.Domain == Domain.Air ? 3f : 6f);
                }
            }

            if (spec.Domain == Domain.Air && s.Alive && near)
            {
                // Wing-tip vapour in hard pulls and condensation trails at altitude.
                if (s.Pos.y > 4500f)
                {
                    _wakeAcc += dt * 20f;
                    while (_wakeAcc >= 1f) { _wakeAcc -= 1f; fx.TrailSmoke(WorldPoint(Rig.Engine), -fwd * 5f, 3f, 6f, new Color(1f, 1f, 1f, 0.5f)); }
                }
                else if (Mathf.Abs(s.Roll) > 0.9f && camDist < 1500f)
                {
                    _wakeAcc += dt * 25f;
                    while (_wakeAcc >= 1f)
                    {
                        _wakeAcc -= 1f;
                        fx.TrailSmoke(WorldPoint(new Vector3(6.4f, 0, -5f)), Vector3.zero, 0.8f, 0.6f, new Color(1f, 1f, 1f, 0.5f));
                        fx.TrailSmoke(WorldPoint(new Vector3(-6.4f, 0, -5f)), Vector3.zero, 0.8f, 0.6f, new Color(1f, 1f, 1f, 0.5f));
                    }
                }
            }

            if (spec.Domain == Domain.Air && !s.Alive && !_splashedDown && s.Pos.y <= 1f)
            {
                _splashedDown = true;
            }
        }

        public void SetVisible(bool v)
        {
            if (Rig.Root.activeSelf != v) Rig.Root.SetActive(v);
        }

        public void Destroy() => Object.Destroy(Rig.Root);
    }

    /// <summary>Visual for one projectile.</summary>
    public sealed class ProjectileView
    {
        public int Id;
        public ProjectileKind Kind;
        public Team Team;
        public GameObject Go;
        public Vector3 Position;
        public Vector3 Velocity;
        public bool SeenThisFrame;
        private float _trailAcc;
        private Vector3 _lastTrail;
        private bool _hasTrail;

        public void Apply(Vector3 pos, Vector3 vel, float dt, Vector3 cameraPos)
        {
            Position = pos;
            Velocity = vel;
            if (Go != null)
            {
                Go.transform.position = pos;
                if (vel.sqrMagnitude > 1f) Go.transform.rotation = Quaternion.LookRotation(vel.normalized);
            }

            var fx = Effects.Instance;
            if (fx == null) return;
            float camDist = Vector3.Distance(cameraPos, pos);
            if (camDist > 14000f) return;

            switch (Kind)
            {
                case ProjectileKind.AntiShipMissile:
                case ProjectileKind.SurfaceToAir:
                case ProjectileKind.AirToAir:
                {
                    // Smoke laid every few metres along the path (frame-rate independent).
                    float spacing = Kind == ProjectileKind.AntiShipMissile ? 9f : 14f;
                    if (!_hasTrail) { _lastTrail = pos; _hasTrail = true; }
                    float d = Vector3.Distance(_lastTrail, pos);
                    int n = Mathf.Min(Mathf.FloorToInt(d / spacing), 40);
                    for (int i = 1; i <= n; i++)
                    {
                        Vector3 p = Vector3.Lerp(_lastTrail, pos, i / (float)n);
                        fx.TrailSmoke(p, Vector3.zero, Kind == ProjectileKind.AntiShipMissile ? 3.5f : 2.5f, Kind == ProjectileKind.AntiShipMissile ? 5f : 3.5f, new Color(0.92f, 0.92f, 0.9f, 0.7f));
                    }
                    if (n > 0) _lastTrail = pos;
                    fx.Glow(pos - vel.normalized * 1.5f, camDist < 2000f ? 4f : camDist * 0.002f, 0.05f, new Color(1f, 0.8f, 0.5f));
                    break;
                }
                case ProjectileKind.Shell:
                    fx.Glow(pos, Mathf.Clamp(camDist * 0.0015f, 0.6f, 8f), 0.04f, new Color(1f, 0.75f, 0.4f, 0.6f));
                    break;
                case ProjectileKind.Flare:
                    fx.Glow(pos, 6f, 0.08f, new Color(1f, 0.95f, 0.8f));
                    _trailAcc += dt * 20f;
                    while (_trailAcc >= 1f) { _trailAcc -= 1f; fx.TrailSmoke(pos, Vector3.up, 2.5f, 2.5f, new Color(1f, 1f, 1f, 0.6f)); }
                    break;
                case ProjectileKind.HeavyTorpedo:
                case ProjectileKind.LightTorpedo:
                    _trailAcc += dt * 8f;
                    while (_trailAcc >= 1f)
                    {
                        _trailAcc -= 1f;
                        if (pos.y > -25f)
                            fx.Foam(new Vector3(pos.x, 0.3f, pos.z), Vector3.zero, 2.2f, 6f); // tell-tale wake line
                        if (camDist < 800f) fx.Bubble(pos, 0.6f);
                    }
                    break;
                case ProjectileKind.AswRocket:
                    fx.Glow(pos, 3f, 0.05f, new Color(1f, 0.8f, 0.5f));
                    _trailAcc += dt * 30f;
                    while (_trailAcc >= 1f) { _trailAcc -= 1f; fx.TrailSmoke(pos, Vector3.zero, 2.5f, 3f, new Color(0.9f, 0.9f, 0.88f, 0.7f)); }
                    break;
            }
        }

        public void Destroy()
        {
            if (Go != null) Object.Destroy(Go);
        }
    }

    /// <summary>
    /// Turns snapshots into a living scene: creates/destroys views, interpolates between the two
    /// snapshots bracketing the render time, and spawns effects/sounds for events.
    /// </summary>
    public sealed class WorldView : MonoBehaviour
    {
        public readonly Dictionary<int, UnitView> Units = new Dictionary<int, UnitView>();
        public readonly Dictionary<int, ProjectileView> Projectiles = new Dictionary<int, ProjectileView>();
        public Snapshot Latest { get; private set; }
        public int OwnUnitId => Latest?.Own?.UnitId ?? 0;
        public System.Action<GameEvent, Snapshot> OnEvent;

        private readonly Dictionary<int, UnitSnap> _aUnits = new Dictionary<int, UnitSnap>();
        private readonly Dictionary<int, ProjSnap> _aProj = new Dictionary<int, ProjSnap>();
        private readonly List<int> _remove = new List<int>();
        private Transform _root;
        private Mesh _missileMesh, _torpedoMesh, _shellMesh;

        public static WorldView Create()
        {
            var go = new GameObject("WorldView");
            var v = go.AddComponent<WorldView>();
            v._root = go.transform;
            return v;
        }

        public void Clear()
        {
            foreach (var u in Units.Values) u.Destroy();
            foreach (var p in Projectiles.Values) p.Destroy();
            Units.Clear();
            Projectiles.Clear();
            Latest = null;
        }

        public UnitView GetUnit(int id) => id != 0 && Units.TryGetValue(id, out var v) ? v : null;
        public UnitView OwnUnit => GetUnit(OwnUnitId);

        /// <summary>Handle a freshly received snapshot (events fire exactly once).</summary>
        public void OnSnapshot(Snapshot s, Vector3 listener)
        {
            Latest = s;
            foreach (var e in s.Events)
            {
                PlayEvent(e, s, listener);
                OnEvent?.Invoke(e, s);
            }
        }

        private void PlayEvent(GameEvent e, Snapshot s, Vector3 listener)
        {
            var fx = Effects.Instance;
            var sb = SoundBank.Instance;
            Vector3 p = new Vector3(e.Pos.x, e.Pos.y, e.Pos.z);
            switch (e.Kind)
            {
                case EventKind.Explosion:
                    fx?.Explosion(p, e.Value, p.y < 3f);
                    sb?.PlayAt(e.Value > 1.5f ? Sfx.BigBoom : Sfx.Boom, p, Mathf.Clamp01(0.4f + e.Value * 0.3f), 9000f, listener);
                    break;
                case EventKind.Splash:
                    fx?.Splash(p, e.Value);
                    sb?.PlayAt(Sfx.Splash, p, 0.6f, 3000f, listener);
                    break;
                case EventKind.Intercept:
                    fx?.Explosion(p, 0.35f, false);
                    sb?.PlayAt(Sfx.Boom, p, 0.5f, 6000f, listener);
                    break;
                case EventKind.Launch:
                {
                    var launcher = GetUnit(e.A);
                    var kind = (WeaponKind)e.Sub;
                    if (kind == WeaponKind.NavalGun)
                    {
                        Vector3 dir = launcher != null && launcher.Rig.Turret != null ? launcher.Rig.Turret.forward : Vector3.forward;
                        fx?.Muzzle(p + dir * 6f, dir, 1f);
                        sb?.PlayAt(Sfx.Gun, p, 0.9f, 9000f, listener);
                    }
                    else if (kind == WeaponKind.HeavyTorpedo)
                    {
                        if (p.y > -30f) fx?.Splash(new Vector3(p.x, 0, p.z), 0.3f);
                        sb?.PlayAt(Sfx.Splash, p, 0.4f, 2000f, listener);
                    }
                    else
                    {
                        fx?.LaunchPlume(p, kind == WeaponKind.AntiShipMissile || kind == WeaponKind.SurfaceToAir ? Vector3.up : (launcher != null ? launcher.Rig.Root.transform.forward : Vector3.forward));
                        sb?.PlayAt(Sfx.Launch, p, 0.8f, 7000f, listener);
                    }
                    break;
                }
                case EventKind.CiwsBurst:
                {
                    sb?.PlayAt(Sfx.Ciws, p, 0.7f, 4000f, listener);
                    // Aim tracers at the closest hostile missile we can see.
                    ProjectileView best = null;
                    float bestD = 2000f;
                    var shooter = GetUnit(e.A);
                    foreach (var pv in Projectiles.Values)
                    {
                        if (pv.Kind != ProjectileKind.AntiShipMissile || (shooter != null && pv.Team == shooter.Team)) continue;
                        float d = Vector3.Distance(pv.Position, p);
                        if (d < bestD) { bestD = d; best = pv; }
                    }
                    if (best != null) fx?.Tracer(p, best.Position + Random.insideUnitSphere * 15f);
                    break;
                }
                case EventKind.FlareRelease:
                    sb?.PlayAt(Sfx.Lock, p, 0.3f, 1500f, listener);
                    break;
            }
        }

        /// <summary>Interpolate and place everything for this frame.</summary>
        public void Render(IGameSession session, float dt, Vector3 cameraPos)
        {
            if (session == null || !session.Buffer.Sample(session.RenderTime, out var a, out var b, out float t)) return;

            _aUnits.Clear();
            foreach (var u in a.Units) _aUnits[u.Id] = u;
            _aProj.Clear();
            foreach (var p in a.Projectiles) _aProj[p.Id] = p;

            foreach (var v in Units.Values) v.SeenThisFrame = false;
            foreach (var ub in b.Units)
            {
                if (!Units.TryGetValue(ub.Id, out var view))
                {
                    view = new UnitView { Id = ub.Id, Kind = ub.Kind, Team = ub.Team, Name = ub.Name, Rig = Models.Build(ub.Kind, ub.Team) };
                    view.Rig.Root.transform.SetParent(_root, false);
                    Units[ub.Id] = view;
                }
                UnitSnap s = ub;
                if (_aUnits.TryGetValue(ub.Id, out var ua)) s = Lerp(ua, ub, t);
                view.SeenThisFrame = true;
                view.LastSeenTime = Time.time;
                view.SetVisible(true);
                view.Apply(s, dt, cameraPos);
            }
            _remove.Clear();
            foreach (var kv in Units)
            {
                if (kv.Value.SeenThisFrame) continue;
                // Lost contact: keep the last picture briefly, then drop it.
                if (Time.time - kv.Value.LastSeenTime > 1.5f) _remove.Add(kv.Key);
                else kv.Value.SetVisible(false);
            }
            foreach (int id in _remove) { Units[id].Destroy(); Units.Remove(id); }

            foreach (var v in Projectiles.Values) v.SeenThisFrame = false;
            foreach (var pb in b.Projectiles)
            {
                if (!Projectiles.TryGetValue(pb.Id, out var view))
                {
                    view = new ProjectileView { Id = pb.Id, Kind = pb.Kind, Team = pb.Team, Go = MakeProjectileObject(pb.Kind) };
                    Projectiles[pb.Id] = view;
                }
                Vector3 pos;
                Vector3 vel = ToV(pb.Vel);
                if (_aProj.TryGetValue(pb.Id, out var pa)) pos = Vector3.Lerp(ToV(pa.Pos), ToV(pb.Pos), t);
                else pos = ToV(pb.Pos) - vel * ((1f - t) * Mathf.Max(b.Time - a.Time, 0f)); // spawned between snapshots
                view.SeenThisFrame = true;
                view.Apply(pos, vel, dt, cameraPos);
            }
            _remove.Clear();
            foreach (var kv in Projectiles) if (!kv.Value.SeenThisFrame) _remove.Add(kv.Key);
            foreach (int id in _remove) { Projectiles[id].Destroy(); Projectiles.Remove(id); }
        }

        private static Vector3 ToV(Vec3 v) => new Vector3(v.x, v.y, v.z);

        private static UnitSnap Lerp(UnitSnap a, UnitSnap b, float t)
        {
            var s = b;
            s.Pos = Vec3.Lerp(a.Pos, b.Pos, t);
            s.Heading = MathX.LerpAngle(a.Heading, b.Heading, t);
            s.Pitch = MathX.Lerp(a.Pitch, b.Pitch, t);
            s.Roll = MathX.LerpAngle(a.Roll, b.Roll, t);
            s.Speed = MathX.Lerp(a.Speed, b.Speed, t);
            return s;
        }

        private GameObject MakeProjectileObject(ProjectileKind kind)
        {
            Mesh mesh;
            switch (kind)
            {
                case ProjectileKind.Shell: mesh = _shellMesh ?? (_shellMesh = Simple(0.25f, 1.2f, new Color(1f, 0.85f, 0.5f))); break;
                case ProjectileKind.HeavyTorpedo:
                case ProjectileKind.LightTorpedo: mesh = _torpedoMesh ?? (_torpedoMesh = Simple(0.35f, 6f, new Color(0.2f, 0.22f, 0.2f))); break;
                case ProjectileKind.Flare: return null;
                default: mesh = _missileMesh ?? (_missileMesh = Simple(0.3f, 5f, new Color(0.85f, 0.86f, 0.86f))); break;
            }
            var go = new GameObject("Proj_" + kind);
            go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Materials.Lit;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private static Mesh Simple(float radius, float length, Color color)
        {
            var mb = new MeshBuilder();
            mb.BodyOfRevolution(Vector3.zero, Quaternion.identity, length, 6, t => t > 0.8f ? radius * (1f - (t - 0.8f) / 0.2f) + 0.02f : radius, color, true, 5);
            return mb.Build("Projectile");
        }
    }
}
