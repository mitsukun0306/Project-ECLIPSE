using System;
using System.Collections.Generic;

namespace Eclipse.Core
{
    public enum MatchPhase : byte { Running = 0, Ended = 1 }

    /// <summary>
    /// Authoritative simulation of one battle. Deterministic for a given seed and input stream.
    /// Step() must be called at Specs.TickRate. The same class runs inside the offline client
    /// and inside the dedicated server.
    /// </summary>
    public sealed partial class World
    {
        public readonly List<Unit> Units = new List<Unit>();
        public readonly List<Projectile> Projectiles = new List<Projectile>();
        /// <summary>Events produced since the last DrainEvents().</summary>
        public readonly List<GameEvent> Events = new List<GameEvent>();

        public readonly Rng Rng;
        public uint Tick { get; private set; }
        public float Time { get; private set; }
        public MatchPhase Phase { get; private set; } = MatchPhase.Running;
        /// <summary>0 = Blue, 1 = Red, 2 = draw, 255 = undecided.</summary>
        public byte Winner { get; private set; } = 255;
        public float TimeLimit = Specs.MatchTimeLimit;

        private int _nextId = 1;
        private readonly Dictionary<int, Unit> _unitById = new Dictionary<int, Unit>();

        public World(uint seed)
        {
            Rng = new Rng(seed);
        }

        public int NextId() => _nextId++;

        public Unit AddUnit(UnitKind kind, Team team, string name, Vec3 pos, float heading)
        {
            var u = new Unit(NextId(), kind, team, name) { Pos = pos, Heading = heading };
            if (kind == UnitKind.Fighter)
            {
                u.Speed = (u.Spec.MinSpeed + u.Spec.MaxSpeed) * 0.5f;
                u.Throttle = 0.6f;
                u.Input.Throttle = 0.6f;
            }
            if (kind == UnitKind.Submarine) u.OrderedDepth = pos.y;
            u.Input.OrderedDepth = pos.y;
            u.Input.AimDir = MathX.Forward(heading);
            u.Input.AimPoint = pos + MathX.Forward(heading) * 3000f;
            Units.Add(u);
            _unitById[u.Id] = u;
            return u;
        }

        public Unit GetUnit(int id) => id != 0 && _unitById.TryGetValue(id, out var u) ? u : null;

        public Projectile GetProjectile(int id)
        {
            if (id == 0) return null;
            foreach (var p in Projectiles) if (p.Id == id) return p;
            return null;
        }

        public void Emit(GameEvent e) => Events.Add(e);

        public List<GameEvent> DrainEvents()
        {
            var copy = new List<GameEvent>(Events);
            Events.Clear();
            return copy;
        }

        public float RemainingTime => MathF.Max(0f, TimeLimit - Time);

        public void Step()
        {
            const float dt = Specs.TickDt;
            Tick++;
            Time += dt;

            foreach (var u in Units)
            {
                if (u.Alive)
                {
                    Move(u, u.Input, dt);
                    UpdateTimers(u, dt);
                    if (Phase == MatchPhase.Running)
                    {
                        HandleWeapons(u, u.Input, dt);
                        AutoDefence(u, dt);
                    }
                }
                else
                {
                    UpdateWreck(u, dt);
                }
            }

            SeparateShips();
            UpdateProjectiles(dt);
            if (Tick % 3 == 0) UpdateSensors();
            CheckVictory();
        }

        private void UpdateTimers(Unit u, float dt)
        {
            foreach (var w in u.Weapons) if (w.Cooldown > 0) w.Cooldown -= dt;
            if (u.NoiseTimer > 0) u.NoiseTimer -= dt;
            if (u.FlareCooldown > 0) u.FlareCooldown -= dt;
            if (u.SamCooldown > 0) u.SamCooldown -= dt;
            if (u.CiwsTimer > 0) u.CiwsTimer -= dt;

            // Fires on badly damaged ships slowly eat hit points until they burn out.
            if (u.FireTimer > 0)
            {
                u.FireTimer -= dt;
                ApplyDamage(u, 2.5f * dt, u.KilledBy, u.Pos, false);
            }

            bool outside = MathF.Abs(u.Pos.x) > Specs.MapHalfSize || MathF.Abs(u.Pos.z) > Specs.MapHalfSize;
            u.BoundaryTimer = outside ? u.BoundaryTimer + dt : 0f;
            if (u.BoundaryTimer > 20f) ApplyDamage(u, u.Spec.MaxHp * 0.05f * dt, 0, u.Pos, false);
        }

        private void UpdateWreck(Unit u, float dt)
        {
            u.DeadTime += dt;
            u.Speed *= 1f - 0.4f * dt;
            u.Velocity = MathX.Forward(u.Heading, u.Domain == Domain.Air ? u.Pitch : 0f) * u.Speed;

            if (u.Domain == Domain.Air)
            {
                if (u.Pos.y > 0)
                {
                    u.Pitch = MathX.Approach(u.Pitch, -1.2f, 0.6f * dt);
                    u.Roll += 2.5f * dt;
                    u.Pos += MathX.Forward(u.Heading, u.Pitch) * MathF.Max(u.Speed, 60f) * dt;
                    if (u.Pos.y <= 0)
                    {
                        u.Pos.y = 0;
                        Emit(new GameEvent(EventKind.Splash, u.Pos, u.Id, 0, 2f));
                        Emit(new GameEvent(EventKind.Explosion, u.Pos, u.Id, 0, 0.6f));
                        u.Speed = 0;
                    }
                }
                else
                {
                    u.Pos.y -= 3f * dt;
                }
            }
            else
            {
                // Sinking: settle by the stern while drifting to a stop.
                u.Pos += MathX.Forward(u.Heading) * u.Speed * dt;
                u.Pos.y -= (u.Kind == UnitKind.Submarine ? 2.5f : 1.1f) * dt;
                u.Pitch = MathX.Approach(u.Pitch, 0.35f, 0.02f * dt);
                u.Roll = MathX.Approach(u.Roll, u.Id % 2 == 0 ? 0.5f : -0.5f, 0.025f * dt);
            }
        }

        /// <summary>Apply damage and handle destruction. Returns true if this hit destroyed the unit.</summary>
        public bool ApplyDamage(Unit victim, float amount, int attackerId, Vec3 at, bool emitHit = true)
        {
            if (!victim.Alive || amount <= 0) return false;
            victim.Hp -= amount;
            var attacker = GetUnit(attackerId);
            if (attacker != null && attacker.Team != victim.Team) attacker.DamageDealt += amount;
            if (emitHit) Emit(new GameEvent(EventKind.Hit, at, attackerId, victim.Id, amount));

            if (victim.Domain != Domain.Air && victim.HpFraction < 0.4f && victim.FireTimer <= 0 && emitHit)
            {
                victim.FireTimer = 35f;
                victim.KilledBy = attackerId;
            }

            if (victim.Hp > 0) return false;

            victim.Hp = 0;
            victim.Alive = false;
            victim.KilledBy = attackerId;
            victim.FireTimer = 0;
            if (attacker != null && attacker.Team != victim.Team) attacker.Kills++;
            Emit(new GameEvent(EventKind.Destroyed, victim.Pos, attackerId, victim.Id));
            Emit(new GameEvent(EventKind.Explosion, victim.Pos, victim.Id, 0, victim.Domain == Domain.Air ? 0.8f : 2.5f));
            return true;
        }

        private void SeparateShips()
        {
            // Cheap circle push-out so hulls never overlap (sub-surface boats pass under ships).
            for (int i = 0; i < Units.Count; i++)
            {
                var a = Units[i];
                if (a.Domain == Domain.Air || !a.Alive) continue;
                for (int j = i + 1; j < Units.Count; j++)
                {
                    var b = Units[j];
                    if (b.Domain == Domain.Air || !b.Alive) continue;
                    if (MathF.Abs(a.Pos.y - b.Pos.y) > 15f) continue;
                    float minD = (a.Spec.Length + b.Spec.Length) * 0.3f;
                    Vec3 d = (b.Pos - a.Pos).Flat;
                    float l = d.Length;
                    if (l >= minD || l < 1e-3f) continue;
                    Vec3 push = d / l * ((minD - l) * 0.5f);
                    a.Pos -= push;
                    b.Pos += push;
                    // Scraping hulls hurts a little and kills momentum.
                    a.Speed *= 0.98f;
                    b.Speed *= 0.98f;
                }
            }
        }

        private void CheckVictory()
        {
            if (Phase != MatchPhase.Running) return;
            int blue = 0, red = 0;
            float blueHp = 0, redHp = 0;
            foreach (var u in Units)
            {
                if (!u.Alive) continue;
                if (u.Team == Team.Blue) { blue++; blueHp += u.HpFraction; }
                else { red++; redHp += u.HpFraction; }
            }

            byte winner = 255;
            if (blue == 0 && red == 0) winner = 2;
            else if (blue == 0) winner = (byte)Team.Red;
            else if (red == 0) winner = (byte)Team.Blue;
            else if (Time >= TimeLimit)
                winner = MathF.Abs(blueHp - redHp) < 0.05f ? (byte)2 : (blueHp > redHp ? (byte)Team.Blue : (byte)Team.Red);

            if (winner == 255) return;
            Winner = winner;
            Phase = MatchPhase.Ended;
            Emit(new GameEvent(EventKind.MatchEnd, Vec3.Zero, 0, 0, Time, winner));
        }

        public IEnumerable<Unit> Enemies(Team team)
        {
            foreach (var u in Units) if (u.Alive && u.Team != team) yield return u;
        }

        public bool IsVisibleTo(Unit u, Team team) => u.Team == team || (u.VisibleMask & (1 << (int)team)) != 0;

        public static Team Other(Team t) => t == Team.Blue ? Team.Red : Team.Blue;
    }
}
