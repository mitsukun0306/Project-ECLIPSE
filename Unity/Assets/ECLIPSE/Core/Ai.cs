using System;

namespace Eclipse.Core
{
    public enum AiSkill : byte { Easy = 0, Normal = 1, Hard = 2 }

    /// <summary>
    /// Per-unit AI. Thinks a few times per second and writes a ControlInput, exactly like a
    /// player would; it never touches the simulation directly.
    /// </summary>
    public sealed class AiController
    {
        private readonly Unit _u;
        private readonly AiSkill _skill;
        private readonly Rng _rng;
        private float _thinkTimer;
        private float _missileTimer;
        private float _aswTimer;
        private float _aamTimer;
        private float _evadeTimer;
        private float _evadeHeading;
        private float _retreatTimer;
        private float _retreatHeading;
        private float _egressTimer;
        private float _flareTimer;
        private Vec3 _gunError;
        private ControlInput _cmd = ControlInput.Neutral;

        public AiController(Unit u, AiSkill skill, uint seed)
        {
            _u = u;
            _skill = skill;
            _rng = new Rng(seed);
            _thinkTimer = _rng.Range(0f, 0.3f);
            _missileTimer = _rng.Range(10f, 25f) * SkillDelay;
            _aswTimer = 5f;
            _cmd.Throttle = u.Domain == Domain.Air ? 0.7f : 0.6f;
            _cmd.OrderedDepth = u.Pos.y;
        }

        private float SkillDelay => _skill == AiSkill.Easy ? 1.6f : _skill == AiSkill.Hard ? 0.7f : 1f;
        private float SkillAimError => _skill == AiSkill.Easy ? 0.06f : _skill == AiSkill.Hard ? 0.015f : 0.03f;

        public ControlInput Think(World w, float dt)
        {
            _missileTimer -= dt; _aswTimer -= dt; _aamTimer -= dt;
            _evadeTimer -= dt; _retreatTimer -= dt; _egressTimer -= dt; _flareTimer -= dt;
            _thinkTimer -= dt;

            // Fire/flare are one-shot per think; clear them between thinks to avoid bursts.
            if (_thinkTimer > 0)
            {
                var hold = _cmd;
                hold.Flare = false;
                if (hold.Weapon != 0) hold.Fire = false;
                return hold;
            }
            _thinkTimer = _skill == AiSkill.Easy ? 0.4f : 0.25f;

            _cmd.Fire = false;
            _cmd.Flare = false;
            switch (_u.Kind)
            {
                case UnitKind.Destroyer:
                case UnitKind.Frigate: ThinkShip(w); break;
                case UnitKind.Submarine: ThinkSub(w); break;
                case UnitKind.Fighter: ThinkFighter(w); break;
            }
            return _cmd;
        }

        // ---------------------------------------------------------------- helpers

        private Unit NearestVisibleEnemy(World w, Func<Unit, bool> filter, float maxRange = float.MaxValue)
        {
            Unit best = null;
            float bestD = maxRange;
            foreach (var t in w.Units)
            {
                if (!t.Alive || t.Team == _u.Team || !w.IsVisibleTo(t, _u.Team) || !filter(t)) continue;
                float d = Vec3.Distance(_u.Pos, t.Pos);
                if (d < bestD) { bestD = d; best = t; }
            }
            return best;
        }

        private Unit Flagship(World w)
        {
            foreach (var t in w.Units) if (t.Alive && t.Team == _u.Team && t.Kind == UnitKind.Destroyer) return t;
            foreach (var t in w.Units) if (t.Alive && t.Team == _u.Team && t.Domain == Domain.Surface) return t;
            return null;
        }

        private void SteerVessel(float desiredHeading)
        {
            float err = MathX.WrapAngle(desiredHeading - _u.Heading);
            _cmd.Rudder = MathX.Clamp(err * 2.5f, -1f, 1f);
        }

        /// <summary>Keeps units inside the battle area.</summary>
        private bool AvoidBoundary(out float heading)
        {
            float lim = Specs.MapHalfSize * 0.85f;
            heading = 0;
            if (MathF.Abs(_u.Pos.x) < lim && MathF.Abs(_u.Pos.z) < lim) return false;
            heading = MathX.HeadingOf(new Vec3(-_u.Pos.x, 0, -_u.Pos.z));
            return true;
        }

        private Projectile IncomingTorpedo(World w)
        {
            foreach (var p in w.Projectiles)
            {
                if (!p.Alive || p.Team == _u.Team) continue;
                if (p.Kind != ProjectileKind.HeavyTorpedo && p.Kind != ProjectileKind.LightTorpedo) continue;
                if (!(p.VisibleMask != 0 && (p.VisibleMask & (1 << (int)_u.Team)) != 0)) continue;
                float d = Vec3.Distance(p.Pos, _u.Pos);
                if (d > 2600f) continue;
                if (p.TargetId == _u.Id || Vec3.Dot(p.Vel.Normalized, (_u.Pos - p.Pos).Flat.Normalized) > 0.85f) return p;
            }
            return null;
        }

        private Projectile IncomingAirThreat(World w)
        {
            foreach (var p in w.Projectiles)
            {
                if (!p.Alive || p.Team == _u.Team || p.TargetId != _u.Id) continue;
                if (p.Kind != ProjectileKind.SurfaceToAir && p.Kind != ProjectileKind.AirToAir) continue;
                if (Vec3.Distance(p.Pos, _u.Pos) < 3500f) return p;
            }
            return null;
        }

        private void AimAt(Vec3 point)
        {
            _cmd.AimPoint = point;
            _cmd.AimDir = (point - _u.Pos).Normalized;
        }

        // ---------------------------------------------------------------- surface ships

        private void ThinkShip(World w)
        {
            var flag = Flagship(w);
            bool isFlag = flag == _u;

            var torp = IncomingTorpedo(w);
            if (torp != null && _evadeTimer <= 0)
            {
                // Comb the torpedo track: turn to run parallel to it, away from its source.
                float th = MathX.HeadingOf(torp.Vel);
                float a = MathX.WrapAngle(th - _u.Heading);
                _evadeHeading = MathF.Abs(a) < MathX.Pi / 2 ? th : th + MathX.Pi;
                _evadeTimer = 25f;
            }

            var target = NearestVisibleEnemy(w, t => t.Domain == Domain.Surface || (t.Kind == UnitKind.Submarine && t.Pos.y > Specs.SurfacedDepth));
            var sub = NearestVisibleEnemy(w, t => t.Kind == UnitKind.Submarine && t.Pos.y <= Specs.SurfacedDepth, 6500f);

            float desired;
            float throttle = 0.75f;
            if (AvoidBoundary(out float inward)) desired = inward;
            else if (_evadeTimer > 0) { desired = _evadeHeading; throttle = 1f; }
            else if (sub != null && Vec3.Distance(sub.Pos, _u.Pos) < 2500f)
            {
                // Open the range from a close submarine while the rockets do their work.
                desired = MathX.HeadingOf((_u.Pos - sub.Pos).Flat);
                throttle = 1f;
            }
            else if (!isFlag && flag != null && (target == null || Vec3.Distance(target.Pos, _u.Pos) > 14000f))
            {
                // Escort station: abeam and slightly astern of the flagship.
                float side = (_u.Id % 2 == 0) ? 1f : -1f;
                Vec3 station = flag.Pos + MathX.Right(flag.Heading) * (800f * side) - MathX.Forward(flag.Heading) * 400f;
                Vec3 to = (station - _u.Pos).Flat;
                desired = to.Length > 150f ? MathX.HeadingOf(to) : flag.Heading;
                throttle = MathX.Clamp(flag.Throttle + to.Length / 1500f * MathF.Sign(Vec3.Dot(to, MathX.Forward(_u.Heading))), 0.3f, 1f);
            }
            else if (target != null)
            {
                float d = Vec3.Distance(target.Pos, _u.Pos);
                float bearing = MathX.HeadingOf((target.Pos - _u.Pos).Flat);
                if (d > 9000f) desired = bearing;
                else
                {
                    // Turn to unmask the guns while keeping roughly the preferred range.
                    float a = MathX.WrapAngle(bearing - _u.Heading);
                    float broadside = bearing - MathF.Sign(a == 0 ? 1 : a) * MathX.Pi * 0.5f;
                    desired = d < 5000f ? broadside + MathF.Sign(a) * 0.4f : broadside;
                }
            }
            else
            {
                // No contact: advance toward the enemy side of the map.
                desired = _u.Team == Team.Blue ? 0f : MathX.Pi;
                throttle = 0.6f;
            }

            SteerVessel(desired);
            _cmd.Throttle = throttle;

            // Weapons, highest priority first.
            var asw = _u.FindWeapon(WeaponKind.AswRocket);
            var ashm = _u.FindWeapon(WeaponKind.AntiShipMissile);
            if (sub != null && asw != null && asw.Ammo != 0 && _aswTimer <= 0 && Vec3.Distance(sub.Pos, _u.Pos) < asw.Spec.Range)
            {
                _cmd.Weapon = (byte)Array.IndexOf(_u.Weapons, asw);
                _cmd.LockTargetId = sub.Id;
                AimAt(sub.Pos);
                _cmd.Fire = true;
                _aswTimer = 16f * SkillDelay;
                return;
            }
            if (target != null && ashm != null && ashm.Ammo != 0 && _missileTimer <= 0 && Vec3.Distance(target.Pos, _u.Pos) < ashm.Spec.Range * 0.85f)
            {
                _cmd.Weapon = (byte)Array.IndexOf(_u.Weapons, ashm);
                _cmd.LockTargetId = target.Id;
                AimAt(target.Pos);
                _cmd.Fire = true;
                _missileTimer = _rng.Range(22f, 34f) * SkillDelay;
                return;
            }

            _cmd.Weapon = 0;
            _cmd.LockTargetId = 0;
            if (target != null)
            {
                var gun = _u.Weapons[0];
                float d = Vec3.Distance(target.Pos, _u.Pos);
                float flight = d / (Specs.ShellSpeed * 0.92f);
                Vec3 lead = target.Pos + target.Velocity * flight;
                if (_rng.Chance(0.25f))
                    _gunError = new Vec3(_rng.Range(-1f, 1f), 0, _rng.Range(-1f, 1f)) * (d * SkillAimError);
                AimAt(lead + _gunError);
                _cmd.Fire = d < gun.Spec.Range * 0.95f && World.GunCanBear(_u, _cmd.AimPoint);
            }
            else
            {
                AimAt(_u.Pos + MathX.Forward(_u.Heading) * 5000f);
            }
        }

        // ---------------------------------------------------------------- submarine

        private void ThinkSub(World w)
        {
            var torp = IncomingTorpedo(w);
            if (torp != null && _evadeTimer <= 0)
            {
                float th = MathX.HeadingOf(torp.Vel);
                _evadeHeading = th + (_rng.Chance(0.5f) ? 1.2f : -1.2f);
                _evadeTimer = 40f;
            }

            var target = NearestVisibleEnemy(w, t => t.Domain == Domain.Surface);
            float desired;
            float throttle;
            float depth;

            if (AvoidBoundary(out float inward)) { desired = inward; throttle = 0.5f; depth = -60f; }
            else if (_evadeTimer > 0) { desired = _evadeHeading; throttle = 1f; depth = -180f; }
            else if (_retreatTimer > 0) { desired = _retreatHeading; throttle = 0.55f; depth = -120f; }
            else if (target != null)
            {
                float d = Vec3.Distance2D(target.Pos, _u.Pos);
                Vec3 to = (target.Pos - _u.Pos).Flat;
                // Approach on an offset course so we end up on the target's bow.
                float bearing = MathX.HeadingOf(to);
                desired = d > 6000f ? bearing + 0.25f * (_u.Id % 2 == 0 ? 1 : -1) : bearing;
                throttle = d > 9000f ? 0.6f : 0.4f; // creep in quietly
                depth = -55f;

                var tube = _u.Weapons[0];
                if (tube.Ready && d < 5200f)
                {
                    Vec3 aim = target.Pos;
                    if (MathX.InterceptTime(_u.Pos, target.Pos, target.Velocity, Specs.TorpedoSpeed, out float t))
                        aim = target.Pos + target.Velocity * t;
                    float spread = SkillAimError * 6f;
                    aim += MathX.Right(_u.Heading) * (_rng.Range(-spread, spread) * d);
                    _cmd.Weapon = 0;
                    AimAt(aim);
                    _cmd.Fire = true;
                    if (_rng.Chance(0.45f))
                    {
                        // After a salvo, slip away deep before the hunters arrive.
                        _retreatTimer = 30f;
                        _retreatHeading = bearing + MathX.Pi * (_rng.Chance(0.5f) ? 0.7f : -0.7f);
                    }
                }
            }
            else
            {
                desired = _u.Team == Team.Blue ? 0.15f : MathX.Pi - 0.15f;
                throttle = 0.45f;
                depth = -80f;
            }

            SteerVessel(desired);
            _cmd.Throttle = throttle;
            _cmd.OrderedDepth = depth;
        }

        // ---------------------------------------------------------------- aircraft

        private void ThinkFighter(World w)
        {
            _cmd.SteerToAim = true;
            _cmd.Pitch = 0; _cmd.Roll = 0;

            var threat = IncomingAirThreat(w);
            if (threat != null)
            {
                if (_flareTimer <= 0)
                {
                    _cmd.Flare = _rng.Chance(_skill == AiSkill.Easy ? 0.5f : 0.9f);
                    _flareTimer = 2.5f;
                }
                // Beam the missile: turn perpendicular to its line of sight and dive a little.
                Vec3 los = (threat.Pos - _u.Pos).Flat.Normalized;
                Vec3 beam = Vec3.Cross(Vec3.Up, los);
                if (Vec3.Dot(beam, _u.Forward) < 0) beam = -beam;
                _cmd.AimDir = (beam + new Vec3(0, _u.Pos.y > 600f ? -0.25f : 0.1f, 0)).Normalized;
                _cmd.Throttle = 1f;
                return;
            }

            var air = NearestVisibleEnemy(w, t => t.Domain == Domain.Air, 16000f);
            var aam = _u.Weapons[0];
            var asm = _u.Weapons.Length > 1 ? _u.Weapons[1] : null;

            if (AvoidBoundary(out float inward))
            {
                _cmd.AimDir = (MathX.Forward(inward) + new Vec3(0, (1200f - _u.Pos.y) / 3000f, 0)).Normalized;
                _cmd.Throttle = 0.8f;
                return;
            }

            if (air != null)
            {
                float d = Vec3.Distance(air.Pos, _u.Pos);
                Vec3 lead = air.Pos + air.Velocity * MathF.Min(d / 700f, 3f);
                _cmd.AimDir = (lead - _u.Pos).Normalized;
                _cmd.AimPoint = lead;
                _cmd.Throttle = d > 4000f ? 1f : 0.75f;
                _cmd.Weapon = 0;
                _cmd.LockTargetId = air.Id;
                if (aam.Ammo != 0 && _aamTimer <= 0 && d < 7000f && w.FindLockTarget(_u, aam, _cmd.AimDir, air.Id) != null)
                {
                    _cmd.Fire = true;
                    _aamTimer = _rng.Range(5f, 9f) * SkillDelay;
                }
                return;
            }

            var ship = NearestVisibleEnemy(w, t => t.Domain == Domain.Surface);
            if (ship != null && asm != null && asm.Ammo != 0 && _egressTimer <= 0)
            {
                float d = Vec3.Distance2D(ship.Pos, _u.Pos);
                Vec3 flat = (ship.Pos - _u.Pos).Flat.Normalized;
                // Ingress low to stay under the fire-control radar horizon, pop up to launch.
                float wantAlt = d > 22000f ? 900f : 40f;
                _cmd.AimDir = (flat + new Vec3(0, MathX.Clamp((wantAlt - _u.Pos.y) / 2000f, -0.4f, 0.4f), 0)).Normalized;
                _cmd.Throttle = 0.9f;
                _cmd.Weapon = 1;
                _cmd.LockTargetId = ship.Id;
                if (d < 17000f && w.FindLockTarget(_u, asm, _cmd.AimDir, ship.Id) != null)
                {
                    _cmd.Fire = true;
                    _egressTimer = 25f;
                }
                return;
            }

            // Combat air patrol over the flagship.
            var flag = Flagship(w);
            Vec3 center = flag != null ? flag.Pos : new Vec3(0, 0, _u.Team == Team.Blue ? -4000f : 4000f);
            float ang = w.Time * 0.05f + _u.Id;
            Vec3 orbit = center + new Vec3(MathF.Sin(ang) * 3500f, 1500f, MathF.Cos(ang) * 3500f);
            _cmd.AimDir = (orbit - _u.Pos).Normalized;
            _cmd.Throttle = 0.65f;
            _cmd.Weapon = 0;
        }
    }
}
