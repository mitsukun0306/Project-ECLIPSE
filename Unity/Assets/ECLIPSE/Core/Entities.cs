using System;

namespace Eclipse.Core
{
    /// <summary>Commands for one controlled unit for one tick. Same struct for players and AI.</summary>
    public struct ControlInput
    {
        /// <summary>Ships/subs: engine order -1 (astern) .. 1 (full ahead). Aircraft: 0..1 throttle.</summary>
        public float Throttle;
        /// <summary>Ships/subs: -1 (port) .. 1 (starboard).</summary>
        public float Rudder;
        /// <summary>Aircraft: -1 nose down .. 1 nose up.</summary>
        public float Pitch;
        /// <summary>Aircraft: -1 left .. 1 right.</summary>
        public float Roll;
        /// <summary>Submarine ordered depth in metres (0 = surface, negative below).</summary>
        public float OrderedDepth;
        /// <summary>World point under the crosshair (gun / torpedo aim).</summary>
        public Vec3 AimPoint;
        /// <summary>World direction of the crosshair (aircraft mouse-steering and lock cone).</summary>
        public Vec3 AimDir;
        /// <summary>Aircraft: fly toward AimDir automatically (mouse/touch flight).</summary>
        public bool SteerToAim;
        public bool Fire;
        public bool Flare;
        public byte Weapon;          // index into unit weapons
        public int LockTargetId;     // 0 = none / auto
        public uint Seq;

        public static ControlInput Neutral => new ControlInput { AimDir = Vec3.Forward };
    }

    public sealed class WeaponState
    {
        public WeaponSpec Spec;
        public int Ammo;
        public float Cooldown;

        public WeaponState(WeaponSpec spec)
        {
            Spec = spec;
            Ammo = spec.Ammo;
        }

        public bool Ready => Cooldown <= 0f && (Ammo != 0);
    }

    public sealed class Unit
    {
        public int Id;
        public UnitKind Kind;
        public UnitSpec Spec;
        public Team Team;
        public string Name = "";

        public Vec3 Pos;
        public float Heading, Pitch, Roll;
        public float Speed;         // signed forward speed
        public Vec3 Velocity;       // derived each tick (world)

        public float Throttle;      // applied order
        public float Rudder;        // applied rudder (lags input)
        public float OrderedDepth;

        public float Hp;
        public bool Alive = true;
        public float DeadTime;      // seconds since destroyed
        public int KilledBy;

        /// <summary>Player id controlling this unit, or 0 for AI.</summary>
        public int ControllerId;
        public ControlInput Input = ControlInput.Neutral;

        public WeaponState[] Weapons;
        public int LockTargetId;

        // Sensors / signatures
        public float NoiseTimer;    // seconds of extra noise after firing (subs)
        public float FlareCooldown;
        public int Flares;
        public float SamCooldown;
        public float FireTimer;     // burning after heavy damage (visual + slow damage)
        public float CiwsTimer;     // throttles CIWS burst events
        public byte VisibleMask;    // bit per team that currently detects this unit
        public float BoundaryTimer; // seconds spent outside the play area

        // Bookkeeping for stats
        public int Kills;
        public float DamageDealt;

        public Unit(int id, UnitKind kind, Team team, string name)
        {
            Id = id;
            Kind = kind;
            Spec = Specs.Of(kind);
            Team = team;
            Name = name;
            Hp = Spec.MaxHp;
            Weapons = new WeaponState[Spec.Weapons.Length];
            for (int i = 0; i < Weapons.Length; i++) Weapons[i] = new WeaponState(Spec.Weapons[i]);
            Flares = Specs.FlareCount;
        }

        public Domain Domain => Spec.Domain;
        public Role Role => Specs.RoleOf(Kind);
        public float HpFraction => Hp / Spec.MaxHp;
        public Vec3 Forward => MathX.Forward(Heading, Pitch);
        public float Depth => Pos.y;

        /// <summary>True when a submarine is shallow enough to be seen by radar / eyes.</summary>
        public bool IsExposed => Kind != UnitKind.Submarine || Pos.y > Specs.PeriscopeDepth;

        public WeaponState FindWeapon(WeaponKind kind)
        {
            foreach (var w in Weapons) if (w.Spec.Kind == kind) return w;
            return null;
        }
    }

    public sealed class Projectile
    {
        public int Id;
        public ProjectileKind Kind;
        public Team Team;
        public int OwnerId;
        public int TargetId;        // homing target unit, 0 = none
        public int DecoyId;         // flare projectile id it is chasing instead
        public Vec3 Pos;
        public Vec3 Vel;
        public Vec3 AimPoint;       // unguided destination (ASW rockets, torpedo run)
        public float Age;
        public float Fuel;          // seconds of flight left
        public float Travelled;
        public float RunDepth;      // torpedoes
        public bool Alive = true;
        public bool Acquired;       // seeker has a target
        public byte VisibleMask;
    }

    public struct GameEvent
    {
        public EventKind Kind;
        public Vec3 Pos;
        public int A;      // primary unit/projectile id (attacker, launcher, ...)
        public int B;      // secondary id (victim, target)
        public float Value;
        public byte Sub;   // sub-kind (weapon kind, projectile kind, winning team, ...)
        public string Text;

        public GameEvent(EventKind kind, Vec3 pos, int a = 0, int b = 0, float value = 0, byte sub = 0, string text = null)
        {
            Kind = kind; Pos = pos; A = a; B = b; Value = value; Sub = sub; Text = text;
        }
    }
}
