using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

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

    /// <summary>
    /// Gets or sets a value indicating whether the login page hides Forgot Password while it shows the profiles.
    /// </summary>
    public bool HideForgotPassword { get; set; }
}

/// <summary>
/// Lets an admin read and change the settings that apply to the whole server.
/// </summary>
[ApiController]
[Route("Extended/Settings")]
public class SettingsController : ControllerBase
{
    /// <summary>
    /// Gets the settings.
    /// </summary>
    /// <returns>The settings.</returns>
    [HttpGet]
    [Authorize(Policy = AdminDevicesController.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<ServerSettings> GetSettings()
    {
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return BadRequest();
        }

        return new ServerSettings
        {
            OneClickSignIn = plugin.Configuration.OneClickSignIn,
            HideForgotPassword = plugin.Configuration.HideForgotPassword
        };
    }

    /// <summary>
    /// Changes the given settings and keeps the others.
    /// </summary>
    /// <param name="oneClickSignIn">Whether the login page signs in with one click to profiles without a password.</param>
    /// <param name="hideForgotPassword">Whether the login page hides Forgot Password while it shows the profiles.</param>
    /// <returns>No content, or bad request if no setting is given.</returns>
    [HttpPost]
    [Authorize(Policy = AdminDevicesController.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult SetSettings([FromQuery] bool? oneClickSignIn = null, [FromQuery] bool? hideForgotPassword = null)
    {
        var plugin = Plugin.Instance;
        if (plugin is null || (oneClickSignIn is null && hideForgotPassword is null))
        {
            return BadRequest();
        }

        plugin.SaveSettings(oneClickSignIn, hideForgotPassword);
        return NoContent();
    }
}
