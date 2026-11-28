using System;

namespace Eclipse.Core
{
    public sealed partial class World
    {
        /// <summary>Always seen within this range (visual / close-in sensors).</summary>
        public const float CloseRange = 450f;

        /// <summary>
        /// Recomputes which team detects which unit. Detection is shared team-wide (data link).
        ///  - Aircraft and surface ships: radar.
        ///  - Submarines shallower than periscope depth: radar at short range (mast / periscope).
        ///  - Deep submarines: passive sonar only, range scales with the target's noise.
        /// </summary>
        private void UpdateSensors()
        {
            foreach (var u in Units)
            {
                u.VisibleMask = (byte)(1 << (int)u.Team);
                if (!u.Alive) { u.VisibleMask = 0b11; continue; } // wrecks are public knowledge
                Team enemy = Other(u.Team);
                foreach (var o in Units)
                {
                    if (!o.Alive || o.Team != enemy) continue;
                    if (CanDetect(o, u))
                    {
                        u.VisibleMask |= (byte)(1 << (int)enemy);
                        break;
                    }
                }
            }

            foreach (var p in Projectiles)
            {
                p.VisibleMask = (byte)(1 << (int)p.Team);
                if (p.Kind != ProjectileKind.HeavyTorpedo && p.Kind != ProjectileKind.LightTorpedo)
                {
                    p.VisibleMask = 0b11;
                    continue;
                }
                // Torpedoes are loud: any enemy hull-mounted sonar hears them inside 3 km.
                foreach (var o in Units)
                {
                    if (!o.Alive || o.Team == p.Team || o.Domain == Domain.Air) continue;
                    if (Vec3.Distance(o.Pos, p.Pos) < 3000f) { p.VisibleMask = 0b11; break; }
                }
            }
        }

        public static float NoiseLevel(Unit target)
        {
            float speedFrac = MathX.Clamp01(MathF.Abs(target.Speed) / target.Spec.MaxSpeed);
            float noise = 0.3f + 0.7f * MathF.Pow(speedFrac, 1.5f);
            if (target.NoiseTimer > 0) noise += 0.6f;
            if (target.Pos.y < -120f) noise *= 0.8f; // below the layer
            return noise;
        }

        public static bool CanDetect(Unit observer, Unit target)
        {
            float d = Vec3.Distance(observer.Pos, target.Pos);
            if (d < CloseRange && (target.Domain != Domain.Subsurface || target.Pos.y > -60f || observer.Domain != Domain.Air)) return true;

            bool observerSubmerged = observer.Kind == UnitKind.Submarine && observer.Pos.y < Specs.PeriscopeDepth;
            bool observerHasRadar = !observerSubmerged;

            switch (target.Domain)
            {
                case Domain.Air:
                {
                    if (!observerHasRadar) return false;
                    float range = observer.Spec.RadarRange;
                    if (observer.Kind == UnitKind.Submarine) range = MathF.Min(range, 9000f);
                    if (observer.Domain == Domain.Surface && target.Pos.y < 60f) range = MathF.Min(range, 9000f); // radar horizon
                    return d < range;
                }
                case Domain.Surface:
                {
                    if (observerHasRadar && d < observer.Spec.RadarRange) return true;
                    // Submerged boats hear surface ships a long way off.
                    if (observerSubmerged) return d < 9000f * (0.45f + 0.55f * NoiseLevel(target));
                    return false;
                }
                default: // Subsurface
                {
                    if (target.Pos.y > Specs.SurfacedDepth)
                        return observerHasRadar && d < observer.Spec.RadarRange * 0.6f;
                    if (target.Pos.y > Specs.PeriscopeDepth && observerHasRadar)
                    {
                        float mast = observer.Domain == Domain.Air ? 7000f : 4500f;
                        if (d < mast) return true;
                    }
                    if (observer.Domain == Domain.Air) return false; // no sonobuoys in the prototype
                    // Launch transient: the first seconds after a torpedo shot give away the boat.
                    if (target.NoiseTimer > 11f && d < 6500f) return true;
                    if (observer.Spec.SonarRange <= 0) return false;
                    float own = MathX.Clamp01(MathF.Abs(observer.Speed) / observer.Spec.MaxSpeed);
                    float selfNoise = 1f - 0.55f * own * own; // flow noise deafens a fast hunter
                    return d < observer.Spec.SonarRange * NoiseLevel(target) * selfNoise;
                }
            }
        }
    }
}
