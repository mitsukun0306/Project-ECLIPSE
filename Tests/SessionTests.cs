using Eclipse.Core;
using Xunit;

public class SessionTests
{
    [Fact]
    public void LocalSessionTicksAtFixedRateAndInterpolates()
    {
        var s = new LocalSession(Team.Red, Role.Submarine, AiSkill.Easy, "p", 11);
        int received = 0;
        s.SnapshotReceived += _ => received++;
        for (int i = 0; i < 60; i++) s.Update(1f / 60f); // one second of 60 fps frames
        Assert.InRange(received, 29, 31);
        Assert.True(s.Buffer.Sample(s.RenderTime, out var a, out var b, out float t));
        Assert.True(a.Time <= s.RenderTime + 1e-4f && s.RenderTime <= b.Time + 1e-4f);
        Assert.InRange(t, 0f, 1f);
        Assert.NotNull(s.Buffer.Latest.Own);
        Assert.Equal(UnitKind.Submarine, s.Match.World.GetUnit(s.Buffer.Latest.Own.UnitId).Kind);
    }

    [Fact]
    public void PausedSessionDoesNotAdvance()
    {
        var s = new LocalSession(Team.Blue, Role.Air, AiSkill.Normal, "p", 2) { Paused = true };
        s.Update(1f);
        Assert.Equal(0u, s.Match.World.Tick);
    }

    [Fact]
    public void SpectatorSessionHasNoOwnUnit()
    {
        var s = new LocalSession(Team.Blue, Role.Fleet, AiSkill.Normal, "", 5, true);
        s.Update(0.5f);
        Assert.Null(s.Buffer.Latest.Own);
        Assert.All(s.Match.World.Units, u => Assert.Equal(0, u.ControllerId));
    }

    [Fact]
    public void SnapshotBufferRejectsOutOfOrder()
    {
        var b = new SnapshotBuffer();
        b.Add(new Snapshot { Time = 1f });
        b.Add(new Snapshot { Time = 0.5f });
        b.Add(new Snapshot { Time = 2f });
        Assert.Equal(2, b.Count);
        Assert.True(b.Sample(1.5f, out var a, out var c, out float t));
        Assert.Equal(1f, a.Time); Assert.Equal(2f, c.Time); Assert.Equal(0.5f, t, 3);
    }

    [Fact]
    public void RoomStateRoundTrip()
    {
        var m = new RoomStateMsg { Code = "AB2CD", HostId = 4, Phase = RoomPhase.Lobby, Skill = AiSkill.Hard };
        m.Players.Add(new LobbyPlayer { Id = 4, Name = "艦長", Team = Team.Red, Role = Role.Air });
        var r = Wire.Open(Wire.RoomState(m), out var type);
        Assert.Equal(MsgType.RoomState, type);
        var back = Wire.ReadRoomState(r);
        Assert.Equal("AB2CD", back.Code);
        Assert.Equal("艦長", back.Players[0].Name);
        Assert.Equal(Role.Air, back.Players[0].Role);
    }
}
