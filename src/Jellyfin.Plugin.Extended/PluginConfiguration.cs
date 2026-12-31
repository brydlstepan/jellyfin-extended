using System.Collections.Generic;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Extended;

/// <summary>
/// What a device should do with HDR video.
/// </summary>
public enum HdrMode
{
    /// <summary>
    /// Ask for SDR when a browser reports an SDR screen. Otherwise leave the device's request unchanged.
    /// </summary>
    Auto = 0,

    /// <summary>
    /// Never change what the device asks for.
    /// </summary>
    On = 1,

    /// <summary>
    /// Always ask for SDR.
    /// </summary>
    Off = 2
}

/// <summary>
/// The web client's look. Each theme is one stylesheet, embedded under its name here.
/// </summary>
public enum Theme
{
    /// <summary>
    /// Jellyfin's own look, with nothing added.
    /// </summary>
    None = 0,

    /// <summary>
    /// Blue-black, with large artwork.
    /// </summary>
    CinematicDark = 1
}

/// <summary>
/// A device's saved setting.
/// </summary>
public class DeviceOverride
{
    /// <summary>
    /// Gets or sets the device ID.
    /// </summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the device's mode.
    /// </summary>
    public HdrMode Mode { get; set; }
}

/// <summary>
/// The plugin's saved settings.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the devices that don't use Auto.
    /// </summary>
    public List<DeviceOverride> Devices { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the login page signs in with one click to profiles without a password.
    /// </summary>
    public bool OneClickSignIn { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the login page hides Forgot Password while it shows the profiles.
    /// </summary>
    public bool HideForgotPassword { get; set; }

    /// <summary>
    /// Gets or sets the web client's theme.
    /// </summary>
    public Theme Theme { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether libraries hide the button with the view's name, which opens the other views.
    /// </summary>
    public bool HideLibraryViewButton { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether libraries hide the number of items.
    /// </summary>
    public bool HideLibraryItemCount { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether libraries hide Play All and Shuffle.
    /// </summary>
    public bool HideLibraryPlayButtons { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether cards hide the play button.
    /// </summary>
    public bool HideCardPlayButton { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether cards hide the watched and favourite buttons.
    /// </summary>
    public bool HideCardStateButtons { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether cards hide the menu button.
    /// </summary>
    public bool HideCardMenuButton { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether people's cards hide all their buttons.
    /// </summary>
    public bool HidePersonCardButtons { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether cards hide all their buttons on phones.
    /// </summary>
    public bool HidePhoneCardButtons { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page hides the poster when the item has artwork or a logo.
    /// </summary>
    public bool HideDetailPoster { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page hides the title when it shows the logo.
    /// </summary>
    public bool HideDetailTitle { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether ratings are coloured by how high they are.
    /// </summary>
    public bool ColorRatings { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page and the player shorten the subtitle names to the language's code.
    /// </summary>
    public bool SimpleSubtitleNames { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page and the player shorten the audio names to the language's code.
    /// </summary>
    public bool SimpleAudioNames { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page shows the video as badges and shortens the version names.
    /// </summary>
    public bool QualityBadges { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an item's page hides the credits and tags behind a button.
    /// </summary>
    public bool CollapseDetails { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a menu opens under its button.
    /// </summary>
    public bool MenusUnderButtons { get; set; }
}
