using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Eclipse.Core;
using Microsoft.Extensions.Logging;

namespace Eclipse.Server
{
    /// <summary>One connected client. Owns the socket; sends go through a queue so the tick loop never blocks.</summary>
    public sealed class ClientConnection
    {
        private static int _nextId = 1;

        public readonly int Id = Interlocked.Increment(ref _nextId);
        public string Name = "Player";
        public bool HelloDone;
        public Room Room;

        private readonly WebSocket _socket;
        private readonly RoomManager _rooms;
        private readonly ILogger _log;
        private readonly Channel<byte[]> _outbox = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(64)
        {
            FullMode = BoundedChannelFullMode.DropOldest, // a slow client loses old snapshots, not the server
            SingleReader = true,
        });
        private int _inputsThisSecond;
        private DateTime _inputWindow = DateTime.UtcNow;

        public ClientConnection(WebSocket socket, RoomManager rooms, ILogger log)
        {
            _socket = socket;
            _rooms = rooms;
            _log = log;
        }

        public void Send(byte[] data) => _outbox.Writer.TryWrite(data);

        public async Task RunAsync(CancellationToken ct)
        {
            var sender = Task.Run(() => SendLoop(ct));
            var buffer = new byte[8192];
            try
            {
                while (_socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    int count = 0;
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer, count, buffer.Length - count), ct);
                        count += result.Count;
                        if (count >= buffer.Length) throw new InvalidDataException("message too large");
                    } while (!result.EndOfMessage);

                    if (result.MessageType == WebSocketMessageType.Close) break;
                    if (result.MessageType != WebSocketMessageType.Binary || count == 0) continue;

                    var data = new byte[count];
                    Buffer.BlockCopy(buffer, 0, data, 0, count);
                    try { Handle(data); }
                    catch (Exception e) when (e is EndOfStreamException || e is InvalidDataException || e is ArgumentException)
                    {
                        _log?.LogWarning("Bad message from {Id}: {Msg}", Id, e.Message);
                        Send(Wire.Error("不正なメッセージ"));
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            catch (InvalidDataException) { }
            finally
            {
                _rooms.Leave(this);
                _outbox.Writer.TryComplete();
                try
                {
                    if (_socket.State == WebSocketState.Open)
                        await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
                }
                catch (WebSocketException) { }
                await sender;
            }
        }

        private async Task SendLoop(CancellationToken ct)
        {
            try
            {
                await foreach (var msg in _outbox.Reader.ReadAllAsync(ct))
                {
                    if (_socket.State != WebSocketState.Open) break;
                    await _socket.SendAsync(new ArraySegment<byte>(msg), WebSocketMessageType.Binary, true, ct);
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
        }

        private void Handle(byte[] data)
        {
            var r = Wire.Open(data, out var type);
            if (!HelloDone && type != MsgType.Hello && type != MsgType.Ping)
            {
                Send(Wire.Error("Hello が必要です"));
                return;
            }
            switch (type)
            {
                case MsgType.Hello:
                {
                    int version = r.ReadInt32();
                    Name = Wire.SanitizeName(r.ReadString());
                    if (version != Protocol.Version)
                    {
                        Send(Wire.Error($"バージョン不一致 (server v{Protocol.Version}, client v{version})"));
                        return;
                    }
                    HelloDone = true;
                    Send(Wire.Welcome(Id));
                    break;
                }
                case MsgType.Ping:
                    Send(Wire.Pong(r.ReadSingle(), (float)(DateTime.UtcNow - RoomManager.Epoch).TotalSeconds));
                    break;
                case MsgType.CreateRoom:
                    _rooms.Create(this);
                    break;
                case MsgType.JoinRoom:
                    _rooms.Join(this, r.ReadString());
                    break;
                case MsgType.LeaveRoom:
                    _rooms.Leave(this);
                    break;
                case MsgType.SelectSlot:
                    Room?.SelectSlot(this, (Team)(r.ReadByte() & 1), (Role)Math.Min((int)r.ReadByte(), 2));
                    break;
                case MsgType.StartMatch:
                    Room?.Start(this, (AiSkill)Math.Min((int)r.ReadByte(), 2));
                    break;
                case MsgType.Input:
                {
                    var now = DateTime.UtcNow;
                    if ((now - _inputWindow).TotalSeconds >= 1) { _inputWindow = now; _inputsThisSecond = 0; }
                    if (++_inputsThisSecond > 90) return; // flood guard
                    Room?.SetInput(this, Wire.ReadInput(r));
                    break;
                }
            }
        }
    }

    public sealed class RoomManager
    {
        public static readonly DateTime Epoch = DateTime.UtcNow;
        private readonly ConcurrentDictionary<string, Room> _rooms = new ConcurrentDictionary<string, Room>();
        private readonly ILogger _log;
        private readonly Random _random = new Random();

        public RoomManager(ILogger log) { _log = log; }

        public int RoomCount => _rooms.Count;
        public int PlayerCount => _rooms.Values.Sum(r => r.MemberCount);

        public void Create(ClientConnection c)
        {
            Leave(c);
            string code;
            lock (_random)
            {
                const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no 0/O/1/I confusion
                do code = new string(Enumerable.Range(0, 5).Select(_ => alphabet[_random.Next(alphabet.Length)]).ToArray());
                while (_rooms.ContainsKey(code));
            }
            var room = new Room(code, this, _log);
            _rooms[code] = room;
            _log?.LogInformation("Room {Code} created by {Name}#{Id}", code, c.Name, c.Id);
            room.Add(c);
        }

        public void Join(ClientConnection c, string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (!_rooms.TryGetValue(code, out var room))
            {
                c.Send(Wire.Error($"ルーム {code} が見つかりません"));
                return;
            }
            if (c.Room == room) return;
            Leave(c);
            room.Add(c);
        }

        public void Leave(ClientConnection c)
        {
            var room = c.Room;
            if (room == null) return;
            room.Remove(c);
        }

        internal void Close(Room room)
        {
            _rooms.TryRemove(room.Code, out _);
            _log?.LogInformation("Room {Code} closed", room.Code);
        }
    }

    /// <summary>A lobby that becomes a match. All state changes happen under _lock.</summary>
    public sealed class Room
    {
        public const int MaxMembers = 12;

        public readonly string Code;
        private readonly RoomManager _manager;
        private readonly ILogger _log;
        private readonly object _lock = new object();
        private readonly List<(ClientConnection Conn, LobbyPlayer Slot)> _members = new List<(ClientConnection, LobbyPlayer)>();
        private int _hostId;
        private RoomPhase _phase = RoomPhase.Lobby;
        private AiSkill _skill = AiSkill.Normal;
        private Match _match;
        private CancellationTokenSource _loopCts;
        private bool _closed;

        public Room(string code, RoomManager manager, ILogger log)
        {
            Code = code;
            _manager = manager;
            _log = log;
        }

        public int MemberCount { get { lock (_lock) return _members.Count; } }

        public void Add(ClientConnection c)
        {
            lock (_lock)
            {
                if (_closed) { c.Send(Wire.Error("ルームは閉じられました")); return; }
                if (_members.Count >= MaxMembers) { c.Send(Wire.Error("ルームが満員です")); return; }
                var (team, role) = PickFreeSlot();
                var slot = new LobbyPlayer { Id = c.Id, Name = c.Name, Team = team, Role = role };
                _members.Add((c, slot));
                c.Room = this;
                if (_hostId == 0) _hostId = c.Id;

                if (_phase == RoomPhase.InMatch && _match != null)
                {
                    // Late join: take over an AI unit of the chosen role.
                    _match.AddPlayer(new PlayerInfo { Id = c.Id, Name = c.Name, Team = team, Role = role });
                    c.Send(Wire.MatchStarted(team, role));
                }
                BroadcastState();
            }
        }

        public void Remove(ClientConnection c)
        {
            lock (_lock)
            {
                int idx = _members.FindIndex(m => m.Conn == c);
                if (idx < 0) return;
                _members.RemoveAt(idx);
                c.Room = null;
                _match?.RemovePlayer(c.Id);
                if (_hostId == c.Id) _hostId = _members.Count > 0 ? _members[0].Conn.Id : 0;
                if (_members.Count == 0)
                {
                    _closed = true;
                    _loopCts?.Cancel();
                    _manager.Close(this);
                    return;
                }
                BroadcastState();
            }
        }

        private int CountIn(Team t, Role r) => _members.Count(m => m.Slot.Team == t && m.Slot.Role == r);

        private (Team, Role) PickFreeSlot()
        {
            // Balance teams first, then fill roles in a sensible order.
            var order = new[] { Role.Fleet, Role.Submarine, Role.Air };
            var teams = _members.Count(m => m.Slot.Team == Team.Blue) <= _members.Count(m => m.Slot.Team == Team.Red)
                ? new[] { Team.Blue, Team.Red } : new[] { Team.Red, Team.Blue };
            foreach (var t in teams)
                foreach (var r in order)
                    if (CountIn(t, r) < Scenario.Capacity(r)) return (t, r);
            return (Team.Blue, Role.Fleet);
        }

        public void SelectSlot(ClientConnection c, Team team, Role role)
        {
            lock (_lock)
            {
                if (_phase == RoomPhase.InMatch) { c.Send(Wire.Error("試合中は変更できません")); return; }
                int idx = _members.FindIndex(m => m.Conn == c);
                if (idx < 0) return;
                var cur = _members[idx].Slot;
                if (cur.Team == team && cur.Role == role) return;
                if (CountIn(team, role) >= Scenario.Capacity(role)) { c.Send(Wire.Error("その役割は埋まっています")); return; }
                cur.Team = team;
                cur.Role = role;
                _members[idx] = (c, cur);
                BroadcastState();
            }
        }

        public void Start(ClientConnection c, AiSkill skill)
        {
            lock (_lock)
            {
                if (c.Id != _hostId) { c.Send(Wire.Error("ホストのみ開始できます")); return; }
                if (_phase == RoomPhase.InMatch) return;
                _skill = skill;
                uint seed = (uint)Environment.TickCount;
                _match = new Match(seed, _members.Select(m => new PlayerInfo { Id = m.Slot.Id, Name = m.Slot.Name, Team = m.Slot.Team, Role = m.Slot.Role }), skill);
                _phase = RoomPhase.InMatch;
                foreach (var m in _members) m.Conn.Send(Wire.MatchStarted(m.Slot.Team, m.Slot.Role));
                BroadcastState();
                _loopCts = new CancellationTokenSource();
                var token = _loopCts.Token;
                _ = Task.Run(() => MatchLoop(token));
                _log?.LogInformation("Room {Code}: match started with {N} players ({Skill})", Code, _members.Count, skill);
            }
        }

        public void SetInput(ClientConnection c, ControlInput input)
        {
            lock (_lock)
            {
                if (_phase != RoomPhase.InMatch) return;
                _match?.SetInput(c.Id, input);
            }
        }

        private async Task MatchLoop(CancellationToken ct)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Specs.TickDt));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double simulated = 0;
            float endedFor = 0;
            try
            {
                while (await timer.WaitForNextTickAsync(ct))
                {
                    lock (_lock)
                    {
                        if (_match == null) return;
                        // Catch up if the OS timer slipped, but never spiral.
                        int steps = 0;
                        while (simulated + Specs.TickDt <= clock.Elapsed.TotalSeconds && steps++ < 4)
                        {
                            simulated += Specs.TickDt;
                            _match.Tick();
                            if (_match.World.Tick % Protocol.SnapshotEveryTicks == 0) SendSnapshots();
                        }
                        if (clock.Elapsed.TotalSeconds - simulated > 1.0) simulated = clock.Elapsed.TotalSeconds;

                        if (_match.World.Phase == MatchPhase.Ended)
                        {
                            endedFor += Specs.TickDt * steps;
                            if (endedFor > 12f)
                            {
                                _phase = RoomPhase.Lobby;
                                _match = null;
                                BroadcastState();
                                return;
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException) { }
        }

        private void SendSnapshots()
        {
            for (int t = 0; t < 2; t++)
            {
                var team = (Team)t;
                var events = _match.TakeTeamEvents(team);
                foreach (var m in _members)
                {
                    if (m.Slot.Team != team) continue;
                    var p = _match.GetPlayer(m.Conn.Id);
                    m.Conn.Send(Wire.SnapshotMsg(_match.BuildSnapshot(team, p, events)));
                }
            }
        }

        private void BroadcastState()
        {
            var msg = new RoomStateMsg { Code = Code, HostId = _hostId, Phase = _phase, Skill = _skill };
            foreach (var m in _members) msg.Players.Add(m.Slot);
            var bytes = Wire.RoomState(msg);
            foreach (var m in _members) m.Conn.Send(bytes);
        }
    }
}
