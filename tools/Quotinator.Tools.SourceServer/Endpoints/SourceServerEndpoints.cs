using Quotinator.Tools.SourceServer.Enums;
using Quotinator.Tools.SourceServer.Models;
using Quotinator.Tools.SourceServer.State;

namespace Quotinator.Tools.SourceServer.Endpoints;

/// <summary>The served path and the control endpoints (#462).</summary>
public static class SourceServerEndpoints
{
    /// <summary>The body answered in <see cref="SourceServerMode.Unusable"/>: <c>200</c>, and not JSON at all.</summary>
    public const string UnusableBody = "This is not quote JSON.";

    /// <summary>Maps <c>GET /sources/{file}</c>, <c>GET</c>/<c>POST /control/mode</c> and <c>GET /control/requests</c>.</summary>
    /// <param name="app">The application to map them on.</param>
    /// <param name="fixturesDirectory">The directory the served files are read from.</param>
    public static void MapSourceServerEndpoints(this WebApplication app, string fixturesDirectory)
    {
        app.MapGet("/sources/{file}", (string file, HttpRequest request, SourceServerState state) =>
        {
            state.Record(request);

            ModeResponse mode = state.GetMode();
            return mode.Mode switch
            {
                SourceServerMode.Status   => Results.StatusCode(mode.Status!.Value),
                SourceServerMode.Unusable => Results.Text(UnusableBody, "text/plain"),
                _                         => ServeFixture(fixturesDirectory, file),
            };
        });

        app.MapGet("/control/mode", (SourceServerState state) => Results.Ok(state.GetMode()));

        app.MapPost("/control/mode", (ModeRequest request, SourceServerState state) =>
            request.Mode == SourceServerMode.Status && request.Status is not (>= 100 and <= 599)
                ? Results.BadRequest("mode \"status\" needs a \"status\" between 100 and 599")
                : Results.Ok(state.SetMode(request.Mode, request.Status)));

        app.MapGet("/control/requests", (SourceServerState state) => Results.Ok(state.GetRequests()));
    }

    // Only a bare file name directly inside the fixture directory is served; anything naming a path is
    // treated as unknown rather than resolved, so a request can never read outside that directory.
    private static IResult ServeFixture(string fixturesDirectory, string file)
    {
        if (file != Path.GetFileName(file) || file is "." or "..")
            return Results.NotFound();

        string path = Path.Combine(fixturesDirectory, file);
        return File.Exists(path)
            ? Results.File(path, "application/json")
            : Results.NotFound();
    }
}
