using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Eclipse.Client
{
    public enum SocketState { Connecting, Open, Closed, Failed }

    /// <summary>
    /// Binary WebSocket client polled from the main thread. Native platforms use
    /// System.Net.WebSockets; WebGL goes through the browser WebSocket via a .jslib plugin.
    /// </summary>
    public interface IWebSocketClient : IDisposable
    {
        SocketState State { get; }
        string Error { get; }
        void Send(byte[] data);
        /// <summary>Dequeues received binary messages (call every frame).</summary>
        bool TryReceive(out byte[] data);
        void Close();
    }

    public static class WebSocketFactory
    {
        public static IWebSocketClient Connect(string url)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return new BrowserWebSocket(url);
#else
            return new NativeWebSocket(url);
#endif
        }
    }

    public sealed class NativeWebSocket : IWebSocketClient
    {
        private readonly ClientWebSocket _ws = new ClientWebSocket();
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly ConcurrentQueue<byte[]> _inbox = new ConcurrentQueue<byte[]>();
        private readonly BlockingCollection<byte[]> _outbox = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>(), 256);
        private volatile SocketState _state = SocketState.Connecting;
        private volatile string _error;

        public SocketState State => _state;
        public string Error => _error;

        public NativeWebSocket(string url)
        {
            _ = Run(url);
        }

        private async Task Run(string url)
        {
            try
            {
                await _ws.ConnectAsync(new Uri(url), _cts.Token);
                _state = SocketState.Open;
                _ = Task.Run(SendLoop);
                var buf = new byte[1 << 16];
                var assembled = new List<byte>(4096);
                while (_ws.State == WebSocketState.Open && !_cts.IsCancellationRequested)
                {
                    assembled.Clear();
                    WebSocketReceiveResult r;
                    do
                    {
                        r = await _ws.ReceiveAsync(new ArraySegment<byte>(buf), _cts.Token);
                        if (r.MessageType == WebSocketMessageType.Close) break;
                        for (int i = 0; i < r.Count; i++) assembled.Add(buf[i]);
                    } while (!r.EndOfMessage);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    if (r.MessageType == WebSocketMessageType.Binary) _inbox.Enqueue(assembled.ToArray());
                }
                _state = SocketState.Closed;
            }
            catch (Exception e)
            {
                if (_state != SocketState.Closed)
                {
                    _error = e.Message;
                    _state = _state == SocketState.Open ? SocketState.Closed : SocketState.Failed;
                }
            }
        }

        private async Task SendLoop()
        {
            try
            {
                foreach (var msg in _outbox.GetConsumingEnumerable(_cts.Token))
                {
                    if (_ws.State != WebSocketState.Open) break;
                    await _ws.SendAsync(new ArraySegment<byte>(msg), WebSocketMessageType.Binary, true, _cts.Token);
                }
            }
            catch (Exception e)
            {
                if (!_cts.IsCancellationRequested) { _error = e.Message; _state = SocketState.Closed; }
            }
        }

        public void Send(byte[] data)
        {
            if (_state == SocketState.Open && !_outbox.IsAddingCompleted) _outbox.TryAdd(data);
        }

        public bool TryReceive(out byte[] data) => _inbox.TryDequeue(out data);

        public void Close()
        {
            if (_state == SocketState.Closed) return;
            _state = SocketState.Closed;
            try
            {
                _outbox.CompleteAdding();
                if (_ws.State == WebSocketState.Open)
                    _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
            }
            catch (Exception) { }
            _cts.Cancel();
        }

        public void Dispose()
        {
            Close();
            _ws.Dispose();
        }
    }

    /// <summary>Browser WebSocket for WebGL builds (see Plugins/WebGL/EclipseWebSocket.jslib).</summary>
    public sealed class BrowserWebSocket : IWebSocketClient
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int EclipseWS_Create(string url);
        [DllImport("__Internal")] private static extern int EclipseWS_State(int id);
        [DllImport("__Internal")] private static extern void EclipseWS_Send(int id, byte[] data, int length);
        [DllImport("__Internal")] private static extern int EclipseWS_NextSize(int id);
        [DllImport("__Internal")] private static extern int EclipseWS_Receive(int id, byte[] buffer, int length);
        [DllImport("__Internal")] private static extern void EclipseWS_Close(int id);
#else
        private static int EclipseWS_Create(string url) => -1;
        private static int EclipseWS_State(int id) => 3;
        private static void EclipseWS_Send(int id, byte[] data, int length) { }
        private static int EclipseWS_NextSize(int id) => -1;
        private static int EclipseWS_Receive(int id, byte[] buffer, int length) => 0;
        private static void EclipseWS_Close(int id) { }
#endif
        private readonly int _id;
        private bool _closed;

        public BrowserWebSocket(string url)
        {
            _id = EclipseWS_Create(url);
        }

        // jslib states: 0 connecting, 1 open, 2 closing/closed, 3 failed
        public SocketState State
        {
            get
            {
                if (_closed) return SocketState.Closed;
                switch (EclipseWS_State(_id))
                {
                    case 0: return SocketState.Connecting;
                    case 1: return SocketState.Open;
                    case 2: return SocketState.Closed;
                    default: return SocketState.Failed;
                }
            }
        }

        public string Error => State == SocketState.Failed ? "接続できませんでした" : null;

        public void Send(byte[] data)
        {
            if (!_closed) EclipseWS_Send(_id, data, data.Length);
        }

        public bool TryReceive(out byte[] data)
        {
            data = null;
            int size = EclipseWS_NextSize(_id);
            if (size < 0) return false;
            data = new byte[size];
            EclipseWS_Receive(_id, data, size);
            return true;
        }

        public void Close()
        {
            if (_closed) return;
            _closed = true;
            EclipseWS_Close(_id);
        }

        public void Dispose() => Close();
    }
}
