using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using XIVLauncher.Common.Util;
using XIVLauncher.Dalamud;
using Xunit;

namespace XIVLauncher.Test.Update;

public sealed class DalamudPackageTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("DalamudPackageTests-");

    [Fact]
    public void FreshInstall_ExtractsIntoVersionDirectory()
    {
        var version = new DirectoryInfo(Path.Combine(root.FullName, "addon", "Hooks", "test"));
        DalamudUpdater.InstallDalamudPackage(CreatePackage(), version, PlatformHelpers.TryUnzip7ZNative);

        Assert.True(version.Exists);
        Assert.True(DalamudUpdater.CheckDalamudIntegrity(version));
        Assert.Empty(version.Parent!.Parent!.GetDirectories(".dalamud-*"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PartialExtraction_RetriesFromCleanDirectoryEvenOnZeroExit(bool reportedSuccess)
    {
        var version = new DirectoryInfo(Path.Combine(root.FullName, "addon", "Hooks", "test"));
        var package = CreatePackage();
        DalamudUpdater.InstallDalamudPackage(package, version, (path, output) =>
        {
            Assert.Equal(package, path);
            File.WriteAllText(Path.Combine(output, "partial.txt"), "partial");
            return reportedSuccess;
        });

        Assert.True(DalamudUpdater.CheckDalamudIntegrity(version));
        Assert.False(File.Exists(Path.Combine(version.FullName, "partial.txt")));
    }

    [Fact]
    public void InvalidPackage_PreservesExistingFilesAndRemovesStaging()
    {
        var hooks = root.CreateSubdirectory("addon/Hooks");
        var version = hooks.CreateSubdirectory("test");
        var marker = Path.Combine(version.FullName, "existing.txt");
        File.WriteAllText(marker, "existing");
        var package = CreatePackage(corrupt: true);

        Assert.Throws<DalamudIntegrityException>(() =>
            DalamudUpdater.InstallDalamudPackage(package, version, PlatformHelpers.TryUnzip7ZNative));

        Assert.Equal("existing", File.ReadAllText(marker));
        Assert.Single(version.GetFiles());
        Assert.Empty(hooks.Parent!.GetDirectories(".dalamud-*"));
    }

    private string CreatePackage(bool corrupt = false)
    {
        var source = root.CreateSubdirectory("source");
        var hashes = new Dictionary<string, string>();
        foreach (var name in new[] { "Dalamud.Injector.exe", "Dalamud.dll", "ImGuiScene.dll" })
        {
            var path = Path.Combine(source.FullName, name);
            File.WriteAllText(path, name);
            hashes[name] = Convert.ToHexString(MD5.HashData(File.ReadAllBytes(path)));
        }

        File.WriteAllText(Path.Combine(source.FullName, "hashes.json"), JsonSerializer.Serialize(hashes));
        if (corrupt)
            File.AppendAllText(Path.Combine(source.FullName, "Dalamud.dll"), "corrupt");

        var package = Path.Combine(root.FullName, "latest.7z");
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(AppContext.BaseDirectory, "Resources", "7zr.exe"),
            WorkingDirectory = source.FullName,
            ArgumentList = { "a", "-bso0", "-bsp0", package, "*" },
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return package;
    }

    public void Dispose() => root.Delete(true);
}
