using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Xunit;

namespace Jellyfin.Plugin.Extended.Tests;

public class ManifestTests
{
    private static JsonNode Manifest() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "meta.json")))!;

    [Fact]
    public void Manifest_HasThePluginsId()
    {
        Assert.Equal(Plugin.PluginId, Guid.Parse((string)Manifest()["guid"]!));
    }

    [Fact]
    public void Manifest_DescribesTheBuiltAssemblyForJellyfin12()
    {
        var manifest = Manifest();
        var assembly = typeof(Plugin).Assembly.GetName();

        Assert.Equal(assembly.Version, Version.Parse((string)manifest["version"]!));
        Assert.Equal("12.0.0.0", (string?)manifest["targetAbi"]);
        Assert.Equal(assembly.Name + ".dll", (string?)manifest["assemblies"]![0]);
    }

    [Fact]
    public void Manifest_LetsTheServerUpdateThePlugin()
    {
        // The server skips a plugin whose installed manifest says false.
        Assert.True((bool)Manifest()["autoUpdate"]!);
    }

    [Fact]
    public void Plugin_NeedsNoNewerJellyfinThanTheManifestClaims()
    {
        // A server refuses to load a plugin that references newer Jellyfin assemblies than its own.
        var oldestServer = Version.Parse((string)Manifest()["targetAbi"]!);
        var jellyfin = typeof(Plugin).Assembly.GetReferencedAssemblies()
            .Where(reference => reference.Name!.StartsWith("MediaBrowser.", StringComparison.Ordinal)
                || reference.Name.StartsWith("Jellyfin.", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(jellyfin);
        Assert.All(jellyfin, reference => Assert.True(reference.Version <= oldestServer, reference.FullName));
    }
}
