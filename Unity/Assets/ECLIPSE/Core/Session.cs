using System;
using System.Collections.Generic;

namespace Eclipse.Core
{
    /// <summary>
    /// What the presentation layer talks to. Offline play uses LocalSession (simulation runs in
    /// process); online play uses a network session that receives server snapshots. The view
    /// code cannot tell them apart.
    /// </summary>
    public interface IGameSession : IDisposable
    {
        bool IsOnline { get; }
        Team LocalTeam { get; }
        Role LocalRole { get; }
        int LocalPlayerId { get; }
        SnapshotBuffer Buffer { get; }
        /// <summary>Time on the snapshot clock that should be rendered now.</summary>
        float RenderTime { get; }
        /// <summary>Called once per received snapshot (use for events: effects, sounds, kill feed).</summary>
        event Action<Snapshot> SnapshotReceived;
        void SendInput(ControlInput input);
        void Update(float realDeltaTime);
        bool Paused { get; set; }
    }

    /// <summary>Keeps recent snapshots and finds the pair that brackets a render time.</summary>
    public sealed class SnapshotBuffer
    {
        private readonly List<Snapshot> _items = new List<Snapshot>();
        public int Capacity = 32;

        public Snapshot Latest => _items.Count > 0 ? _items[_items.Count - 1] : null;
        public int Count => _items.Count;

        public void Add(Snapshot s)
        {
            if (_items.Count > 0 && s.Time <= _items[_items.Count - 1].Time) return; // late / duplicate
            _items.Add(s);
            if (_items.Count > Capacity) _items.RemoveAt(0);
        }

        public void Clear() => _items.Clear();

        /// <summary>
        /// Returns snapshots a and b with a.Time &lt;= t &lt;= b.Time and the blend factor.
        /// Clamps to the ends when t is outside the buffered range (no extrapolation).
        /// </summary>
        public bool Sample(float t, out Snapshot a, out Snapshot b, out float alpha)
        {
            a = b = null;
            alpha = 0;
            if (_items.Count == 0) return false;
            if (_items.Count == 1 || t <= _items[0].Time)
            {
                a = b = _items[0];
                return true;
            }
            for (int i = _items.Count - 1; i > 0; i--)
            {
                var lo = _items[i - 1];
                if (lo.Time <= t)
                {
                    a = lo;
                    b = _items[i];
                    float span = b.Time - a.Time;
                    alpha = span > 1e-5f ? MathX.Clamp01((t - a.Time) / span) : 1f;
                    return true;
                }
            }
            a = b = _items[0];
            return true;
        }
    }

    /// <summary>Offline battle against the AI. Fixed-step simulation driven by real time.</summary>
    public sealed class LocalSession : IGameSession
    {
        public const int LocalId = 1;
        public readonly Match Match;
        private readonly PlayerInfo _player;
        private float _accumulator;
        private ControlInput _input = ControlInput.Neutral;

        public bool IsOnline => false;
        public Team LocalTeam => _player.Team;
        public Role LocalRole => _player.Role;
        public int LocalPlayerId => LocalId;
        public SnapshotBuffer Buffer { get; } = new SnapshotBuffer();
        public bool Paused { get; set; }
        public event Action<Snapshot> SnapshotReceived;

        /// <param name="spectator">Watch an all-AI battle (title screen) instead of commanding a unit.</param>
        public LocalSession(Team team, Role role, AiSkill skill, string name, uint seed, bool spectator = false)
        {
            _player = new PlayerInfo { Id = LocalId, Name = name, Team = team, Role = role };
            Match = new Match(seed, spectator ? new PlayerInfo[0] : new[] { _player }, skill);
            var u = Match.World.GetUnit(_player.UnitId);
            if (u != null) _input = u.Input;
            Publish();
        }

        // Render exactly one tick behind the newest state so we always interpolate.
        public float RenderTime => Match.World.Time - Specs.TickDt + _accumulator;

        public void SendInput(ControlInput input) => _input = input;

        public void Update(float realDeltaTime)
        {
            if (Paused) return;
            _accumulator += MathF.Min(realDeltaTime, 0.25f);
            int guard = 0;
            while (_accumulator >= Specs.TickDt && guard++ < 8)
            {
                _accumulator -= Specs.TickDt;
                Match.SetInput(LocalId, _input);
                Match.Tick();
                Publish();
            }
            if (_accumulator > Specs.TickDt) _accumulator = Specs.TickDt; // we fell behind; drop time
        }

        private void Publish()
        {
            var s = Match.BuildSnapshot(_player.Team, _player, Match.TakeTeamEvents(_player.Team));
            Buffer.Add(s);
            SnapshotReceived?.Invoke(s);
        }

        public void Dispose() { }
    }
}
