using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Eclipse.Core
{
    /// <summary>
    /// Wire protocol between game clients and the dedicated server. Every WebSocket binary
    /// frame is one message: [byte type][payload]. Little-endian, strings length-prefixed UTF-8.
    /// </summary>
    public static class Protocol
    {
        public const int Version = 1;
        public const int MaxNameLength = 16;
        public const int SnapshotEveryTicks = 2; // 15 Hz snapshots on a 30 Hz simulation
    }

    public enum MsgType : byte
    {
        // client -> server
        Hello = 1,
        CreateRoom = 2,
        JoinRoom = 3,
        SelectSlot = 4,
        StartMatch = 5,
        Input = 6,
        LeaveRoom = 7,
        Ping = 8,

        // server -> client
        Welcome = 101,
        RoomState = 102,
        MatchStarted = 103,
        Snapshot = 104,
        Error = 105,
        Pong = 106,
    }

    public enum RoomPhase : byte { Lobby = 0, InMatch = 1, Finished = 2 }

    public struct LobbyPlayer
    {
        public int Id;
        public string Name;
        public Team Team;
        public Role Role;
    }

    public sealed class RoomStateMsg
    {
        public string Code = "";
        public int HostId;
        public RoomPhase Phase;
        public AiSkill Skill;
        public List<LobbyPlayer> Players = new List<LobbyPlayer>();
    }

    public static class Wire
    {
        public static void Write(BinaryWriter w, Vec3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        public static Vec3 ReadVec3(BinaryReader r) => new Vec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        public static byte[] Build(MsgType type, Action<BinaryWriter> body = null)
        {
            using var ms = new MemoryStream(256);
            using (var w = new BinaryWriter(ms, Encoding.UTF8, true))
            {
                w.Write((byte)type);
                body?.Invoke(w);
            }
            return ms.ToArray();
        }

        public static BinaryReader Open(byte[] data, out MsgType type)
        {
            var r = new BinaryReader(new MemoryStream(data, false), Encoding.UTF8);
            type = (MsgType)r.ReadByte();
            return r;
        }

        // ---------------------------------------------------------------- client messages

        public static byte[] Hello(string name) => Build(MsgType.Hello, w => { w.Write(Protocol.Version); w.Write(SanitizeName(name)); });
        public static byte[] CreateRoom() => Build(MsgType.CreateRoom);
        public static byte[] JoinRoom(string code) => Build(MsgType.JoinRoom, w => w.Write((code ?? "").Trim().ToUpperInvariant()));
        public static byte[] SelectSlot(Team team, Role role) => Build(MsgType.SelectSlot, w => { w.Write((byte)team); w.Write((byte)role); });
        public static byte[] StartMatch(AiSkill skill) => Build(MsgType.StartMatch, w => w.Write((byte)skill));
        public static byte[] LeaveRoom() => Build(MsgType.LeaveRoom);
        public static byte[] Ping(float clientTime) => Build(MsgType.Ping, w => w.Write(clientTime));

        public static byte[] Input(ControlInput i) => Build(MsgType.Input, w => WriteInput(w, i));

        public static void WriteInput(BinaryWriter w, ControlInput i)
        {
            w.Write(i.Seq);
            w.Write(i.Throttle); w.Write(i.Rudder); w.Write(i.Pitch); w.Write(i.Roll); w.Write(i.OrderedDepth);
            Write(w, i.AimPoint); Write(w, i.AimDir);
            byte flags = (byte)((i.SteerToAim ? 1 : 0) | (i.Fire ? 2 : 0) | (i.Flare ? 4 : 0));
            w.Write(flags); w.Write(i.Weapon); w.Write(i.LockTargetId);
        }

        public static ControlInput ReadInput(BinaryReader r)
        {
            var i = new ControlInput
            {
                Seq = r.ReadUInt32(),
                Throttle = r.ReadSingle(), Rudder = r.ReadSingle(), Pitch = r.ReadSingle(), Roll = r.ReadSingle(),
                OrderedDepth = r.ReadSingle(), AimPoint = ReadVec3(r), AimDir = ReadVec3(r),
            };
            byte flags = r.ReadByte();
            i.SteerToAim = (flags & 1) != 0; i.Fire = (flags & 2) != 0; i.Flare = (flags & 4) != 0;
            i.Weapon = r.ReadByte(); i.LockTargetId = r.ReadInt32();
            return i;
        }

        // ---------------------------------------------------------------- server messages

        public static byte[] Welcome(int playerId) => Build(MsgType.Welcome, w => { w.Write(Protocol.Version); w.Write(playerId); });
        public static byte[] Error(string text) => Build(MsgType.Error, w => w.Write(text ?? ""));
        public static byte[] Pong(float clientTime, float serverTime) => Build(MsgType.Pong, w => { w.Write(clientTime); w.Write(serverTime); });
        public static byte[] MatchStarted(Team team, Role role) => Build(MsgType.MatchStarted, w => { w.Write((byte)team); w.Write((byte)role); });
        public static byte[] SnapshotMsg(Snapshot s) => Build(MsgType.Snapshot, s.Write);

        public static byte[] RoomState(RoomStateMsg m) => Build(MsgType.RoomState, w =>
        {
            w.Write(m.Code); w.Write(m.HostId); w.Write((byte)m.Phase); w.Write((byte)m.Skill);
            w.Write((byte)m.Players.Count);
            foreach (var p in m.Players) { w.Write(p.Id); w.Write(p.Name ?? ""); w.Write((byte)p.Team); w.Write((byte)p.Role); }
        });

        public static RoomStateMsg ReadRoomState(BinaryReader r)
        {
            var m = new RoomStateMsg { Code = r.ReadString(), HostId = r.ReadInt32(), Phase = (RoomPhase)r.ReadByte(), Skill = (AiSkill)r.ReadByte() };
            int n = r.ReadByte();
            for (int i = 0; i < n; i++)
                m.Players.Add(new LobbyPlayer { Id = r.ReadInt32(), Name = r.ReadString(), Team = (Team)r.ReadByte(), Role = (Role)r.ReadByte() });
            return m;
        }

        public static string SanitizeName(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in (name ?? "").Trim())
            {
                if (char.IsControl(c)) continue;
                sb.Append(c);
                if (sb.Length >= Protocol.MaxNameLength) break;
            }
            return sb.Length == 0 ? "Player" : sb.ToString();
        }
    }
}
