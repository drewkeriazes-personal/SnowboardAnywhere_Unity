using System;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.BuildIt
{
    /// <summary>
    /// The Build it companion service: a maintainer runs it beside the game, and the game's resort picker asks it to
    /// search OpenSkiData, start a build and say how the builds are going.
    ///   dotnet run --project dotnet/SnowboardAnywhere.BuildIt [-- --port N]
    /// It listens on this PC only (127.0.0.1), on the game's default port unless --port or SBA_BUILDIT_PORT says otherwise.
    /// </summary>
    public static class Program
    {
        public static async Task<int> Main(string[] args)
        {
            Func<string, string> env = Environment.GetEnvironmentVariable;
            int at = Array.IndexOf(args, "--port");
            string asked = at >= 0 && at + 1 < args.Length ? args[at + 1] : env("SBA_BUILDIT_PORT");
            int port = new Uri(BuildItClient.DefaultUrl).Port;
            bool given = !string.IsNullOrWhiteSpace(asked);
            if (given && !(int.TryParse(asked, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port > 0 && port < 65536))
            {
                Console.Error.WriteLine($"the port is not a number from 1 to 65535: {asked}");
                return 2;
            }
            var verifier = new FirebaseVerifier(FirebaseVerifier.DefaultKeyPath(env));
            var service = new ResortService(new ServiceOptions { Verifier = verifier });
            await using var app = Listen(service, port);
            await app.StartAsync();
            Console.WriteLine($"Build it service on {string.Join(", ", app.Urls)} (Ctrl+C stops it)");
            Console.WriteLine($"  MapPacker clone: {service.MapPackerDir}");
            string missing = verifier.Configured ? "" : " (missing: every route answers 503)";
            Console.WriteLine($"  Firebase Admin key: {verifier.KeyPath}{missing}");
            await app.WaitForShutdownAsync();
            return 0;
        }

        /// <summary>The service on a loopback port (0: any free one, for the tests). Start it, then read its Urls.</summary>
        public static WebApplication Listen(ResortService service, int port)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
            builder.Logging.SetMinimumLevel(LogLevel.Warning);
            var app = builder.Build();
            app.Run(async context =>
            {
                var request = context.Request;
                var reply = await service.Handle(new ServiceRequest
                {
                    Method = request.Method,
                    Path = request.Path.Value,
                    Query = request.Query.TryGetValue("q", out var q) ? q.ToString() : null,
                    Origin = request.Headers.Origin,
                    Host = request.Host.Value,
                    Authorization = request.Headers.Authorization,
                    Body = request.Body,
                });
                context.Response.StatusCode = reply.Status;
                context.Response.ContentType = reply.ContentType;
                context.Response.Headers.CacheControl = "no-store";
                await context.Response.WriteAsync(reply.Body);
            });
            return app;
        }
    }
}
