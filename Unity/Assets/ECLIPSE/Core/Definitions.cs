using System;

namespace Eclipse.Core
{
    public enum Team : byte { Blue = 0, Red = 1 }

    /// <summary>The three player roles.</summary>
    public enum Role : byte { Fleet = 0, Submarine = 1, Air = 2 }

    public enum UnitKind : byte { Destroyer = 0, Frigate = 1, Submarine = 2, Fighter = 3 }

    public enum Domain : byte { Surface = 0, Subsurface = 1, Air = 2 }

    public enum WeaponKind : byte
    {
        NavalGun = 0,        // ballistic shell, surface targets
        AntiShipMissile = 1, // sea-skimming homing missile
        AswRocket = 2,       // rocket-delivered lightweight torpedo vs submarines
        HeavyTorpedo = 3,    // submarine torpedo, homes on ships and submarines
        AirToAir = 4,        // short/medium range air-to-air missile
        AirToShip = 5,       // air-launched anti-ship missile
        SurfaceToAir = 6,    // automatic air defence (not player-selectable)
    }

    public enum ProjectileKind : byte
    {
        Shell = 0,
        AntiShipMissile = 1,
        SurfaceToAir = 2,
        AirToAir = 3,
        HeavyTorpedo = 4,
        AswRocket = 5,
        LightTorpedo = 6,
        Flare = 7,
    }

    public enum EventKind : byte
    {
        Explosion = 0,     // large blast (unit or missile hit)
        Splash = 1,        // shell / debris into water
        Hit = 2,           // damage dealt (for hit markers)
        Destroyed = 3,     // unit destroyed (kill feed)
        Launch = 4,        // weapon fired (muzzle flash / sound)
        Intercept = 5,     // missile shot down by point defence
        FlareRelease = 6,
        TorpedoWarning = 7,
        MissileWarning = 8,
        CiwsBurst = 9,     // point-defence gun firing
        MatchEnd = 10,
        Message = 11,
    }

    public struct WeaponSpec
    {
        public WeaponKind Kind;
        public string Name;
        public int Ammo;          // -1 = unlimited
        public float Reload;      // seconds between shots
        public float Range;       // metres (max engagement / fuel range)
        public bool NeedsLock;    // requires a detected target
        public bool PlayerSelectable;

        public WeaponSpec(WeaponKind kind, string name, int ammo, float reload, float range, bool needsLock, bool selectable = true)
        {
            Kind = kind; Name = name; Ammo = ammo; Reload = reload; Range = range; NeedsLock = needsLock; PlayerSelectable = selectable;
        }
    }

    public sealed class UnitSpec
    {
        public UnitKind Kind;
        public Domain Domain;
        public string DisplayName = "";
        public float MaxHp;
        public float MaxSpeed;      // m/s (gameplay-scaled)
        public float MinSpeed;      // aircraft stall speed
        public float ReverseSpeed;  // ships: max astern speed (positive number)
        public float Accel;         // m/s^2
        public float TurnRate;      // rad/s at full rudder (ships) / max turn (aircraft)
        public float Length;        // hull length (m)
        public float Beam;          // hull width (m)
        public float Draft;         // depth below waterline (m)
        public float Height;        // superstructure height (m)
        public float MaxDepth;      // submarines: deepest (negative m)
        public float DepthRate;     // submarines: m/s vertical
        public float SonarRange;    // passive detection of submarines (m)
        public float RadarRange;    // surface/air search (m)
        public float CiwsRange;     // point defence vs missiles (m), 0 = none
        public float CiwsKillPerSecond;
        public float SamRange;      // automatic air defence range, 0 = none
        public float SamInterval;
        public WeaponSpec[] Weapons = Array.Empty<WeaponSpec>();
    }

    /// <summary>Tuning table. All gameplay numbers live here so balancing never touches logic.</summary>
    public static class Specs
    {
        public const float TickRate = 30f;
        public const float TickDt = 1f / TickRate;
        public const float MapHalfSize = 9000f;        // playable area is 18 km x 18 km
        public const float MatchTimeLimit = 15f * 60f; // seconds
        public const float PeriscopeDepth = -18f;      // shallower than this = visible on radar/eyes
        public const float SurfacedDepth = -3f;

        public static readonly UnitSpec Destroyer = new UnitSpec
        {
            Kind = UnitKind.Destroyer, Domain = Domain.Surface, DisplayName = "駆逐艦",
            MaxHp = 1000, MaxSpeed = 16f, ReverseSpeed = 5f, Accel = 0.8f, TurnRate = 0.085f,
            Length = 150, Beam = 20, Draft = 6.5f, Height = 28,
            SonarRange = 1800, RadarRange = 22000, CiwsRange = 1600, CiwsKillPerSecond = 0.42f,
            SamRange = 9000, SamInterval = 3.5f,
            Weapons = new[]
            {
                new WeaponSpec(WeaponKind.NavalGun, "主砲 127mm", -1, 1.4f, 11000, false),
                new WeaponSpec(WeaponKind.AntiShipMissile, "対艦ミサイル", 8, 6f, 26000, true),
                new WeaponSpec(WeaponKind.AswRocket, "対潜ロケット", 6, 10f, 7000, true),
                new WeaponSpec(WeaponKind.SurfaceToAir, "艦対空ミサイル", 24, 3.5f, 9000, true, false),
            },
        };

        public static readonly UnitSpec Frigate = new UnitSpec
        {
            Kind = UnitKind.Frigate, Domain = Domain.Surface, DisplayName = "護衛艦",
            MaxHp = 700, MaxSpeed = 17f, ReverseSpeed = 5f, Accel = 0.95f, TurnRate = 0.1f,
            Length = 120, Beam = 16, Draft = 5.5f, Height = 24,
            SonarRange = 2400, RadarRange = 20000, CiwsRange = 1500, CiwsKillPerSecond = 0.32f,
            SamRange = 7000, SamInterval = 5f,
            Weapons = new[]
            {
                new WeaponSpec(WeaponKind.NavalGun, "主砲 76mm", -1, 1.0f, 9000, false),
                new WeaponSpec(WeaponKind.AntiShipMissile, "対艦ミサイル", 4, 8f, 22000, true),
                new WeaponSpec(WeaponKind.AswRocket, "対潜ロケット", 8, 8f, 7000, true),
                new WeaponSpec(WeaponKind.SurfaceToAir, "艦対空ミサイル", 12, 5f, 7000, true, false),
            },
        };

        public static readonly UnitSpec Submarine = new UnitSpec
        {
            Kind = UnitKind.Submarine, Domain = Domain.Subsurface, DisplayName = "潜水艦",
            MaxHp = 600, MaxSpeed = 12f, ReverseSpeed = 3f, Accel = 0.5f, TurnRate = 0.11f,
            Length = 80, Beam = 10, Draft = 9, Height = 12,
            MaxDepth = -220, DepthRate = 4f,
            SonarRange = 2600, RadarRange = 12000,
            Weapons = new[]
            {
                new WeaponSpec(WeaponKind.HeavyTorpedo, "魚雷 533mm", 14, 7f, 9500, false),
            },
        };

        public static readonly UnitSpec Fighter = new UnitSpec
        {
            Kind = UnitKind.Fighter, Domain = Domain.Air, DisplayName = "戦闘攻撃機",
            MaxHp = 100, MaxSpeed = 260f, MinSpeed = 85f, Accel = 22f, TurnRate = 0.55f,
            Length = 18, Beam = 13, Height = 5,
            RadarRange = 26000,
            Weapons = new[]
            {
                new WeaponSpec(WeaponKind.AirToAir, "空対空ミサイル", 4, 1.5f, 9000, true),
                new WeaponSpec(WeaponKind.AirToShip, "空対艦ミサイル", 2, 2f, 20000, true),
            },
        };

        public static UnitSpec Of(UnitKind k) => k switch
        {
            UnitKind.Destroyer => Destroyer,
            UnitKind.Frigate => Frigate,
            UnitKind.Submarine => Submarine,
            UnitKind.Fighter => Fighter,
            _ => throw new ArgumentOutOfRangeException(nameof(k)),
        };

        public static Role RoleOf(UnitKind k) => k switch
        {
            UnitKind.Submarine => Role.Submarine,
            UnitKind.Fighter => Role.Air,
            _ => Role.Fleet,
        };

        // Projectile tuning
        public const float ShellSpeed = 480f;
        public const float ShellDamage = 55f;
        public const float ShellSplashRadius = 10f;

        public const float AshmSpeed = 290f;
        public const float AshmTurnRate = 0.7f;
        public const float AshmDamage = 280f;
        public const float AshmCruiseAlt = 12f;

        public const float SamSpeed = 620f;
        public const float SamTurnRate = 2.6f;
        public const float SamDamage = 85f;
        public const float SamProximity = 22f;
        public const float SamFuel = 22f;

        public const float AamSpeed = 680f;
        public const float AamTurnRate = 3.0f;
        public const float AamDamage = 85f;
        public const float AamProximity = 20f;
        public const float AamFuel = 18f;
        public const float AamLockCone = 40f * MathX.Deg2Rad;

        public const float TorpedoSpeed = 26f;
        public const float TorpedoTurnRate = 0.32f;
        public const float TorpedoDamageShip = 420f;
        public const float TorpedoDamageSub = 480f;
        public const float TorpedoSeekerRange = 1400f;
        public const float TorpedoSeekerCone = 50f * MathX.Deg2Rad;
        public const float TorpedoArmDistance = 300f;

        public const float AswRocketSpeed = 240f;
        public const float LightTorpedoSpeed = 22f;
        public const float LightTorpedoDamage = 380f;
        public const float LightTorpedoSeekerRange = 900f;
        public const float LightTorpedoFuel = 100f;

        public const float FlareCooldown = 5f;
        public const int FlareCount = 8;
        public const float FlareDecoyChance = 0.6f;
    }
}
