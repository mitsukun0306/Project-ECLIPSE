using System;
using System.IO;
using Eclipse.Core;
using UnityEngine;

namespace Eclipse.Client
{
    public enum NetPhase { Connecting, Connected, InRoom, InMatch, Disconnected }

    /// <summary>
    /// Online session: lobby + match against the dedicated server. Snapshots are buffered
    /// and rendered InterpolationDelay behind the estimated server clock.
    /// </summary>
    public sealed class NetSession : IGameSession
    {
        public const float InterpolationDelay = 0.15f;
        private const float InputSendInterval = 1f / 30f;

        private readonly IWebSocketClient _socket;
        private readonly string _name;
        private bool _helloSent;
        private float _inputTimer;
        private ControlInput _input = ControlInput.Neutral;
        private bool _pendingFire, _pendingFlare;
        private uint _seq;
        private float _serverClock = -1f;   // estimated current snapshot time
        private float _pingTimer;

        public NetPhase Phase { get; private set; } = NetPhase.Connecting;
        public string LastError { get; private set; }
        public int PlayerId { get; private set; }
        public RoomStateMsg Room { get; private set; }
        public float RoundTripMs { get; private set; }
        public bool IsHost => Room != null && Room.HostId == PlayerId;

        public bool IsOnline => true;
        public Team LocalTeam { get; private set; }
        public Role LocalRole { get; private set; }
        public int LocalPlayerId => PlayerId;
        public SnapshotBuffer Buffer { get; } = new SnapshotBuffer();
        public bool Paused { get => false; set { } }
        public event Action<Snapshot> SnapshotReceived;
        public event Action MatchStarted;

        public float RenderTime => _serverClock < 0 ? 0f : _serverClock - InterpolationDelay;

        public NetSession(string url, string playerName)
        {
            _name = playerName;
            _socket = WebSocketFactory.Connect(url);
        }

        public void CreateRoom() => _socket.Send(Wire.CreateRoom());
        public void JoinRoom(string code) => _socket.Send(Wire.JoinRoom(code));
        public void SelectSlot(Team t, Role r) => _socket.Send(Wire.SelectSlot(t, r));
        public void StartMatch(AiSkill skill) => _socket.Send(Wire.StartMatch(skill));

        public void LeaveRoom()
        {
            _socket.Send(Wire.LeaveRoom());
            Room = null;
            Phase = NetPhase.Connected;
            Buffer.Clear();
        }

        public void SendInput(ControlInput input)
        {
            // Latch one-shot buttons so a press between two sends is never lost.
            _pendingFire |= input.Fire;
            _pendingFlare |= input.Flare;
            _input = input;
        }

        public void Update(float dt)
        {
            switch (_socket.State)
            {
                case SocketState.Open:
                    if (!_helloSent) { _socket.Send(Wire.Hello(_name)); _helloSent = true; }
                    break;
                case SocketState.Failed:
                case SocketState.Closed:
                    if (Phase != NetPhase.Disconnected)
                    {
                        LastError = _socket.Error ?? (Phase == NetPhase.Connecting ? "サーバーに接続できません" : "サーバーとの接続が切れました");
                        Phase = NetPhase.Disconnected;
                    }
                    return;
            }

            while (_socket.TryReceive(out var data))
            {
                try { Handle(data); }
                catch (Exception e) when (e is EndOfStreamException || e is IOException)
                {
                    Debug.LogWarning("[ECLIPSE] Malformed server message: " + e.Message);
                }
            }

            if (_serverClock >= 0)
            {
                _serverClock += dt;
                var latest = Buffer.Latest;
                if (latest != null)
                {
                    // Drift gently toward the newest snapshot; snap if we are far off.
                    float err = latest.Time - _serverClock;
                    if (Mathf.Abs(err) > 0.5f) _serverClock = latest.Time;
                    else _serverClock += err * Mathf.Min(1f, dt * 2f);
                }
            }

            if (Phase == NetPhase.InMatch)
            {
                _inputTimer += dt;
                if (_inputTimer >= InputSendInterval)
                {
                    _inputTimer = 0;
                    var i = _input;
                    i.Fire = _input.Fire || _pendingFire;
                    i.Flare = _pendingFlare;
                    i.Seq = ++_seq;
                    _pendingFire = false;
                    _pendingFlare = false;
                    _socket.Send(Wire.Input(i));
                }
            }

            _pingTimer -= dt;
            if (_pingTimer <= 0 && Phase != NetPhase.Connecting)
            {
                _pingTimer = 2f;
                _socket.Send(Wire.Ping(Time.realtimeSinceStartup));
            }
        }

        private void Handle(byte[] data)
        {
            var r = Wire.Open(data, out var type);
            switch (type)
            {
                case MsgType.Welcome:
                    r.ReadInt32(); // protocol version
                    PlayerId = r.ReadInt32();
                    Phase = NetPhase.Connected;
                    break;
                case MsgType.RoomState:
                    Room = Wire.ReadRoomState(r);
                    foreach (var p in Room.Players)
                        if (p.Id == PlayerId) { LocalTeam = p.Team; LocalRole = p.Role; }
                    if (Room.Phase != RoomPhase.InMatch) { Phase = NetPhase.InRoom; }
                    else if (Phase != NetPhase.InMatch) Phase = NetPhase.InRoom; // wait for MatchStarted
                    break;
                case MsgType.MatchStarted:
                    LocalTeam = (Team)r.ReadByte();
                    LocalRole = (Role)r.ReadByte();
                    Buffer.Clear();
                    _serverClock = -1;
                    Phase = NetPhase.InMatch;
                    MatchStarted?.Invoke();
                    break;
                case MsgType.Snapshot:
                {
                    var s = Snapshot.Read(r);
                    if (_serverClock < 0) _serverClock = s.Time;
                    Buffer.Add(s);
                    SnapshotReceived?.Invoke(s);
                    break;
                }
                case MsgType.Error:
                    LastError = r.ReadString();
                    break;
                case MsgType.Pong:
                    RoundTripMs = (Time.realtimeSinceStartup - r.ReadSingle()) * 1000f;
                    break;
            }
        }

        public void Dispose()
        {
            _socket.Close();
            _socket.Dispose();
        }
    }
}
