WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
WebApplication app = builder.Build();

app.Run();

/// <summary>Exposes the entry point to <c>WebApplicationFactory</c> in the paired test project.</summary>
public partial class Program;
