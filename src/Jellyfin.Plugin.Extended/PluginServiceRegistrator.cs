using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Extended;

/// <summary>
/// Adds the plugin's middleware to the server.
/// </summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IStartupFilter, PlaybackInfoMiddleware>();
        serviceCollection.AddSingleton<IStartupFilter, WebClientPageMiddleware>();
        serviceCollection.AddSingleton<IStartupFilter, OneClickSignInMiddleware>();
    }
}
