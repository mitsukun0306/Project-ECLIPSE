using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace Eclipse.Server
{
    /// <summary>Static hosting rules for Unity WebGL output (pre-compressed .br / .gz files).</summary>
    public static class WebGlHosting
    {
        public static StaticFileOptions StaticFileOptions(IFileProvider files)
        {
            var types = new FileExtensionContentTypeProvider();
            types.Mappings[".data"] = "application/octet-stream";
            types.Mappings[".wasm"] = "application/wasm";
            types.Mappings[".symbols.json"] = "application/octet-stream";
            types.Mappings[".br"] = "application/octet-stream";
            types.Mappings[".gz"] = "application/octet-stream";
            types.Mappings[".unityweb"] = "application/octet-stream";

            return new StaticFileOptions
            {
                FileProvider = files,
                ContentTypeProvider = types,
                ServeUnknownFileTypes = false,
                OnPrepareResponse = ctx =>
                {
                    string name = ctx.File.Name;
                    var headers = ctx.Context.Response.Headers;
                    string inner = null;
                    if (name.EndsWith(".br")) { headers["Content-Encoding"] = "br"; inner = name.Substring(0, name.Length - 3); }
                    else if (name.EndsWith(".gz")) { headers["Content-Encoding"] = "gzip"; inner = name.Substring(0, name.Length - 3); }
                    if (inner != null)
                    {
                        if (inner.EndsWith(".wasm")) headers["Content-Type"] = "application/wasm";
                        else if (inner.EndsWith(".js")) headers["Content-Type"] = "application/javascript";
                        else headers["Content-Type"] = "application/octet-stream";
                    }
                    headers["Cache-Control"] = name.EndsWith(".html") ? "no-cache" : "public, max-age=3600";
                },
            };
        }
    }
}
