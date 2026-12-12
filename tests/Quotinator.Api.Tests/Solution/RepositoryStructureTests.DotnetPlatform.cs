using System.Xml.Linq;

namespace Quotinator.Api.Tests.Solution;

/// <summary>
/// #534: every project, the CI build and the Docker image use one .NET release, .NET 11. Before #534 the
/// projects targeted .NET 10, CI and the image built with .NET 10's SDK, the development machine with .NET 11's,
/// and packages came from both, so a build gave different warnings depending on where it ran.
/// </summary>
/// <remarks>
/// These read the files as text. That the image built from them actually starts and serves is proven by the
/// T2 suite, not here.
/// </remarks>
public partial class RepositoryStructureTests
{
    private const string Net11TargetFramework = "net11.0";
    private const string Net11SdkImage = "mcr.microsoft.com/dotnet/sdk:11.0";
    private const string Net11RuntimeImage = "mcr.microsoft.com/dotnet/aspnet:11.0";
    private const string Net11SdkVersion = "11.x";

    /// <summary>
    /// Every project under <c>src/</c>, <c>tests/</c> and <c>tools/</c> targets <c>net11.0</c>, and only that.
    /// </summary>
    [TestMethod]
    public void EveryProject_TargetsNet11()
    {
        List<string> projectFiles = FindProjectFiles();
        Assert.IsNotEmpty(projectFiles, "No .csproj files found under src/, tests/, or tools/.");

        List<string> failures = [];
        foreach (string file in projectFiles)
        {
            XDocument doc = XDocument.Load(file);
            string relative = Path.GetRelativePath(RepoRoot, file).Replace('\\', '/');

            if (doc.Descendants("TargetFrameworks").Any())
                failures.Add($"  {relative}: declares TargetFrameworks");

            List<string> frameworks = [.. doc.Descendants("TargetFramework").Select(e => e.Value.Trim())];
            if (frameworks.Count != 1 || frameworks[0] != Net11TargetFramework)
                failures.Add($"  {relative}: targets {(frameworks.Count == 0 ? "nothing" : string.Join(", ", frameworks))}");
        }

        Assert.IsEmpty(failures,
            $"Every project must declare exactly one <TargetFramework>{Net11TargetFramework}</TargetFramework>:\n"
            + string.Join("\n", failures));
    }

    /// <summary>
    /// <c>docker/Dockerfile</c> builds on the .NET 11 SDK image and runs on the .NET 11 ASP.NET Core image,
    /// and names no other Microsoft .NET image.
    /// </summary>
    [TestMethod]
    public void Dockerfile_BuildsAndRunsOnDotnet11Images()
    {
        string dockerfile = Path.Combine(RepoRoot, "docker", "Dockerfile");
        Assert.IsTrue(File.Exists(dockerfile), "docker/Dockerfile does not exist.");

        List<(string Image, string Stage)> stages =
        [
            .. File.ReadAllLines(dockerfile)
                .Select(line => DockerfileFromLine().Match(line))
                .Where(match => match.Success)
                .Select(match => (match.Groups["image"].Value, match.Groups["stage"].Value))
        ];
        string found = string.Join("\n", stages.Select(s => $"  FROM {s.Image} AS {s.Stage}"));

        Assert.Contains((Net11SdkImage, "build"), stages,
            $"The build stage must be FROM {Net11SdkImage} AS build. Found:\n{found}");
        Assert.Contains((Net11RuntimeImage, "runtime"), stages,
            $"The runtime stage must be FROM {Net11RuntimeImage} AS runtime. Found:\n{found}");

        List<string> otherDotnetImages =
        [
            .. stages
                .Select(s => s.Image)
                .Where(image => image.StartsWith("mcr.microsoft.com/dotnet/", StringComparison.OrdinalIgnoreCase)
                                && image != Net11SdkImage && image != Net11RuntimeImage)
        ];
        Assert.IsEmpty(otherDotnetImages,
            $"docker/Dockerfile names another .NET image:\n  {string.Join("\n  ", otherDotnetImages)}");
    }

    /// <summary>
    /// Every <c>dotnet-version</c> in <c>.github/workflows/</c> asks for the .NET 11 SDK.
    /// </summary>
    [TestMethod]
    public void Ci_BuildsWithTheDotnet11Sdk()
    {
        string workflowsDir = Path.Combine(RepoRoot, ".github", "workflows");
        Assert.IsTrue(Directory.Exists(workflowsDir), ".github/workflows does not exist.");

        List<(string File, string Version)> requested =
        [
            .. Directory.GetFiles(workflowsDir, "*.yml")
                .Concat(Directory.GetFiles(workflowsDir, "*.yaml"))
                .SelectMany(file => File.ReadAllLines(file)
                    .Select(line => DotnetVersionLine().Match(line))
                    .Where(match => match.Success)
                    .Select(match => (Path.GetFileName(file), match.Groups["version"].Value)))
        ];

        Assert.IsNotEmpty(requested, "No workflow sets dotnet-version, so CI's SDK is not pinned to a release.");

        List<string> failures =
        [
            .. requested
                .Where(r => r.Version != Net11SdkVersion)
                .Select(r => $"  {r.File}: dotnet-version '{r.Version}'")
        ];
        Assert.IsEmpty(failures,
            $"Every workflow must set dotnet-version '{Net11SdkVersion}':\n{string.Join("\n", failures)}");
    }

    [System.Text.RegularExpressions.GeneratedRegex(
        @"^\s*FROM\s+(?<image>\S+)(?:\s+AS\s+(?<stage>\S+))?\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex DockerfileFromLine();

    [System.Text.RegularExpressions.GeneratedRegex(
        @"^\s*dotnet-version:\s*['""]?(?<version>[^'""\s#]*)")]
    private static partial System.Text.RegularExpressions.Regex DotnetVersionLine();
}
