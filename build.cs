#:package Isotope
#:package Isotope.DotNet
// `dotnet run build.cs -- test` is what CI runs; `-- install` installs or updates the tool on this machine.
using Isotope;

return await new OntologyMcpBuild(args).Run();

partial class OntologyMcpBuild(string[] args) : IsotopeBuild(args)
{
    const string Packages = "nupkg";

    [Target]
    Cmd Restore() => DotNet.Restore();

    [Target, After(nameof(Restore))]
    Cmd Compile() => DotNet.Build(configuration: "Release", noRestore: true);

    [Target, After(nameof(Compile))]
    Cmd Test() => DotNet.Test(configuration: "Release", noBuild: true);

    [Target, After(nameof(Compile))]
    Cmd Pack()
    {
        if (Directory.Exists(Packages)) Directory.Delete(Packages, true);
        // A unique version, or NuGet would serve the previous build from its cache.
        var now = DateTime.UtcNow;
        return new("dotnet", "pack", "OntologyMcp/OntologyMcp.csproj", "-c", "Release", "-o", Packages,
            $"-p:Version=0.1.{(now - new DateTime(2026, 1, 1)).Days}.{(int)now.TimeOfDay.TotalMinutes}");
    }

    [Target, After(nameof(Pack))]
    Cmd Install() => new("dotnet", "tool", "update", "--global", "OntologyMcp", "--source", Path.GetFullPath(Packages),
        "--allow-downgrade"); // from a published version to this local build
}
