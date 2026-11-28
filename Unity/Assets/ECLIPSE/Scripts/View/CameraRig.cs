using Eclipse.Core;
using UnityEngine;

namespace Eclipse.Client
{
    public enum CameraMode { Chase = 0, FirstPerson = 1, Tactical = 2, Weapon = 3, Spectate = 4, Attract = 5 }

    /// <summary>
    /// Switchable cameras. The look direction (Yaw/Pitch) is the player's aim and is shared
    /// between modes, so switching view never changes where the guns point.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public Camera Cam { get; private set; }
        public CameraMode Mode = CameraMode.Chase;
        public float Yaw;           // radians, world heading of the look direction
        public float Pitch = -0.12f; // radians, + = look up
        public float Zoom = 1f;     // chase distance / tactical altitude multiplier
        public bool Magnify;        // binoculars / periscope zoom
        public Vector3 AimPoint { get; private set; }
        public Vector3 AimDir { get; private set; }
        public int WeaponProjectileId;
        public int SpectateUnitId;
        public bool PeriscopeView { get; private set; }
        public bool SonarView { get; private set; }

        private float _weaponHold;
        private Vector3 _weaponLastPos, _weaponLastDir = Vector3.forward;
        private float _attractTimer;
        private int _attractTarget;
        private float _attractAngle;
        private Vector3 _smoothPos;
        private bool _hasSmooth;

        public static CameraRig Create()
        {
            var go = new GameObject("MainCamera");
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 45000f;
            cam.fieldOfView = 60f;
            cam.clearFlags = CameraClearFlags.Skybox;
            go.AddComponent<AudioListener>();
            var rig = go.AddComponent<CameraRig>();
            rig.Cam = cam;
            return rig;
        }

        public Vector3 LookDir => new Vector3(Mathf.Sin(Yaw) * Mathf.Cos(Pitch), Mathf.Sin(Pitch), Mathf.Cos(Yaw) * Mathf.Cos(Pitch));

        public void Look(Vector2 deltaRadians)
        {
            Yaw = Mathf.Repeat(Yaw + deltaRadians.x + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
            Pitch = Mathf.Clamp(Pitch + deltaRadians.y, -1.45f, 1.2f);
        }

        public void ResetBehind(float heading)
        {
            Yaw = heading;
            Pitch = -0.12f;
            _hasSmooth = false;
        }

        public void CycleMode()
        {
            Mode = Mode switch
            {
                CameraMode.Chase => CameraMode.FirstPerson,
                CameraMode.FirstPerson => CameraMode.Tactical,
                _ => CameraMode.Chase,
            };
            Magnify = false;
            _hasSmooth = false;
        }

        public void FollowWeapon(int projectileId)
        {
            WeaponProjectileId = projectileId;
            _weaponHold = 0f;
            Mode = CameraMode.Weapon;
        }

        public static string ModeName(CameraMode m, UnitKind? kind) => m switch
        {
            CameraMode.Chase => "追従視点",
            CameraMode.FirstPerson => kind == UnitKind.Fighter ? "コックピット" : kind == UnitKind.Submarine ? "潜望鏡" : "艦橋",
            CameraMode.Tactical => "戦術マップ",
            CameraMode.Weapon => "兵装追従",
            CameraMode.Spectate => "観戦",
            _ => "",
        };

        /// <summary>Place the camera for this frame. ownUnit may be null (dead / spectating).</summary>
        public void Tick(WorldView world, UnitView own, float dt)
        {
            UnitView focus = own;
            if (Mode == CameraMode.Spectate || own == null)
            {
                focus = world.GetUnit(SpectateUnitId);
                if (focus == null && Mode != CameraMode.Attract)
                {
                    // Pick any friendly survivor to watch.
                    foreach (var u in world.Units.Values)
                        if (u.Alive && (own == null || u.Team == own.Team)) { focus = u; SpectateUnitId = u.Id; break; }
                }
            }

            PeriscopeView = false;
            SonarView = false;
            float fovTarget = Magnify ? 18f : 60f;

            switch (Mode)
            {
                case CameraMode.Attract: TickAttract(world, dt); return;
                case CameraMode.Weapon:
                    if (TickWeapon(world, dt)) { ComputeAim(null, false); return; }
                    Mode = CameraMode.Chase;
                    break;
            }

            if (focus == null)
            {
                transform.position = new Vector3(0, 400, -2000);
                transform.rotation = Quaternion.LookRotation(LookDir);
                ComputeAim(null, false);
                return;
            }

            var spec = Specs.Of(focus.Kind);
            Vector3 up = Vector3.up;
            bool tactical = Mode == CameraMode.Tactical;

            if (Mode == CameraMode.FirstPerson && own != null && focus == own)
            {
                Vector3 pos;
                Quaternion rot = Quaternion.LookRotation(LookDir, up);
                if (focus.Kind == UnitKind.Fighter)
                {
                    pos = focus.WorldPoint(focus.Rig.Cockpit);
                    rot = Quaternion.LookRotation(LookDir, focus.Rotation * Vector3.up);
                    fovTarget = Magnify ? 25f : 70f;
                }
                else if (focus.Kind == UnitKind.Submarine)
                {
                    if (focus.State.Pos.y > Specs.PeriscopeDepth - 2f)
                    {
                        pos = focus.WorldPoint(focus.Rig.SailTop);
                        pos.y = SeaEnvironment.SampleHeight(pos.x, pos.z) + 1.6f; // periscope head just above the swell
                        PeriscopeView = true;
                        fovTarget = Magnify ? 8f : 32f;
                    }
                    else
                    {
                        pos = focus.WorldPoint(focus.Rig.Bow + new Vector3(0, 3f, 2f));
                        SonarView = true;
                    }
                }
                else
                {
                    pos = focus.WorldPoint(focus.Rig.Bridge);
                    fovTarget = Magnify ? 12f : 60f;
                }
                transform.SetPositionAndRotation(pos, rot);
            }
            else if (tactical)
            {
                float alt = 3500f * Zoom;
                Vector3 center = focus.Position;
                Vector3 flat = new Vector3(Mathf.Sin(Yaw), 0, Mathf.Cos(Yaw));
                Vector3 pos = center - flat * alt * 0.35f + Vector3.up * alt;
                transform.SetPositionAndRotation(pos, Quaternion.LookRotation((center - pos).normalized, flat));
                fovTarget = 55f;
            }
            else
            {
                float dist, height;
                switch (focus.Kind)
                {
                    case UnitKind.Fighter: dist = 42f; height = 7f; break;
                    case UnitKind.Submarine: dist = 120f; height = 18f; break;
                    default: dist = spec.Length * 1.7f; height = spec.Length * 0.28f; break;
                }
                dist *= Zoom;
                Vector3 target = focus.Position + up * height;
                Vector3 pos = target - LookDir * dist;
                // Keep surface-unit cameras above the waves, deep-submarine cameras below them.
                float wave = SeaEnvironment.SampleHeight(pos.x, pos.z);
                if (focus.Kind == UnitKind.Submarine && focus.State.Pos.y < -25f) pos.y = Mathf.Min(pos.y, wave - 4f);
                else pos.y = Mathf.Max(pos.y, wave + 3f);

                if (focus.Kind == UnitKind.Fighter)
                {
                    // Slight lag behind fast aircraft feels better than a rigid mount.
                    if (!_hasSmooth) { _smoothPos = pos - focus.Position; _hasSmooth = true; }
                    _smoothPos = Vector3.Lerp(_smoothPos, pos - focus.Position, 1f - Mathf.Exp(-dt * 12f));
                    pos = focus.Position + _smoothPos;
                }
                transform.SetPositionAndRotation(pos, Quaternion.LookRotation((target + LookDir * dist * 0.6f) - pos, up));
            }

            Cam.fieldOfView = Mathf.Lerp(Cam.fieldOfView, fovTarget, 1f - Mathf.Exp(-dt * 10f));
            ComputeAim(focus, tactical);
        }

        private void ComputeAim(UnitView focus, bool fromMouse)
        {
            Ray ray = fromMouse ? Cam.ScreenPointToRay(InputAdapter.MousePosition) : new Ray(transform.position, transform.forward);
            AimDir = ray.direction;
            if (focus != null && focus.Kind == UnitKind.Submarine && !fromMouse)
            {
                Vector3 flat = new Vector3(ray.direction.x, 0, ray.direction.z).normalized;
                AimPoint = focus.Position + flat * 4000f;
                return;
            }
            if (ray.direction.y < -0.0005f)
            {
                float t = -ray.origin.y / ray.direction.y;
                AimPoint = ray.origin + ray.direction * Mathf.Min(t, 30000f);
            }
            else
            {
                AimPoint = ray.origin + ray.direction * 30000f;
                // Guns can't shoot at the sky: project to the horizon.
                AimPoint = new Vector3(AimPoint.x, 0, AimPoint.z);
            }
        }

        private bool TickWeapon(WorldView world, float dt)
        {
            if (world.Projectiles.TryGetValue(WeaponProjectileId, out var p))
            {
                _weaponLastPos = p.Position;
                if (p.Velocity.sqrMagnitude > 1f) _weaponLastDir = Vector3.Lerp(_weaponLastDir, p.Velocity.normalized, 1f - Mathf.Exp(-dt * 4f));
                _weaponHold = 0f;
            }
            else
            {
                _weaponHold += dt;
                if (_weaponHold > 2.5f || WeaponProjectileId == 0) return false;
            }
            Vector3 dir = _weaponLastDir.sqrMagnitude > 0.01f ? _weaponLastDir.normalized : Vector3.forward;
            Vector3 pos = _weaponLastPos - dir * 22f + Vector3.up * 5f;
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(_weaponLastPos + dir * 30f - pos));
            Cam.fieldOfView = Mathf.Lerp(Cam.fieldOfView, 65f, 1f - Mathf.Exp(-dt * 6f));
            return true;
        }

        /// <summary>Title screen: slow cinematic orbit around a random unit of the background battle.</summary>
        private void TickAttract(WorldView world, float dt)
        {
            _attractTimer -= dt;
            var u = world.GetUnit(_attractTarget);
            if (u == null || !u.Alive || _attractTimer <= 0)
            {
                _attractTimer = 14f;
                var list = new System.Collections.Generic.List<UnitView>();
                foreach (var v in world.Units.Values) if (v.Alive && v.Kind != UnitKind.Submarine) list.Add(v);
                if (list.Count > 0) { u = list[Random.Range(0, list.Count)]; _attractTarget = u.Id; }
            }
            _attractAngle += dt * 0.06f;
            if (u == null)
            {
                transform.SetPositionAndRotation(new Vector3(0, 60, 0), Quaternion.Euler(5, _attractAngle * Mathf.Rad2Deg, 0));
                return;
            }
            var spec = Specs.Of(u.Kind);
            float r = u.Kind == UnitKind.Fighter ? 90f : spec.Length * 2.4f;
            Vector3 c = u.Position + Vector3.up * (u.Kind == UnitKind.Fighter ? 0f : spec.Length * 0.15f);
            Vector3 pos = c + new Vector3(Mathf.Sin(_attractAngle) * r, r * 0.25f, Mathf.Cos(_attractAngle) * r);
            pos.y = Mathf.Max(pos.y, SeaEnvironment.SampleHeight(pos.x, pos.z) + 4f);
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(c - pos));
            Cam.fieldOfView = 45f;
        }
    }
}
