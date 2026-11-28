using System;
using System.Linq;
using System.IO;
using Eclipse.Core;
using Xunit;
using Xunit.Abstractions;

public class CoreTests
{
    private readonly ITestOutputHelper _out;
    public CoreTests(ITestOutputHelper output) { _out = output; }

    private static World EmptyWorld() => new World(42);

    private static void Run(World w, float seconds)
    {
        int ticks = (int)(seconds * Specs.TickRate);
        for (int i = 0; i < ticks; i++) w.Step();
    }

    [Theory]
    [InlineData(2000f)]
    [InlineData(6000f)]
    [InlineData(10000f)]
    public void BallisticSolutionLandsAtRange(float range)
    {
        Assert.True(MathX.BallisticElevation(Specs.ShellSpeed, range, -9f, out float elev));
        Vec3 pos = new Vec3(0, 9, 0);
        Vec3 vel = MathX.Forward(0, elev) * Specs.ShellSpeed;
        float dt = 1f / 240f;
        while (pos.y > 0) { vel.y -= MathX.Gravity * dt; pos += vel * dt; }
        Assert.InRange(pos.z, range - 15f, range + 15f);
    }

    [Fact]
    public void InterceptTimeMatchesGeometry()
    {
        Assert.True(MathX.InterceptTime(Vec3.Zero, new Vec3(1000, 0, 0), new Vec3(0, 0, 10), 30f, out float t));
        Vec3 hit = new Vec3(1000, 0, 10 * t);
        Assert.InRange(hit.Length / t, 29.9f, 30.1f);
    }

    [Fact]
    public void HeadingConventionMatchesUnity()
    {
        // heading +90deg faces +x (east), Right of north-facing is +x.
        var f = MathX.Forward(MathX.Pi / 2);
        Assert.InRange(f.x, 0.999f, 1.001f);
        Assert.InRange(MathX.Right(0).x, 0.999f, 1.001f);
        Assert.InRange(MathX.CompassDeg(MathX.Pi / 2), 89.9f, 90.1f);
        var local = MathX.ToLocal(new Vec3(10, 0, 0), Vec3.Zero, 0);
        Assert.InRange(local.x, 9.99f, 10.01f);
    }

    [Fact]
    public void ShipRudderTurnsStarboard()
    {
        var w = EmptyWorld();
        var u = w.AddUnit(UnitKind.Destroyer, Team.Blue, "a", Vec3.Zero, 0);
        u.Speed = 10;
        u.Input = new ControlInput { Throttle = 0.6f, Rudder = 1f, AimDir = Vec3.Forward };
        Run(w, 20);
        Assert.True(u.Heading > 0.3f, $"heading {u.Heading}");
        Assert.True(u.Pos.x > 0, "turned to starboard (east)");
    }

    [Fact]
    public void GunHitsStationaryShip()
    {
        var w = EmptyWorld();
        var a = w.AddUnit(UnitKind.Destroyer, Team.Blue, "a", Vec3.Zero, 0);
        var b = w.AddUnit(UnitKind.Destroyer, Team.Red, "b", new Vec3(0, 0, 5000), MathX.Pi / 2);
        b.Hp = 1e6f;
        a.Input = new ControlInput { AimPoint = b.Pos, AimDir = Vec3.Forward, Fire = true };
        b.Input = ControlInput.Neutral;
        Run(w, 40);
        float dealt = 1e6f - b.Hp;
        _out.WriteLine($"damage {dealt}");
        Assert.True(dealt > Specs.ShellDamage * 5, $"only {dealt} damage");
    }

    [Fact]
    public void TorpedoSinksDestroyer()
    {
        var w = EmptyWorld();
        var sub = w.AddUnit(UnitKind.Submarine, Team.Blue, "s", new Vec3(0, -40, 0), 0);
        var dd = w.AddUnit(UnitKind.Destroyer, Team.Red, "d", new Vec3(300, 0, 3000), MathX.Pi / 2);
        dd.Speed = 8; dd.Input = new ControlInput { Throttle = 0.5f };
        sub.Input = new ControlInput { OrderedDepth = -40, AimPoint = dd.Pos + new Vec3(200, 0, 0), AimDir = Vec3.Forward, Fire = true };
        Run(w, 4);
        sub.Input.Fire = false;
        Run(w, 180);
        Assert.True(dd.Hp < dd.Spec.MaxHp, "torpedo should hit");
    }

    [Fact]
    public void DeepSlowSubmarineIsQuiet()
    {
        var w = EmptyWorld();
        var dd = w.AddUnit(UnitKind.Destroyer, Team.Red, "d", Vec3.Zero, 0);
        var sub = w.AddUnit(UnitKind.Submarine, Team.Blue, "s", new Vec3(0, -100, 1500), 0);
        dd.Speed = 12; sub.Speed = 3; sub.Throttle = 0.25f;
        sub.Input = new ControlInput { Throttle = 0.25f, OrderedDepth = -100 };
        dd.Input = new ControlInput { Throttle = 0.75f };
        Run(w, 0.2f);
        Assert.False(w.IsVisibleTo(sub, Team.Red));

        sub.Input = new ControlInput { Throttle = 1f, OrderedDepth = -10 };
        Run(w, 30);
        Assert.True(w.IsVisibleTo(sub, Team.Red), "shallow and fast should be detected");
    }

    [Fact]
    public void HiddenSubmarineNotSentToEnemy()
    {
        var m = new Match(7, new PlayerInfo[0], AiSkill.Normal);
        m.Tick(); m.Tick(); m.Tick();
        var redSnap = m.BuildSnapshot(Team.Red, null, m.TakeTeamEvents(Team.Red));
        var blueSub = m.World.Units.First(u => u.Team == Team.Blue && u.Kind == UnitKind.Submarine);
        Assert.DoesNotContain(redSnap.Units, s => s.Id == blueSub.Id);
        var blueSnap = m.BuildSnapshot(Team.Blue, null, m.TakeTeamEvents(Team.Blue));
        Assert.Contains(blueSnap.Units, s => s.Id == blueSub.Id);
    }

    [Fact]
    public void SamDefendsAgainstAircraft()
    {
        var w = EmptyWorld();
        var dd = w.AddUnit(UnitKind.Destroyer, Team.Blue, "d", Vec3.Zero, 0);
        var f = w.AddUnit(UnitKind.Fighter, Team.Red, "f", new Vec3(0, 800, 12000), MathX.Pi);
        f.Input = new ControlInput { Throttle = 0.6f, AimDir = MathX.Forward(MathX.Pi), SteerToAim = true };
        dd.Input = ControlInput.Neutral;
        Run(w, 60);
        Assert.False(f.Alive, "fighter flying straight over a destroyer should be shot down");
    }

    [Fact]
    public void AircraftSteeringConvergesWithoutCrashing()
    {
        var w = EmptyWorld();
        var f = w.AddUnit(UnitKind.Fighter, Team.Blue, "f", new Vec3(0, 300, 0), 0);
        Vec3 want = new Vec3(-1, 0.05f, -0.2f).Normalized;
        f.Input = new ControlInput { Throttle = 0.6f, AimDir = want, SteerToAim = true };
        Run(w, 25);
        Assert.True(f.Alive);
        float err = MathF.Acos(MathX.Clamp(Vec3.Dot(f.Forward, want), -1, 1)) * MathX.Rad2Deg;
        _out.WriteLine($"error {err} deg, alt {f.Pos.y}, roll {f.Roll * MathX.Rad2Deg}");
        Assert.True(err < 10f, $"heading error {err}");

        // Diving at the sea is overridden by the ground-avoidance assist.
        f.Input.AimDir = new Vec3(0, -1, 0.2f).Normalized;
        Run(w, 30);
        Assert.True(f.Alive, "assist should prevent flying into the sea");
    }

    [Fact]
    public void SnapshotRoundTrip()
    {
        var m = new Match(3, new[] { new PlayerInfo { Id = 5, Name = "テスト", Team = Team.Red, Role = Role.Air } }, AiSkill.Normal);
        for (int i = 0; i < 90; i++) m.Tick();
        var p = m.GetPlayer(5);
        var s = m.BuildSnapshot(Team.Red, p, m.TakeTeamEvents(Team.Red));
        var bytes = Wire.SnapshotMsg(s);
        var r = Wire.Open(bytes, out var type);
        Assert.Equal(MsgType.Snapshot, type);
        var back = Snapshot.Read(r);
        Assert.Equal(s.Units.Count, back.Units.Count);
        Assert.Equal(s.Units[0].Name, back.Units[0].Name);
        Assert.Equal(s.Units[2].Pos, back.Units[2].Pos);
        Assert.NotNull(back.Own);
        Assert.Equal(s.Own.Weapons.Length, back.Own.Weapons.Length);
        Assert.Equal(r.BaseStream.Length, r.BaseStream.Position);
        _out.WriteLine($"snapshot bytes: {bytes.Length}");
    }

    [Fact]
    public void InputRoundTrip()
    {
        var i = new ControlInput { Throttle = 0.5f, Rudder = -1, AimPoint = new Vec3(1, 2, 3), AimDir = Vec3.Up, Fire = true, Weapon = 2, LockTargetId = 9, Seq = 77 };
        var r = Wire.Open(Wire.Input(i), out var t);
        Assert.Equal(MsgType.Input, t);
        var b = Wire.ReadInput(r);
        Assert.Equal(i.Throttle, b.Throttle); Assert.Equal(i.AimPoint, b.AimPoint); Assert.True(b.Fire); Assert.Equal(9, b.LockTargetId); Assert.Equal(77u, b.Seq);
    }

    [Fact]
    public void PlayerTakesOverNextUnitAfterDeath()
    {
        var p = new PlayerInfo { Id = 3, Team = Team.Blue, Role = Role.Air };
        var m = new Match(9, new[] { p }, AiSkill.Normal);
        int first = p.UnitId;
        m.World.ApplyDamage(m.World.GetUnit(first), 1000, 0, Vec3.Zero);
        for (int i = 0; i < 5 * 30; i++) m.Tick();
        Assert.NotEqual(first, p.UnitId);
        Assert.Equal(UnitKind.Fighter, m.World.GetUnit(p.UnitId).Kind);
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(3u)]
    public void AiBattleProducesAResult(uint seed)
    {
        var m = new Match(seed, new PlayerInfo[0], AiSkill.Normal);
        var w = m.World;
        int ticks = 0;
        var launches = new int[8];
        while (w.Phase == MatchPhase.Running && ticks < (int)(Specs.MatchTimeLimit * Specs.TickRate) + 10)
        {
            m.Tick();
            ticks++;
            foreach (var e in m.TakeTeamEvents(Team.Blue))
            {
                if (e.Kind == EventKind.Launch) launches[e.Sub]++;
                if (e.Kind == EventKind.Destroyed)
                {
                    var v = w.GetUnit(e.B); var k = w.GetUnit(e.A);
                    _out.WriteLine($"{w.Time,7:0.0}s  {v.Team} {v.Name}({v.Kind}) destroyed by {(k == null ? "-" : k.Name + "(" + k.Kind + ")")}");
                }
            }
            m.TakeTeamEvents(Team.Red);
        }
        _out.WriteLine($"ended at {w.Time:0}s winner {w.Winner}");
        _out.WriteLine("launches by weapon kind: " + string.Join(", ", launches.Select((n, i) => $"{(WeaponKind)i}={n}")));
        foreach (var u in w.Units) _out.WriteLine($"  {u.Team} {u.Name,-6} {u.Kind,-9} alive={u.Alive} hp={u.HpFraction:0.00} kills={u.Kills} dmg={u.DamageDealt:0} pos={u.Pos}");
        Assert.Equal(MatchPhase.Ended, w.Phase);
        Assert.True(w.Units.Count(u => !u.Alive) >= 3, "a 15 minute battle should cost units");
        Assert.True(launches[(int)WeaponKind.NavalGun] > 10);
    }
}
