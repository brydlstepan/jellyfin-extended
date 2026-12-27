using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Jellyfin.Plugin.Extended;

/// <summary>
/// The settings that apply to the whole server.
/// </summary>
public class ServerSettings
{
    /// <summary>
    /// Gets or sets a value indicating whether the login page signs in with one click to profiles without a password.
    /// </summary>
    public bool OneClickSignIn { get; set; }
}

/// <summary>
/// Lets an admin read and change the settings that apply to the whole server.
/// </summary>
[ApiController]
[Route("Extended/Settings")]
public class SettingsController : ControllerBase
{
    // The admin-only policy Jellyfin.Api registers. Its constant isn't in a package a plugin can reference.
    private const string AdminOnly = "RequiresElevation";

    /// <summary>
    /// Gets the settings.
    /// </summary>
    /// <returns>The settings.</returns>
    [HttpGet]
    [Authorize(Policy = AdminOnly)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<ServerSettings> GetSettings()
    {
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return BadRequest();
        }

        return new ServerSettings { OneClickSignIn = plugin.OneClickSignIn };
    }

    /// <summary>
    /// Changes the settings.
    /// </summary>
    /// <param name="oneClickSignIn">Whether the login page signs in with one click to profiles without a password.</param>
    /// <returns>No content.</returns>
    [HttpPost]
    [Authorize(Policy = AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult SetSettings([FromQuery, BindRequired] bool oneClickSignIn)
    {
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return BadRequest();
        }

        plugin.OneClickSignIn = oneClickSignIn;
        return NoContent();
    }
}
