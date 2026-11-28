// Browser WebSocket bridge for ECLIPSE WebGL builds. Polled from C# (BrowserWebSocket),
// so no callbacks into managed code are needed.
// States: 0 connecting, 1 open, 2 closed, 3 failed.
var EclipseWebSocketLib = {
  $EclipseWS: { sockets: {}, next: 1 },

  EclipseWS_Create__deps: ['$EclipseWS'],
  EclipseWS_Create: function (urlPtr) {
    var url = UTF8ToString(urlPtr);
    var id = EclipseWS.next++;
    var s = { ws: null, q: [], state: 0 };
    EclipseWS.sockets[id] = s;
    try {
      var ws = new WebSocket(url);
      ws.binaryType = 'arraybuffer';
      ws.onopen = function () { s.state = 1; };
      ws.onmessage = function (e) {
        if (e.data instanceof ArrayBuffer) s.q.push(new Uint8Array(e.data));
      };
      ws.onerror = function () { if (s.state === 0) s.state = 3; };
      ws.onclose = function () { if (s.state !== 3) s.state = 2; };
      s.ws = ws;
    } catch (err) {
      console.error('[ECLIPSE] WebSocket error', err);
      s.state = 3;
    }
    return id;
  },

  EclipseWS_State__deps: ['$EclipseWS'],
  EclipseWS_State: function (id) {
    var s = EclipseWS.sockets[id];
    return s ? s.state : 3;
  },

  EclipseWS_Send__deps: ['$EclipseWS'],
  EclipseWS_Send: function (id, ptr, length) {
    var s = EclipseWS.sockets[id];
    if (!s || !s.ws || s.state !== 1) return;
    s.ws.send(HEAPU8.slice(ptr, ptr + length));
  },

  EclipseWS_NextSize__deps: ['$EclipseWS'],
  EclipseWS_NextSize: function (id) {
    var s = EclipseWS.sockets[id];
    return s && s.q.length > 0 ? s.q[0].length : -1;
  },

  EclipseWS_Receive__deps: ['$EclipseWS'],
  EclipseWS_Receive: function (id, ptr, length) {
    var s = EclipseWS.sockets[id];
    if (!s || s.q.length === 0) return 0;
    var m = s.q.shift();
    var n = Math.min(length, m.length);
    HEAPU8.set(m.subarray(0, n), ptr);
    return n;
  },

  EclipseWS_Close__deps: ['$EclipseWS'],
  EclipseWS_Close: function (id) {
    var s = EclipseWS.sockets[id];
    if (!s) return;
    try { if (s.ws) s.ws.close(); } catch (err) {}
    s.state = 2;
    delete EclipseWS.sockets[id];
  },
};

autoAddDeps(EclipseWebSocketLib, '$EclipseWS');
mergeInto(LibraryManager.library, EclipseWebSocketLib);
