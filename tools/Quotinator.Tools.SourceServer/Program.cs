using Quotinator.Tools.SourceServer.Endpoints;
using Quotinator.Tools.SourceServer.State;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// `--fixtures <dir>` on the command line arrives as the configuration key "fixtures". Without it there
// is nothing to serve, so the server refuses to start rather than answering 404 to everything.
string fixturesDirectory = Path.GetFullPath(builder.Configuration["fixtures"]
    ?? throw new InvalidOperationException("--fixtures <dir> is required: the directory the served files are read from."));

builder.Services.AddSingleton<SourceServerState>();

WebApplication app = builder.Build();

app.MapSourceServerEndpoints(fixturesDirectory);

app.Run();

/// <summary>Exposes the entry point to <c>WebApplicationFactory</c> in the paired test project.</summary>
public partial class Program;
