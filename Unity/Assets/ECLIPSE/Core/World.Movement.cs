using System;

namespace Eclipse.Core
{
    public sealed partial class World
    {
        private void Move(Unit u, ControlInput input, float dt)
        {
            switch (u.Domain)
            {
                case Domain.Air: MoveAircraft(u, input, dt); break;
                default: MoveVessel(u, input, dt); break;
            }
            u.Velocity = MathX.Forward(u.Heading, u.Domain == Domain.Air ? u.Pitch : 0f) * u.Speed;
            if (u.Domain != Domain.Air) u.Velocity.y = 0;

            // Hard wall well beyond the soft boundary so nothing escapes the simulation.
            float wall = Specs.MapHalfSize * 1.25f;
            u.Pos.x = MathX.Clamp(u.Pos.x, -wall, wall);
            u.Pos.z = MathX.Clamp(u.Pos.z, -wall, wall);
        }

        /// <summary>Ships and submarines: engine order + rudder with realistic lag.</summary>
        private static void MoveVessel(Unit u, ControlInput input, float dt)
        {
            var s = u.Spec;

            // Engine telegraph: the plant answers an order over a few seconds.
            u.Throttle = MathX.Approach(u.Throttle, MathX.Clamp(input.Throttle, -1f, 1f), 0.45f * dt);

            // Battle damage reduces top speed (flooding / machinery hits).
            float damageFactor = 0.55f + 0.45f * MathX.Clamp01(u.HpFraction * 1.6f);
            float target = u.Throttle >= 0 ? u.Throttle * s.MaxSpeed * damageFactor : u.Throttle * s.ReverseSpeed;
            float accel = s.Accel * (MathF.Sign(target - u.Speed) != MathF.Sign(u.Speed) ? 1.3f : 1f);
            u.Speed = MathX.Approach(u.Speed, target, accel * dt);

            // Rudder swings at ~0.6 of full travel per second.
            u.Rudder = MathX.Approach(u.Rudder, MathX.Clamp(input.Rudder, -1f, 1f), 0.6f * dt);

            // A rudder only bites with water flowing over it; astern the effect reverses.
            float flow = MathX.Clamp(u.Speed / (0.35f * s.MaxSpeed), -0.6f, 1f);
            float turn = u.Rudder * s.TurnRate * flow;
            u.Heading = MathX.WrapAngle(u.Heading + turn * dt);

            // Cosmetic heel (outward in a turn) shared with clients through snapshots.
            float heel = -u.Rudder * MathF.Abs(flow) * (u.Kind == UnitKind.Submarine ? 6f : 4f) * MathX.Deg2Rad;
            u.Roll = MathX.Approach(u.Roll, heel, 0.05f * dt);

            u.Pos += MathX.Forward(u.Heading) * u.Speed * dt;

            if (u.Kind == UnitKind.Submarine)
            {
                u.OrderedDepth = MathX.Clamp(input.OrderedDepth, s.MaxDepth, 0f);
                // Planes are more effective with way on; a stopped boat still trims slowly.
                float planeEff = 0.35f + 0.65f * MathX.Clamp01(MathF.Abs(u.Speed) / (0.5f * s.MaxSpeed));
                float rate = s.DepthRate * planeEff;
                float before = u.Pos.y;
                u.Pos.y = MathX.Approach(u.Pos.y, u.OrderedDepth, rate * dt);
                float vz = (u.Pos.y - before) / dt;
                u.Pitch = MathX.Approach(u.Pitch, MathX.Clamp(vz / 4f, -1f, 1f) * 10f * MathX.Deg2Rad, 0.1f * dt);
            }
            else
            {
                u.Pos.y = 0;
                u.Pitch = 0;
            }
        }

        /// <summary>Arcade bank-to-turn flight model.</summary>
        private void MoveAircraft(Unit u, ControlInput input, float dt)
        {
            var s = u.Spec;
            float pitchIn = MathX.Clamp(input.Pitch, -1f, 1f);
            float rollIn = MathX.Clamp(input.Roll, -1f, 1f);
            bool manual = MathF.Abs(pitchIn) > 0.05f || MathF.Abs(rollIn) > 0.05f;

            if (input.SteerToAim && !manual)
            {
                Aero.SteerToward(u, input.AimDir, out pitchIn, out rollIn);
            }

            u.Throttle = MathX.Approach(u.Throttle, MathX.Clamp01(input.Throttle), 0.6f * dt);
            float targetSpeed = s.MinSpeed + (s.MaxSpeed - s.MinSpeed) * u.Throttle;
            u.Speed = MathX.Approach(u.Speed, targetSpeed, s.Accel * dt);
            // Trading speed for height and back.
            u.Speed -= MathX.Gravity * MathF.Sin(u.Pitch) * 0.55f * dt;
            u.Speed = MathX.Clamp(u.Speed, s.MinSpeed * 0.85f, s.MaxSpeed * 1.15f);

            const float rollRate = 2.4f, pitchRate = 0.8f, maxRoll = 85f * MathX.Deg2Rad, maxPitch = 80f * MathX.Deg2Rad;
            if (MathF.Abs(rollIn) > 0.02f) u.Roll += rollIn * rollRate * dt;
            else if (!input.SteerToAim) u.Roll = MathX.Approach(u.Roll, 0f, 0.9f * dt); // auto-level assist
            u.Roll = MathX.Clamp(u.Roll, -maxRoll, maxRoll);

            float cr = MathF.Cos(u.Roll), sr = MathF.Sin(u.Roll);
            u.Pitch += pitchIn * pitchRate * cr * dt;
            u.Pitch -= (1f - MathF.Abs(cr)) * 0.06f * dt; // lift loss when banked
            u.Pitch = MathX.Clamp(u.Pitch, -maxPitch, maxPitch);

            float turnBoost = 0.55f + 0.45f * MathF.Max(0f, pitchIn);
            u.Heading = MathX.WrapAngle(u.Heading + sr * s.TurnRate * turnBoost * dt);

            u.Pos += MathX.Forward(u.Heading, u.Pitch) * u.Speed * dt;
            if (u.Pos.y > 7000f) { u.Pos.y = 7000f; u.Pitch = MathF.Min(u.Pitch, 0f); }

            if (u.Pos.y < 2f)
            {
                u.Pos.y = 0f;
                Emit(new GameEvent(EventKind.Splash, u.Pos, u.Id, 0, 2f));
                ApplyDamage(u, u.Hp + 1f, u.KilledBy != 0 ? u.KilledBy : 0, u.Pos);
            }
        }
    }

    /// <summary>Flight helpers shared by mouse/touch steering and the AI pilots.</summary>
    public static class Aero
    {
        /// <summary>Compute pitch/roll stick inputs that turn the aircraft toward a world direction.</summary>
        public static void SteerToward(Unit u, Vec3 desiredDir, out float pitchIn, out float rollIn)
        {
            Vec3 d = desiredDir.Normalized;
            float hd = MathX.HeadingOf(d);
            float pd = MathF.Asin(MathX.Clamp(d.y, -1f, 1f));
            pd = MathX.Clamp(pd, -60f * MathX.Deg2Rad, 70f * MathX.Deg2Rad);

            // Sea-collision avoidance: the lower we are, the more climb we insist on.
            float alt = u.Pos.y;
            if (alt < 400f)
            {
                float minPitch = MathX.Lerp(0.25f, -0.35f, MathX.Clamp01(alt / 400f));
                // Look ahead: when descending fast, pull earlier.
                float sink = -MathF.Sin(u.Pitch) * u.Speed;
                if (sink > 0 && alt / MathF.Max(sink, 1f) < 6f) minPitch = MathF.Max(minPitch, 0.2f);
                pd = MathF.Max(pd, minPitch);
            }

            float dh = MathX.WrapAngle(hd - u.Heading);
            float desiredRoll = MathX.Clamp(dh * 2.4f, -1.25f, 1.25f);
            if (MathF.Abs(pd - u.Pitch) > 0.6f && MathF.Abs(dh) < 0.3f) desiredRoll *= 0.3f;
            rollIn = MathX.Clamp((desiredRoll - u.Roll) * 3f, -1f, 1f);

            float cr = MathF.Max(MathF.Cos(u.Roll), 0.35f);
            float pitchErr = (pd - u.Pitch) * 3.2f / cr;
            float turnPull = MathX.Clamp01(MathF.Abs(dh) * 1.5f) * 0.6f * (MathF.Cos(u.Roll) > 0.3f ? 1f : 0f);
            pitchIn = MathX.Clamp(pitchErr + turnPull, -1f, 1f);
        }
    }
}
