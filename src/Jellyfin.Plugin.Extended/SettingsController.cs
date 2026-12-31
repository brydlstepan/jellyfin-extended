using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Extended;

/// <summary>
/// The settings that apply to the whole server. In a change, null means to keep the saved one.
/// Each has the name it has in <see cref="PluginConfiguration"/>.
/// </summary>
public class ServerSettings
{
    /// <summary>
    /// Gets or sets a value indicating whether the login page signs in with one click to profiles without a password.
    /// </summary>
    public bool? OneClickSignIn { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the login page hides Forgot Password while it shows the profiles.
    /// </summary>
    public bool? HideForgotPassword { get; set; }

    /// <summary>
    /// Gets or sets the web client's theme.
    /// </summary>
    public Theme? Theme { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether libraries hide the button with the view's name, which opens the other views.
    /// </summary>
    public bool? HideLibraryViewButton { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether libraries hide the number of items.
    /// </summary>
    public bool? HideLibraryItemCount { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether libraries hide Play All and Shuffle.
    /// </summary>
    public bool? HideLibraryPlayButtons { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether cards hide the play button.
    /// </summary>
    public bool? HideCardPlayButton { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether cards hide the watched and favourite buttons.
    /// </summary>
    public bool? HideCardStateButtons { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether cards hide the menu button.
    /// </summary>
    public bool? HideCardMenuButton { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether people's cards hide all their buttons.
    /// </summary>
    public bool? HidePersonCardButtons { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether cards hide all their buttons on phones.
    /// </summary>
    public bool? HidePhoneCardButtons { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page hides the poster when the item has artwork or a logo.
    /// </summary>
    public bool? HideDetailPoster { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page hides the title when it shows the logo.
    /// </summary>
    public bool? HideDetailTitle { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether ratings are coloured by how high they are.
    /// </summary>
    public bool? ColorRatings { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page and the player shorten the subtitle names to the language's code.
    /// </summary>
    public bool? SimpleSubtitleNames { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page and the player shorten the audio names to the language's code.
    /// </summary>
    public bool? SimpleAudioNames { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page shows the video as badges and shortens the version names.
    /// </summary>
    public bool? QualityBadges { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page hides the credits and tags behind a button.
    /// </summary>
    public bool? CollapseDetails { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a menu opens under its button.
    /// </summary>
    public bool? MenusUnderButtons { get; set; }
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

        return plugin.GetSettings();
    }

    /// <summary>
    /// Changes the given settings and keeps the others.
    /// </summary>
    /// <param name="changes">The settings to change.</param>
    /// <returns>No content, or bad request if no setting is given.</returns>
    [HttpPost]
    [Authorize(Policy = AdminDevicesController.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult SetSettings([FromQuery] ServerSettings changes)
        => Plugin.Instance?.SaveSettings(changes) == true ? NoContent() : BadRequest();
}
