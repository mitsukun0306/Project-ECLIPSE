using System;
using System.Collections.Generic;

namespace Eclipse.Core
{
    public sealed class PlayerInfo
    {
        public int Id;
        public string Name = "";
        public Team Team;
        public Role Role;
        public bool Connected = true;
        /// <summary>Unit this player currently commands (0 = spectating).</summary>
        public int UnitId;
        public float ReassignTimer;
    }

    /// <summary>Order of battle for one side.</summary>
    public static class Scenario
    {
        private static readonly string[][] Names =
        {
            new[] { "アルタイル", "ベガ", "デネブ", "シリウス", "ファルコン1", "ファルコン2" },
            new[] { "アンタレス", "リゲル", "ベテルギウス", "カノープス", "ヴァイパー1", "ヴァイパー2" },
        };

        public static void Populate(World w)
        {
            foreach (Team team in new[] { Team.Blue, Team.Red })
            {
                float side = team == Team.Blue ? -1f : 1f;
                float heading = team == Team.Blue ? 0f : MathX.Pi;
                var n = Names[(int)team];
                Vec3 c = new Vec3(0, 0, 6000f * side);
                Vec3 fwd = MathX.Forward(heading);
                Vec3 right = MathX.Right(heading);

                w.AddUnit(UnitKind.Destroyer, team, n[0], c, heading);
                w.AddUnit(UnitKind.Frigate, team, n[1], c + right * 800f - fwd * 400f, heading);
                w.AddUnit(UnitKind.Frigate, team, n[2], c - right * 800f - fwd * 400f, heading);
                var sub = w.AddUnit(UnitKind.Submarine, team, n[3], c + fwd * 1800f + right * 1500f + new Vec3(0, -60f, 0), heading);
                sub.Speed = 4f; sub.Throttle = 0.4f;
                var f1 = w.AddUnit(UnitKind.Fighter, team, n[4], c - fwd * 2500f + right * 300f + new Vec3(0, 1400f, 0), heading);
                var f2 = w.AddUnit(UnitKind.Fighter, team, n[5], c - fwd * 2650f - right * 300f + new Vec3(0, 1450f, 0), heading);
                f1.Input.SteerToAim = true; f2.Input.SteerToAim = true;
                foreach (var u in w.Units) if (u.Team == team && u.Domain != Domain.Air) u.Speed = MathF.Max(u.Speed, 6f);
            }
        }

        /// <summary>How many players a role supports per team (one unit each).</summary>
        public static int Capacity(Role role) => role switch { Role.Fleet => 3, Role.Submarine => 1, _ => 2 };
    }

    /// <summary>
    /// A match: world + players + AI. Players issue ControlInput for the unit they command;
    /// every unit without a connected human is flown by its AiController.
    /// </summary>
    public sealed class Match
    {
        public readonly World World;
        public readonly List<PlayerInfo> Players = new List<PlayerInfo>();
        public readonly AiSkill Skill;
        private readonly Dictionary<int, AiController> _ai = new Dictionary<int, AiController>();
        private readonly List<GameEvent>[] _teamEvents = { new List<GameEvent>(), new List<GameEvent>() };

        public Match(uint seed, IEnumerable<PlayerInfo> players, AiSkill skill)
        {
            World = new World(seed);
            Skill = skill;
            Scenario.Populate(World);
            foreach (var u in World.Units) _ai[u.Id] = new AiController(u, skill, seed ^ (uint)(u.Id * 7919));
            foreach (var p in players) AddPlayer(p);
        }

        public void AddPlayer(PlayerInfo p)
        {
            Players.Add(p);
            p.UnitId = 0;
            AssignUnit(p);
        }

        public PlayerInfo GetPlayer(int id)
        {
            foreach (var p in Players) if (p.Id == id) return p;
            return null;
        }

        /// <summary>Give the player the first free, living unit of their role on their team.</summary>
        private bool AssignUnit(PlayerInfo p)
        {
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.Team != p.Team || u.Role != p.Role || u.ControllerId != 0) continue;
                u.ControllerId = p.Id;
                p.UnitId = u.Id;
                // Take over smoothly from where the AI left the controls.
                return true;
            }
            p.UnitId = 0;
            return false;
        }

        public void RemovePlayer(int playerId)
        {
            var p = GetPlayer(playerId);
            if (p == null) return;
            var u = World.GetUnit(p.UnitId);
            if (u != null && u.ControllerId == p.Id) u.ControllerId = 0; // AI takes over
            Players.Remove(p);
        }

        public void SetInput(int playerId, ControlInput input)
        {
            var p = GetPlayer(playerId);
            if (p == null) return;
            var u = World.GetUnit(p.UnitId);
            if (u == null || !u.Alive || u.ControllerId != p.Id) return;
            input.Throttle = MathX.Clamp(input.Throttle, -1f, 1f);
            input.Rudder = MathX.Clamp(input.Rudder, -1f, 1f);
            input.Pitch = MathX.Clamp(input.Pitch, -1f, 1f);
            input.Roll = MathX.Clamp(input.Roll, -1f, 1f);
            if (float.IsNaN(input.AimPoint.x) || float.IsNaN(input.AimDir.x)) return; // reject garbage
            u.Input = input;
        }

        public void Tick()
        {
            const float dt = Specs.TickDt;
            foreach (var u in World.Units)
            {
                if (!u.Alive) continue;
                if (u.ControllerId == 0 && _ai.TryGetValue(u.Id, out var ai)) u.Input = ai.Think(World, dt);
            }

            World.Step();

            foreach (var e in World.DrainEvents())
            {
                for (int t = 0; t < 2; t++)
                    if (EventVisibleTo(e, (Team)t)) _teamEvents[t].Add(e);
            }

            // Players whose unit died move to another unit of the same role after a short pause.
            foreach (var p in Players)
            {
                var u = World.GetUnit(p.UnitId);
                if (u != null && u.Alive) continue;
                p.ReassignTimer += dt;
                if (p.ReassignTimer < 4f) continue;
                if (u != null && u.ControllerId == p.Id) u.ControllerId = 0;
                if (AssignUnit(p)) p.ReassignTimer = 0;
            }
        }

        private bool EventVisibleTo(GameEvent e, Team team)
        {
            switch (e.Kind)
            {
                case EventKind.Launch:
                {
                    var launcher = World.GetUnit(e.A);
                    if (launcher == null || launcher.Team == team) return true;
                    if (World.IsVisibleTo(launcher, team)) return true;
                    // A hidden submarine's torpedo launch can still be heard close by.
                    return e.Sub == (byte)WeaponKind.HeavyTorpedo && NearestFriendly(team, e.Pos) < 3500f;
                }
                case EventKind.TorpedoWarning:
                case EventKind.MissileWarning:
                {
                    var victim = World.GetUnit(e.B);
                    return victim == null || victim.Team == team || (World.GetProjectile(e.A)?.Team == team);
                }
                default:
                    return true;
            }
        }

        private float NearestFriendly(Team team, Vec3 pos)
        {
            float best = float.MaxValue;
            foreach (var u in World.Units)
                if (u.Alive && u.Team == team) best = MathF.Min(best, Vec3.Distance(u.Pos, pos));
            return best;
        }

        /// <summary>Takes the events accumulated for a team since the previous call.</summary>
        public List<GameEvent> TakeTeamEvents(Team team)
        {
            var list = _teamEvents[(int)team];
            var copy = new List<GameEvent>(list);
            list.Clear();
            return copy;
        }

        /// <summary>Builds what one team is allowed to know. Hidden enemies are never sent.</summary>
        public Snapshot BuildSnapshot(Team team, PlayerInfo viewer, List<GameEvent> events)
        {
            var w = World;
            var s = new Snapshot
            {
                Tick = w.Tick, Time = w.Time, TimeLeft = w.RemainingTime, Phase = w.Phase, Winner = w.Winner,
                ViewerTeam = team, ViewerUnitId = viewer?.UnitId ?? 0, Events = events,
            };
            foreach (var u in w.Units)
            {
                if (!u.Alive && u.DeadTime > 30f) continue;
                if (!w.IsVisibleTo(u, team)) continue;
                byte flags = 0;
                if (u.Alive) flags |= UnitSnap.FlagAlive;
                if (u.FireTimer > 0) flags |= UnitSnap.FlagBurning;
                if (u.ControllerId != 0) flags |= UnitSnap.FlagHuman;
                if (u.Team == team && (u.VisibleMask & (1 << (int)World.Other(team))) != 0) flags |= UnitSnap.FlagDetected;
                if (u.BoundaryTimer > 0) flags |= UnitSnap.FlagOutOfBounds;
                s.Units.Add(new UnitSnap
                {
                    Id = u.Id, Kind = u.Kind, Team = u.Team, Name = u.Name, Pos = u.Pos,
                    Heading = u.Heading, Pitch = u.Pitch, Roll = u.Roll, Speed = u.Speed,
                    Hp = u.HpFraction, Throttle = u.Throttle, Rudder = u.Rudder, OrderedDepth = u.OrderedDepth,
                    Flags = flags, ControllerId = u.ControllerId, Kills = (byte)Math.Min(u.Kills, 255),
                });
            }
            foreach (var p in w.Projectiles)
            {
                if ((p.VisibleMask & (1 << (int)team)) == 0 && p.Team != team) continue;
                s.Projectiles.Add(new ProjSnap { Id = p.Id, Kind = p.Kind, Team = p.Team, Pos = p.Pos, Vel = p.Vel, TargetId = p.TargetId });
            }

            var own = viewer != null ? w.GetUnit(viewer.UnitId) : null;
            if (own != null && own.Team == team)
            {
                var o = new OwnSnap
                {
                    UnitId = own.Id, LockTargetId = own.LockTargetId, Flares = (byte)own.Flares,
                    FlareCooldown = own.FlareCooldown, BoundaryTimer = own.BoundaryTimer,
                    Weapons = new WeaponSnap[own.Weapons.Length],
                };
                for (int i = 0; i < own.Weapons.Length; i++)
                    o.Weapons[i] = new WeaponSnap { Kind = own.Weapons[i].Spec.Kind, Ammo = (short)own.Weapons[i].Ammo, Cooldown = own.Weapons[i].Cooldown };
                s.Own = o;
            }
            return s;
        }
    }
}
