using System.Collections.Generic;
using System.IO;

namespace Eclipse.Core
{
    public struct UnitSnap
    {
        public const byte FlagAlive = 1, FlagBurning = 2, FlagHuman = 4, FlagDetected = 8, FlagOutOfBounds = 16;

        public int Id;
        public UnitKind Kind;
        public Team Team;
        public string Name;
        public Vec3 Pos;
        public float Heading, Pitch, Roll, Speed;
        public float Hp;            // 0..1
        public float Throttle, Rudder, OrderedDepth;
        public byte Flags;
        public int ControllerId;
        public byte Kills;

        public bool Alive => (Flags & FlagAlive) != 0;
        public bool Burning => (Flags & FlagBurning) != 0;
        public bool Human => (Flags & FlagHuman) != 0;
        public bool Detected => (Flags & FlagDetected) != 0;
        public bool OutOfBounds => (Flags & FlagOutOfBounds) != 0;
    }

    public struct ProjSnap
    {
        public int Id;
        public ProjectileKind Kind;
        public Team Team;
        public Vec3 Pos;
        public Vec3 Vel;
        public int TargetId;
    }

    public struct WeaponSnap
    {
        public WeaponKind Kind;
        public short Ammo;      // -1 unlimited
        public float Cooldown;
    }

    public sealed class OwnSnap
    {
        public int UnitId;
        public int LockTargetId;
        public byte Flares;
        public float FlareCooldown;
        public float BoundaryTimer;
        public WeaponSnap[] Weapons = new WeaponSnap[0];
    }

    /// <summary>What one player is allowed to see at one tick.</summary>
    public sealed class Snapshot
    {
        public uint Tick;
        public float Time;
        public float TimeLeft;
        public MatchPhase Phase;
        public byte Winner = 255;
        public Team ViewerTeam;
        public int ViewerUnitId;
        public List<UnitSnap> Units = new List<UnitSnap>();
        public List<ProjSnap> Projectiles = new List<ProjSnap>();
        public List<GameEvent> Events = new List<GameEvent>();
        public OwnSnap Own;

        public bool TryGetUnit(int id, out UnitSnap u)
        {
            foreach (var x in Units) if (x.Id == id) { u = x; return true; }
            u = default;
            return false;
        }

        // ------------------------------------------------------------ binary encoding

        public void Write(BinaryWriter w)
        {
            w.Write(Tick); w.Write(Time); w.Write(TimeLeft); w.Write((byte)Phase); w.Write(Winner);
            w.Write((byte)ViewerTeam); w.Write(ViewerUnitId);

            w.Write((ushort)Units.Count);
            foreach (var u in Units)
            {
                w.Write(u.Id); w.Write((byte)u.Kind); w.Write((byte)u.Team); w.Write(u.Name ?? "");
                Wire.Write(w, u.Pos);
                w.Write(u.Heading); w.Write(u.Pitch); w.Write(u.Roll); w.Write(u.Speed);
                w.Write(u.Hp); w.Write(u.Throttle); w.Write(u.Rudder); w.Write(u.OrderedDepth);
                w.Write(u.Flags); w.Write(u.ControllerId); w.Write(u.Kills);
            }

            w.Write((ushort)Projectiles.Count);
            foreach (var p in Projectiles)
            {
                w.Write(p.Id); w.Write((byte)p.Kind); w.Write((byte)p.Team);
                Wire.Write(w, p.Pos); Wire.Write(w, p.Vel); w.Write(p.TargetId);
            }

            w.Write((ushort)Events.Count);
            foreach (var e in Events)
            {
                w.Write((byte)e.Kind); Wire.Write(w, e.Pos); w.Write(e.A); w.Write(e.B); w.Write(e.Value); w.Write(e.Sub);
                w.Write(e.Text ?? "");
            }

            w.Write(Own != null);
            if (Own != null)
            {
                w.Write(Own.UnitId); w.Write(Own.LockTargetId); w.Write(Own.Flares); w.Write(Own.FlareCooldown); w.Write(Own.BoundaryTimer);
                w.Write((byte)Own.Weapons.Length);
                foreach (var ws in Own.Weapons) { w.Write((byte)ws.Kind); w.Write(ws.Ammo); w.Write(ws.Cooldown); }
            }
        }

        public static Snapshot Read(BinaryReader r)
        {
            var s = new Snapshot
            {
                Tick = r.ReadUInt32(), Time = r.ReadSingle(), TimeLeft = r.ReadSingle(), Phase = (MatchPhase)r.ReadByte(),
                Winner = r.ReadByte(), ViewerTeam = (Team)r.ReadByte(), ViewerUnitId = r.ReadInt32(),
            };
            int nu = r.ReadUInt16();
            for (int i = 0; i < nu; i++)
            {
                var u = new UnitSnap
                {
                    Id = r.ReadInt32(), Kind = (UnitKind)r.ReadByte(), Team = (Team)r.ReadByte(), Name = r.ReadString(),
                    Pos = Wire.ReadVec3(r),
                    Heading = r.ReadSingle(), Pitch = r.ReadSingle(), Roll = r.ReadSingle(), Speed = r.ReadSingle(),
                    Hp = r.ReadSingle(), Throttle = r.ReadSingle(), Rudder = r.ReadSingle(), OrderedDepth = r.ReadSingle(),
                    Flags = r.ReadByte(), ControllerId = r.ReadInt32(), Kills = r.ReadByte(),
                };
                s.Units.Add(u);
            }
            int np = r.ReadUInt16();
            for (int i = 0; i < np; i++)
            {
                s.Projectiles.Add(new ProjSnap
                {
                    Id = r.ReadInt32(), Kind = (ProjectileKind)r.ReadByte(), Team = (Team)r.ReadByte(),
                    Pos = Wire.ReadVec3(r), Vel = Wire.ReadVec3(r), TargetId = r.ReadInt32(),
                });
            }
            int ne = r.ReadUInt16();
            for (int i = 0; i < ne; i++)
            {
                var e = new GameEvent
                {
                    Kind = (EventKind)r.ReadByte(), Pos = Wire.ReadVec3(r), A = r.ReadInt32(), B = r.ReadInt32(),
                    Value = r.ReadSingle(), Sub = r.ReadByte(),
                };
                string text = r.ReadString();
                e.Text = text.Length > 0 ? text : null;
                s.Events.Add(e);
            }
            if (r.ReadBoolean())
            {
                var o = new OwnSnap
                {
                    UnitId = r.ReadInt32(), LockTargetId = r.ReadInt32(), Flares = r.ReadByte(),
                    FlareCooldown = r.ReadSingle(), BoundaryTimer = r.ReadSingle(),
                };
                o.Weapons = new WeaponSnap[r.ReadByte()];
                for (int i = 0; i < o.Weapons.Length; i++)
                    o.Weapons[i] = new WeaponSnap { Kind = (WeaponKind)r.ReadByte(), Ammo = r.ReadInt16(), Cooldown = r.ReadSingle() };
                s.Own = o;
            }
            return s;
        }
    }
}
