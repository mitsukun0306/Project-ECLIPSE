using System;
using System.IO;
using System.Net.WebSockets;
using Eclipse.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// ECLIPSE dedicated server.
//   ws://<host>:<port>/ws   game protocol (binary frames, see Core/Protocol.cs)
//   http://<host>:<port>/   optional: serves a Unity WebGL build (ECLIPSE_WEBGL_DIR)
var builder = WebApplication.CreateBuilder(args);
string port = Environment.GetEnvironmentVariable("PORT") ?? "8787";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
builder.Logging.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; });

var app = builder.Build();
var log = app.Services.GetService(typeof(ILogger<RoomManager>)) as ILogger<RoomManager>;
var rooms = new RoomManager(log);

app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

app.Map("/ws", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
    var conn = new ClientConnection(socket, rooms, log);
    await conn.RunAsync(context.RequestAborted);
});

app.MapGet("/healthz", () => Results.Text($"ok rooms={rooms.RoomCount} players={rooms.PlayerCount}"));

string webgl = Environment.GetEnvironmentVariable("ECLIPSE_WEBGL_DIR") ?? Path.Combine(AppContext.BaseDirectory, "wwwroot");
if (Directory.Exists(webgl))
{
    var files = new PhysicalFileProvider(Path.GetFullPath(webgl));
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(WebGlHosting.StaticFileOptions(files));
    log?.LogInformation("Serving WebGL build from {Dir}", webgl);
}

log?.LogInformation("ECLIPSE server listening on port {Port} (protocol v{Version})", port, Eclipse.Core.Protocol.Version);
app.Run();
