using System;

namespace Eclipse.Core
{
    public sealed partial class World
    {
        private void UpdateProjectiles(float dt)
        {
            // Iterate by index: projectiles can spawn projectiles (ASW rocket -> torpedo).
            for (int i = 0; i < Projectiles.Count; i++)
            {
                var p = Projectiles[i];
                if (!p.Alive) continue;
                p.Age += dt;
                p.Fuel -= dt;
                switch (p.Kind)
                {
                    case ProjectileKind.Shell: UpdateShell(p, dt); break;
                    case ProjectileKind.AntiShipMissile: UpdateAntiShip(p, dt); break;
                    case ProjectileKind.SurfaceToAir:
                    case ProjectileKind.AirToAir: UpdateAirMissile(p, dt); break;
                    case ProjectileKind.HeavyTorpedo:
                    case ProjectileKind.LightTorpedo: UpdateTorpedo(p, dt); break;
                    case ProjectileKind.AswRocket: UpdateAswRocket(p, dt); break;
                    case ProjectileKind.Flare:
                        p.Vel = p.Vel * (1f - 0.8f * dt) + new Vec3(0, -4f * dt, 0);
                        p.Pos += p.Vel * dt;
                        if (p.Fuel <= 0 || p.Pos.y < 0) p.Alive = false;
                        break;
                }
            }
            Projectiles.RemoveAll(p => !p.Alive);
        }

        /// <summary>Point inside a unit's hull box, with margin in metres.</summary>
        public static bool HullContains(Unit t, Vec3 point, float margin)
        {
            Vec3 l = MathX.ToLocal(point, t.Pos, t.Heading);
            if (MathF.Abs(l.x) > t.Spec.Beam * 0.5f + margin) return false;
            if (MathF.Abs(l.z) > t.Spec.Length * 0.5f + margin) return false;
            if (t.Kind == UnitKind.Submarine) return MathF.Abs(l.y) < t.Spec.Beam * 0.6f + margin;
            if (t.Domain == Domain.Air) return MathF.Abs(l.y) < t.Spec.Height + margin;
            return l.y > -t.Spec.Draft - margin && l.y < t.Spec.Height + margin;
        }

        private static float SegmentPointDistance(Vec3 a, Vec3 b, Vec3 p)
        {
            Vec3 ab = b - a;
            float len2 = ab.LengthSq;
            float t = len2 > 1e-6f ? MathX.Clamp01(Vec3.Dot(p - a, ab) / len2) : 0f;
            return Vec3.Distance(a + ab * t, p);
        }

        /// <summary>Rotate unit vector cur toward desired by at most maxAngle radians.</summary>
        public static Vec3 RotateToward(Vec3 cur, Vec3 desired, float maxAngle)
        {
            cur = cur.Normalized;
            desired = desired.Normalized;
            float dot = MathX.Clamp(Vec3.Dot(cur, desired), -1f, 1f);
            float theta = MathF.Acos(dot);
            if (theta <= maxAngle || theta < 1e-5f) return desired;
            if (theta > MathX.Pi - 1e-3f)
            {
                // Opposite: turn about the vertical axis.
                desired = Vec3.Cross(Vec3.Up, cur).Normalized;
                theta = MathX.Pi * 0.5f;
            }
            float t = maxAngle / theta;
            float s = MathF.Sin(theta);
            return (cur * (MathF.Sin((1f - t) * theta) / s) + desired * (MathF.Sin(t * theta) / s)).Normalized;
        }

        private void UpdateShell(Projectile p, float dt)
        {
            Vec3 prev = p.Pos;
            p.Vel.y -= MathX.Gravity * dt;
            p.Pos += p.Vel * dt;
            Vec3 mid = Vec3.Lerp(prev, p.Pos, 0.5f);

            foreach (var t in Units)
            {
                if (!t.Alive || t.Team == p.Team || t.Domain == Domain.Air) continue;
                if (t.Kind == UnitKind.Submarine && t.Pos.y < Specs.SurfacedDepth) continue;
                if (HullContains(t, p.Pos, 1f) || HullContains(t, mid, 1f))
                {
                    p.Alive = false;
                    float dmg = Specs.ShellDamage * Rng.Range(0.8f, 1.25f);
                    ApplyDamage(t, dmg, p.OwnerId, p.Pos);
                    Emit(new GameEvent(EventKind.Explosion, p.Pos, p.OwnerId, t.Id, 0.25f));
                    return;
                }
            }

            if (p.Pos.y <= 0f)
            {
                p.Alive = false;
                Vec3 at = new Vec3(p.Pos.x, 0, p.Pos.z);
                Emit(new GameEvent(EventKind.Splash, at, p.OwnerId, 0, 1f));
                // Near misses still hurt: splinters and underwater shock.
                foreach (var t in Units)
                {
                    if (!t.Alive || t.Team == p.Team || t.Domain == Domain.Air) continue;
                    if (t.Kind == UnitKind.Submarine && t.Pos.y < Specs.SurfacedDepth) continue;
                    if (HullContains(t, at, Specs.ShellSplashRadius))
                    {
                        ApplyDamage(t, Specs.ShellDamage * 0.3f, p.OwnerId, at);
                        break;
                    }
                }
                return;
            }
            if (p.Fuel <= 0) p.Alive = false;
        }

        private void UpdateAntiShip(Projectile p, float dt)
        {
            var target = GetUnit(p.TargetId);
            if (target != null && !target.Alive) target = null;
            float speed = p.Vel.Length;
            speed = MathX.Approach(speed, Specs.AshmSpeed, 120f * dt);

            Vec3 dir = p.Vel.Normalized;
            bool boost = p.Age < 1.6f && p.Vel.y > 20f; // vertical launch climb-out
            if (!boost)
            {
                Vec3 flatDir;
                float dist2D;
                if (target != null)
                {
                    float tti = Vec3.Distance2D(p.Pos, target.Pos) / MathF.Max(speed, 50f);
                    Vec3 lead = target.Pos + target.Velocity * tti;
                    Vec3 flat = (lead - p.Pos).Flat;
                    dist2D = flat.Length;
                    flatDir = flat.Normalized;
                }
                else
                {
                    flatDir = p.Vel.Flat.Normalized;
                    dist2D = 99999f;
                }
                float alt = dist2D < 2500f ? 4f : Specs.AshmCruiseAlt;
                float climb = MathX.Clamp((alt - p.Pos.y) / 250f, -0.6f, 0.6f);
                Vec3 desired = (flatDir + new Vec3(0, climb, 0)).Normalized;
                float rate = p.Age < 4f ? 1.4f : Specs.AshmTurnRate;
                dir = RotateToward(dir, desired, rate * dt);
            }
            Vec3 prev = p.Pos;
            p.Vel = dir * speed;
            p.Pos += p.Vel * dt;

            foreach (var t in Units)
            {
                if (!t.Alive || t.Team == p.Team || t.Domain == Domain.Air) continue;
                if (t.Kind == UnitKind.Submarine && t.Pos.y < Specs.SurfacedDepth) continue;
                if (HullContains(t, p.Pos, 4f) || HullContains(t, Vec3.Lerp(prev, p.Pos, 0.5f), 4f))
                {
                    p.Alive = false;
                    ApplyDamage(t, Specs.AshmDamage * Rng.Range(0.9f, 1.1f), p.OwnerId, p.Pos);
                    Emit(new GameEvent(EventKind.Explosion, p.Pos, p.OwnerId, t.Id, 1.2f));
                    return;
                }
            }

            if (p.Age > 2.5f && p.Pos.y < 0f)
            {
                p.Alive = false;
                Emit(new GameEvent(EventKind.Splash, new Vec3(p.Pos.x, 0, p.Pos.z), p.OwnerId, 0, 1.5f));
            }
            else if (p.Fuel <= 0)
            {
                p.Alive = false;
                Emit(new GameEvent(EventKind.Splash, new Vec3(p.Pos.x, 0, p.Pos.z), p.OwnerId, 0, 1.2f));
            }
        }

        private void UpdateAirMissile(Projectile p, float dt)
        {
            bool isSam = p.Kind == ProjectileKind.SurfaceToAir;
            float topSpeed = isSam ? Specs.SamSpeed : Specs.AamSpeed;
            float turn = isSam ? Specs.SamTurnRate : Specs.AamTurnRate;
            float prox = isSam ? Specs.SamProximity : Specs.AamProximity;
            float damage = isSam ? Specs.SamDamage : Specs.AamDamage;

            float speed = MathX.Approach(p.Vel.Length, topSpeed, 350f * dt);
            Vec3 dir = p.Vel.Normalized;

            var decoy = GetProjectile(p.DecoyId);
            var target = GetUnit(p.TargetId);
            if (target != null && !target.Alive) { target = null; p.TargetId = 0; }

            Vec3 aimPos = default;
            bool hasAim = false;
            Vec3 aimVel = Vec3.Zero;
            if (decoy != null && decoy.Alive) { aimPos = decoy.Pos; aimVel = decoy.Vel; hasAim = true; }
            else if (p.DecoyId != 0) { p.TargetId = 0; target = null; } // chased a flare that burnt out
            else if (target != null) { aimPos = target.Pos; aimVel = target.Velocity; hasAim = true; }

            bool boost = isSam && p.Age < 0.8f;
            if (hasAim && !boost)
            {
                float d = Vec3.Distance(p.Pos, aimPos);
                Vec3 lead = aimPos + aimVel * (d / MathF.Max(speed, 100f)) * 0.85f;
                Vec3 to = lead - p.Pos;
                if (Vec3.Dot(to, dir) < 0 && d > 300f)
                {
                    // Overshot: seeker can't look backwards.
                    p.TargetId = 0; p.DecoyId = 0;
                }
                else
                {
                    // Energy bleed in hard turns.
                    float angle = MathF.Acos(MathX.Clamp(Vec3.Dot(to.Normalized, dir), -1f, 1f));
                    speed -= MathX.Clamp01(angle / 0.5f) * 90f * dt;
                    dir = RotateToward(dir, to, turn * dt);
                }
            }

            Vec3 prev = p.Pos;
            p.Vel = dir * speed;
            p.Pos += p.Vel * dt;

            if (hasAim)
            {
                float miss = SegmentPointDistance(prev, p.Pos, aimPos);
                if (miss < prox)
                {
                    p.Alive = false;
                    if (decoy == null && target != null)
                    {
                        // Fragmentation: closer bursts do more.
                        float k = 1f - 0.5f * (miss / prox);
                        ApplyDamage(target, damage * k * Rng.Range(0.9f, 1.15f), p.OwnerId, p.Pos);
                    }
                    Emit(new GameEvent(EventKind.Explosion, p.Pos, p.OwnerId, target?.Id ?? 0, 0.35f));
                    return;
                }
            }

            if (p.Pos.y < 0f)
            {
                p.Alive = false;
                Emit(new GameEvent(EventKind.Splash, new Vec3(p.Pos.x, 0, p.Pos.z), p.OwnerId, 0, 0.8f));
            }
            else if (p.Fuel <= 0)
            {
                p.Alive = false;
                Emit(new GameEvent(EventKind.Explosion, p.Pos, p.OwnerId, 0, 0.2f));
            }
        }

        private void UpdateTorpedo(Projectile p, float dt)
        {
            bool light = p.Kind == ProjectileKind.LightTorpedo;
            float speed = light ? Specs.LightTorpedoSpeed : Specs.TorpedoSpeed;
            float turn = light ? 0.6f : Specs.TorpedoTurnRate;
            float seeker = light ? Specs.LightTorpedoSeekerRange : Specs.TorpedoSeekerRange;
            float arm = light ? 40f : Specs.TorpedoArmDistance;

            float heading = MathX.HeadingOf(p.Vel);
            var target = GetUnit(p.TargetId);
            if (target != null && (!target.Alive || (target.Domain == Domain.Air))) target = null;

            if (p.Acquired && (target == null || Vec3.Distance(p.Pos, target.Pos) > seeker * 1.8f))
            {
                p.Acquired = false;
                p.TargetId = 0;
                target = null;
            }

            if (!p.Acquired && p.Travelled > arm)
            {
                Unit best = null;
                float bestD = seeker;
                foreach (var t in Units)
                {
                    if (!t.Alive || t.Team == p.Team || t.Domain == Domain.Air) continue;
                    if (light && t.Kind != UnitKind.Submarine) continue;
                    float d = Vec3.Distance(p.Pos, t.Pos);
                    if (d >= bestD) continue;
                    float bearing = MathX.WrapAngle(MathX.HeadingOf((t.Pos - p.Pos).Flat) - heading);
                    if (MathF.Abs(bearing) > Specs.TorpedoSeekerCone) continue;
                    best = t; bestD = d;
                }
                if (best != null)
                {
                    p.Acquired = true;
                    p.TargetId = best.Id;
                    target = best;
                    Emit(new GameEvent(EventKind.TorpedoWarning, p.Pos, p.Id, best.Id, 0, (byte)p.Kind));
                }
            }

            if (p.Acquired && target != null)
            {
                float tti = Vec3.Distance2D(p.Pos, target.Pos) / speed;
                Vec3 lead = target.Pos + target.Velocity * MathF.Min(tti, 20f) * 0.7f;
                float want = MathX.HeadingOf((lead - p.Pos).Flat);
                heading += MathX.Clamp(MathX.WrapAngle(want - heading), -turn * dt, turn * dt);
                p.RunDepth = target.Domain == Domain.Surface ? -4f : target.Pos.y;
            }
            else if (p.AimPoint.LengthSq > 0)
            {
                // Pre-set gyro course toward the aim point, then straight.
                Vec3 to = (p.AimPoint - p.Pos).Flat;
                if (to.Length > 200f && p.Travelled < 200f)
                {
                    float want = MathX.HeadingOf(to);
                    heading += MathX.Clamp(MathX.WrapAngle(want - heading), -turn * dt, turn * dt);
                }
            }

            Vec3 prev = p.Pos;
            p.Vel = MathX.Forward(heading) * speed;
            p.Pos += p.Vel * dt;
            p.Pos.y = MathX.Approach(p.Pos.y, MathX.Clamp(p.RunDepth, -300f, -3f), 3f * dt);
            p.Travelled += speed * dt;

            foreach (var t in Units)
            {
                if (!t.Alive || t.Team == p.Team || t.Domain == Domain.Air) continue;
                if (light && t.Kind != UnitKind.Submarine) continue;
                if (HullContains(t, p.Pos, 3f) || HullContains(t, Vec3.Lerp(prev, p.Pos, 0.5f), 3f))
                {
                    p.Alive = false;
                    float dmg = light ? Specs.LightTorpedoDamage
                        : (t.Kind == UnitKind.Submarine ? Specs.TorpedoDamageSub : Specs.TorpedoDamageShip);
                    ApplyDamage(t, dmg * Rng.Range(0.9f, 1.1f), p.OwnerId, p.Pos);
                    Emit(new GameEvent(EventKind.Explosion, new Vec3(p.Pos.x, MathF.Max(p.Pos.y, -2f), p.Pos.z), p.OwnerId, t.Id, 1.8f, 1));
                    Emit(new GameEvent(EventKind.Splash, new Vec3(p.Pos.x, 0, p.Pos.z), p.OwnerId, t.Id, 3f));
                    return;
                }
            }

            if (p.Fuel <= 0) p.Alive = false;
        }

        private void UpdateAswRocket(Projectile p, float dt)
        {
            p.Vel.y -= MathX.Gravity * dt;
            p.Pos += p.Vel * dt;
            if (p.Pos.y > 0f && p.Fuel > 0) return;

            p.Alive = false;
            Vec3 entry = new Vec3(p.Pos.x, -6f, p.Pos.z);
            Emit(new GameEvent(EventKind.Splash, new Vec3(p.Pos.x, 0, p.Pos.z), p.OwnerId, 0, 0.7f));

            var target = GetUnit(p.TargetId);
            float heading = target != null ? MathX.HeadingOf((target.Pos - entry).Flat) : MathX.HeadingOf(p.Vel);
            var torp = new Projectile
            {
                Id = NextId(), Kind = ProjectileKind.LightTorpedo, Team = p.Team, OwnerId = p.OwnerId,
                Pos = entry, Vel = MathX.Forward(heading) * Specs.LightTorpedoSpeed,
                Fuel = Specs.LightTorpedoFuel, RunDepth = target != null ? target.Pos.y : -60f,
            };
            Projectiles.Add(torp);
        }
    }
}
