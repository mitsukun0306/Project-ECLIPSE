using System;

namespace Eclipse.Core
{
    public sealed partial class World
    {
        /// <summary>Which targets a weapon can lock.</summary>
        public static bool CanTarget(WeaponKind kind, Unit target)
        {
            switch (kind)
            {
                case WeaponKind.AntiShipMissile:
                case WeaponKind.AirToShip:
                    return target.Domain == Domain.Surface || (target.Kind == UnitKind.Submarine && target.Pos.y > Specs.SurfacedDepth);
                case WeaponKind.AswRocket:
                    return target.Kind == UnitKind.Submarine && target.Pos.y <= Specs.SurfacedDepth;
                case WeaponKind.AirToAir:
                case WeaponKind.SurfaceToAir:
                    return target.Domain == Domain.Air && target.Pos.y > 1f;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Picks the target a weapon would lock: the requested id if valid, otherwise the visible
        /// enemy closest to the crosshair direction inside range (and the seeker cone for AAMs).
        /// </summary>
        public Unit FindLockTarget(Unit shooter, WeaponState w, Vec3 aimDir, int requestedId)
        {
            if (!w.Spec.NeedsLock) return null;
            var req = GetUnit(requestedId);
            if (req != null && IsValidLock(shooter, w, req, aimDir)) return req;

            Unit best = null;
            float bestScore = float.MaxValue;
            Vec3 aim = aimDir.Normalized;
            foreach (var t in Units)
            {
                if (!IsValidLock(shooter, w, t, aim)) continue;
                Vec3 to = t.Pos - shooter.Pos;
                float d = to.Length;
                float ang = MathF.Acos(MathX.Clamp(Vec3.Dot(to / MathF.Max(d, 1f), aim), -1f, 1f));
                // Prefer what the player looks at; distance breaks ties.
                float score = ang * 4000f + d * 0.15f;
                if (score < bestScore) { bestScore = score; best = t; }
            }
            return best;
        }

        private bool IsValidLock(Unit shooter, WeaponState w, Unit t, Vec3 aimDir)
        {
            if (!t.Alive || t.Team == shooter.Team || !IsVisibleTo(t, shooter.Team)) return false;
            if (!CanTarget(w.Spec.Kind, t)) return false;
            float d = Vec3.Distance(shooter.Pos, t.Pos);
            if (d > w.Spec.Range) return false;
            if (w.Spec.Kind == WeaponKind.AirToAir)
            {
                Vec3 to = (t.Pos - shooter.Pos) / MathF.Max(d, 1f);
                bool inAimCone = Vec3.Dot(to, aimDir.Normalized) > MathF.Cos(Specs.AamLockCone);
                bool inNoseCone = Vec3.Dot(to, shooter.Forward) > MathF.Cos(Specs.AamLockCone);
                if (!inAimCone && !inNoseCone) return false;
            }
            if (w.Spec.Kind == WeaponKind.AirToShip)
            {
                Vec3 to = ((t.Pos - shooter.Pos).Flat).Normalized;
                if (Vec3.Dot(to, MathX.Forward(shooter.Heading)) < MathF.Cos(70f * MathX.Deg2Rad)) return false;
            }
            return true;
        }

        private void HandleWeapons(Unit u, ControlInput input, float dt)
        {
            int idx = MathX.ClampIndex(input.Weapon, u.Weapons.Length);
            var w = u.Weapons[idx];
            if (!w.Spec.PlayerSelectable) { idx = 0; w = u.Weapons[0]; }

            var lockTarget = FindLockTarget(u, w, input.AimDir, input.LockTargetId);
            u.LockTargetId = lockTarget?.Id ?? 0;

            if (input.Flare) TryFlare(u);

            if (!input.Fire || !w.Ready) return;
            if (w.Spec.NeedsLock && lockTarget == null) return;

            bool fired = w.Spec.Kind switch
            {
                WeaponKind.NavalGun => FireGun(u, input.AimPoint),
                WeaponKind.AntiShipMissile => FireMissile(u, lockTarget, ProjectileKind.AntiShipMissile, w.Spec.Range),
                WeaponKind.AirToShip => FireMissile(u, lockTarget, ProjectileKind.AntiShipMissile, w.Spec.Range),
                WeaponKind.AirToAir => FireMissile(u, lockTarget, ProjectileKind.AirToAir, w.Spec.Range),
                WeaponKind.AswRocket => FireAswRocket(u, lockTarget),
                WeaponKind.HeavyTorpedo => FireTorpedo(u, input.AimPoint, w.Spec.Range),
                _ => false,
            };

            if (!fired) return;
            w.Cooldown = w.Spec.Reload;
            if (w.Ammo > 0) w.Ammo--;
        }

        /// <summary>Gun can't fire into its own superstructure: blind arc astern.</summary>
        public static bool GunCanBear(Unit u, Vec3 aimPoint)
        {
            float bearing = MathX.WrapAngle(MathX.HeadingOf((aimPoint - u.Pos).Flat) - u.Heading);
            return MathF.Abs(bearing) < 155f * MathX.Deg2Rad;
        }

        private bool FireGun(Unit u, Vec3 aimPoint)
        {
            if (!GunCanBear(u, aimPoint)) return false;
            var w = u.FindWeapon(WeaponKind.NavalGun);
            Vec3 muzzle = u.Pos + MathX.Forward(u.Heading) * (u.Spec.Length * 0.3f) + new Vec3(0, 9f, 0);
            Vec3 flat = (aimPoint - muzzle).Flat;
            float x = MathF.Min(flat.Length, w.Spec.Range);
            float y = MathF.Max(aimPoint.y, -2f) - muzzle.y;
            if (!MathX.BallisticElevation(Specs.ShellSpeed, x, y, out float elev)) elev = 45f * MathX.Deg2Rad;

            // Dispersion grows with range; shooter heel adds a little more.
            float spread = (0.12f + 0.25f * x / w.Spec.Range) * MathX.Deg2Rad;
            float yaw = MathX.HeadingOf(flat) + Rng.Range(-spread, spread);
            elev += Rng.Range(-spread, spread) * 0.6f;
            float speed = Specs.ShellSpeed * Rng.Range(0.995f, 1.005f);

            var p = new Projectile
            {
                Id = NextId(), Kind = ProjectileKind.Shell, Team = u.Team, OwnerId = u.Id,
                Pos = muzzle, Vel = MathX.Forward(yaw, elev) * speed + u.Velocity, Fuel = 60f,
            };
            Projectiles.Add(p);
            Emit(new GameEvent(EventKind.Launch, muzzle, u.Id, p.Id, 0, (byte)WeaponKind.NavalGun));
            return true;
        }

        private bool FireMissile(Unit u, Unit target, ProjectileKind kind, float range)
        {
            Vec3 pos, vel;
            float speed = kind == ProjectileKind.AirToAir ? Specs.AamSpeed : Specs.AshmSpeed;
            if (u.Domain == Domain.Air)
            {
                pos = u.Pos - new Vec3(0, 2f, 0);
                vel = u.Forward * (u.Speed + 40f);
            }
            else
            {
                // Vertical launch cell amidships.
                pos = u.Pos + MathX.Forward(u.Heading) * (u.Spec.Length * 0.15f) + new Vec3(0, 8f, 0);
                vel = new Vec3(0, 70f, 0) + u.Velocity;
            }
            var p = new Projectile
            {
                Id = NextId(), Kind = kind, Team = u.Team, OwnerId = u.Id, TargetId = target.Id,
                Pos = pos, Vel = vel, Fuel = range / speed + 6f, Acquired = true,
            };
            Projectiles.Add(p);
            byte sub = (byte)(kind == ProjectileKind.AirToAir ? WeaponKind.AirToAir : (u.Domain == Domain.Air ? WeaponKind.AirToShip : WeaponKind.AntiShipMissile));
            Emit(new GameEvent(EventKind.Launch, pos, u.Id, p.Id, 0, sub));
            Emit(new GameEvent(EventKind.MissileWarning, target.Pos, p.Id, target.Id, 0, (byte)kind));
            return true;
        }

        private bool FireAswRocket(Unit u, Unit target)
        {
            Vec3 pos = u.Pos + MathX.Forward(u.Heading) * (u.Spec.Length * 0.2f) + new Vec3(0, 8f, 0);
            // Aim where the submarine will be when the torpedo enters the water.
            float flight = Vec3.Distance2D(pos, target.Pos) / Specs.AswRocketSpeed * 1.25f;
            Vec3 predicted = target.Pos + target.Velocity * flight;
            Vec3 splash = new Vec3(predicted.x, 0, predicted.z);
            // Drop slightly short so the torpedo approaches from our side.
            Vec3 back = (pos - splash).Flat.Normalized;
            splash += back * 150f;

            Vec3 flat = (splash - pos).Flat;
            const float speed = Specs.AswRocketSpeed * 1.15f;
            if (!MathX.BallisticElevation(speed, flat.Length, -pos.y, out float elev)) elev = 45f * MathX.Deg2Rad;
            var p = new Projectile
            {
                Id = NextId(), Kind = ProjectileKind.AswRocket, Team = u.Team, OwnerId = u.Id, TargetId = target.Id,
                Pos = pos, Vel = MathX.Forward(MathX.HeadingOf(flat), elev) * speed, AimPoint = splash, Fuel = 60f,
            };
            Projectiles.Add(p);
            Emit(new GameEvent(EventKind.Launch, pos, u.Id, p.Id, 0, (byte)WeaponKind.AswRocket));
            return true;
        }

        private bool FireTorpedo(Unit u, Vec3 aimPoint, float range)
        {
            Vec3 dir = (aimPoint - u.Pos).Flat;
            float heading = dir.Length > 50f ? MathX.HeadingOf(dir) : u.Heading;
            // Tubes are in the bow; allow a generous gyro angle but not straight astern.
            float off = MathX.WrapAngle(heading - u.Heading);
            float maxGyro = 120f * MathX.Deg2Rad;
            heading = u.Heading + MathX.Clamp(off, -maxGyro, maxGyro);

            Vec3 pos = u.Pos + MathX.Forward(u.Heading) * (u.Spec.Length * 0.45f) - new Vec3(0, 2f, 0);
            float runDepth = MathX.Clamp(u.Pos.y, -80f, -6f);
            var p = new Projectile
            {
                Id = NextId(), Kind = ProjectileKind.HeavyTorpedo, Team = u.Team, OwnerId = u.Id,
                Pos = pos, Vel = MathX.Forward(heading) * Specs.TorpedoSpeed, AimPoint = aimPoint,
                Fuel = range / Specs.TorpedoSpeed, RunDepth = runDepth,
            };
            Projectiles.Add(p);
            u.NoiseTimer = 15f; // transient: opening tube doors and the launch are loud
            Emit(new GameEvent(EventKind.Launch, pos, u.Id, p.Id, 0, (byte)WeaponKind.HeavyTorpedo));
            return true;
        }

        private void TryFlare(Unit u)
        {
            if (u.Domain != Domain.Air || u.FlareCooldown > 0 || u.Flares <= 0) return;
            u.Flares--;
            u.FlareCooldown = Specs.FlareCooldown;
            int firstFlare = 0;
            for (int i = 0; i < 3; i++)
            {
                float side = (i - 1) * 25f;
                var f = new Projectile
                {
                    Id = NextId(), Kind = ProjectileKind.Flare, Team = u.Team, OwnerId = u.Id,
                    Pos = u.Pos - u.Forward * 8f,
                    Vel = u.Velocity * 0.4f + MathX.Right(u.Heading) * side + new Vec3(0, -15f, 0),
                    Fuel = 4.5f,
                };
                Projectiles.Add(f);
                if (firstFlare == 0) firstFlare = f.Id;
            }
            Emit(new GameEvent(EventKind.FlareRelease, u.Pos, u.Id));

            foreach (var m in Projectiles)
            {
                if (!m.Alive || m.TargetId != u.Id) continue;
                if (m.Kind != ProjectileKind.AirToAir && m.Kind != ProjectileKind.SurfaceToAir) continue;
                if (Vec3.Distance(m.Pos, u.Pos) > 4500f) continue;
                if (Rng.Chance(Specs.FlareDecoyChance)) m.DecoyId = firstFlare;
            }
        }

        /// <summary>Automatic ship self-defence: SAMs against aircraft and CIWS against missiles.</summary>
        private void AutoDefence(Unit u, float dt)
        {
            if (u.Domain != Domain.Surface) return;
            var s = u.Spec;

            if (s.SamRange > 0 && u.SamCooldown <= 0)
            {
                var sam = u.FindWeapon(WeaponKind.SurfaceToAir);
                if (sam != null && sam.Ammo != 0)
                {
                    Unit best = null;
                    float bestD = s.SamRange;
                    foreach (var t in Units)
                    {
                        if (!t.Alive || t.Team == u.Team || t.Domain != Domain.Air || !IsVisibleTo(t, u.Team)) continue;
                        if (t.Pos.y < 25f) continue; // sea-skimming aircraft slip under the fire-control radar
                        float d = Vec3.Distance(u.Pos, t.Pos);
                        if (d >= bestD || CountMissilesOn(t.Id) >= 2) continue;
                        bestD = d; best = t;
                    }
                    if (best != null)
                    {
                        var p = new Projectile
                        {
                            Id = NextId(), Kind = ProjectileKind.SurfaceToAir, Team = u.Team, OwnerId = u.Id, TargetId = best.Id,
                            Pos = u.Pos + new Vec3(0, 10f, 0), Vel = new Vec3(0, 120f, 0), Fuel = Specs.SamFuel, Acquired = true,
                        };
                        Projectiles.Add(p);
                        if (sam.Ammo > 0) sam.Ammo--;
                        u.SamCooldown = s.SamInterval;
                        Emit(new GameEvent(EventKind.Launch, p.Pos, u.Id, p.Id, 0, (byte)WeaponKind.SurfaceToAir));
                        Emit(new GameEvent(EventKind.MissileWarning, best.Pos, p.Id, best.Id, 0, (byte)ProjectileKind.SurfaceToAir));
                    }
                }
            }

            if (s.CiwsRange > 0)
            {
                bool engaged = false;
                foreach (var m in Projectiles)
                {
                    if (!m.Alive || m.Team == u.Team || m.Kind != ProjectileKind.AntiShipMissile) continue;
                    if (m.Age < 2f) continue;
                    float d = Vec3.Distance(m.Pos, u.Pos);
                    if (d > s.CiwsRange || d < 60f) continue;
                    // Only fire at missiles that are actually closing on us.
                    if (Vec3.Dot(m.Vel, u.Pos - m.Pos) <= 0) continue;
                    engaged = true;
                    float pKill = 1f - MathF.Pow(1f - s.CiwsKillPerSecond * MathX.Clamp01(u.HpFraction + 0.3f), dt);
                    if (Rng.Chance(pKill))
                    {
                        m.Alive = false;
                        Emit(new GameEvent(EventKind.Intercept, m.Pos, u.Id, m.Id));
                    }
                    break; // one mount, one target at a time
                }
                if (engaged && u.CiwsTimer <= 0)
                {
                    u.CiwsTimer = 0.3f;
                    Emit(new GameEvent(EventKind.CiwsBurst, u.Pos + new Vec3(0, 14f, 0), u.Id));
                }
            }
        }

        private int CountMissilesOn(int targetId)
        {
            int n = 0;
            foreach (var p in Projectiles)
                if (p.Alive && p.TargetId == targetId && (p.Kind == ProjectileKind.SurfaceToAir || p.Kind == ProjectileKind.AirToAir)) n++;
            return n;
        }
    }
}
