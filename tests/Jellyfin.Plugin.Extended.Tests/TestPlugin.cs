using System.IO;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Extended.Tests;

public static class TestPlugin
{
    /// <summary>
    /// Creates the running plugin with default settings. Nothing is written to disk.
    /// </summary>
    public static Plugin Create() => new(
        Stub<IApplicationPaths>.Create((method, _) => method.ReturnType == typeof(string) ? Path.GetTempPath() : null),
        Stub<IXmlSerializer>.Create((method, _) => method.Name == nameof(IXmlSerializer.DeserializeFromFile) ? new PluginConfiguration() : null));
}
