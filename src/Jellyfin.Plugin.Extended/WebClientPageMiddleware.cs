using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Jellyfin.Plugin.Extended;

/// <summary>
/// Adds the screen reporting and toggle script to the web client's page, the selected theme,
/// a style for each part of the page that a setting hides, the colours of ratings, and short audio and subtitle names.
/// Also says that the web client's stylesheets are UTF-8.
/// Anything unexpected passes through untouched: an unreported screen is better than a broken page.
/// </summary>
public sealed class WebClientPageMiddleware : IStartupFilter
{
    private const string HeadEnd = "</head>";

    // The login page marks whichever of its two forms isn't showing with .hide, and the button sits below both.
    private const string HideForgotPasswordStyle = "<style>#loginPage .visualLoginForm:not(.hide) ~ .readOnlyContent .btnForgotPassword { display: none; }</style>";

    private const string HideLibraryViewButtonStyle = "<style>.MuiAppBar-root button[aria-controls=\"library-view-menu\"] { display: none; } .MuiAppBar-root button[aria-controls=\"library-view-menu\"] + .MuiBox-root { margin-left: 0; }</style>";

    // The count is the only chip that sits in a box of its own in the top bar.
    private const string HideLibraryItemCountStyle = "<style>.MuiAppBar-root .MuiToolbar-root > .MuiBox-root:has(> .MuiChip-root) { display: none; }</style>";

    private const string HideLibraryPlayButtonsStyle = "<style>.MuiAppBar-root .MuiButtonGroup-contained > button:has([data-testid=\"PlayArrowIcon\"], [data-testid=\"ShuffleIcon\"]) { display: none; }</style>";

    private const string HideCardPlayButtonStyle = "<style>.cardOverlayContainer > .cardOverlayFab-primary.cardOverlayFab-primary { display: none; }</style>";

    // Watched and favourite are the only buttons in the card's corner without an action of their own.
    private const string HideCardStateButtonsStyle = "<style>.cardOverlayButton-br > .cardOverlayButton[data-action=\"none\"] { display: none; }</style>";

    private const string HideCardMenuButtonStyle = "<style>.cardOverlayButton-br > .cardOverlayButton[data-action=\"menu\"] { display: none; }</style>";

    private const string HidePersonCardButtonsStyle = "<style>.personCard .cardOverlayButton.cardOverlayButton { display: none; }</style>";

    // On a phone, and in a window as narrow as one.
    private const string HidePhoneCardButtonsStyle = """
        <style>.layout-mobile .card.card :is(.cardOverlayButton, .cardOverlayFab-primary) { display: none; }
        @media (max-width: 40em) { .layout-desktop .card.card :is(.cardOverlayButton, .cardOverlayFab-primary) { display: none; } }</style>
        """;

    // Only for items with artwork or a logo, so a person's page keeps its photo. The rest of the page moves into the poster's place.
    // A window too narrow for artwork is why the logo counts as well.
    // An image that is still loading is lazy-hidden. It counts too, so the poster does not show until it is there.
    // On computers, artwork that is still loading is nowhere on the page, so detail-poster.js marks the poster.
    private const string HideDetailPosterStyle = """
        <style>:is(.layout-desktop, .layout-mobile) body:has(.backgroundContainer.withBackdrop, #itemDetailPage:not(.hide) > :is(.itemBackdrop, .detailLogo:not(.hide)):is(.lazy-hidden, [style*="url"]), #itemDetailPage:not(.hide) [data-extended-artwork="expected"]) #itemDetailPage {
            --extended-poster: 0; /* tells a theme */
            .detailImageContainer { display: none; }
            .infoWrapper { padding-inline-start: 0 !important; }
        }
        .layout-desktop body:has(.backgroundContainer.withBackdrop, #itemDetailPage:not(.hide) > :is(.itemBackdrop, .detailLogo:not(.hide)):is(.lazy-hidden, [style*="url"]), #itemDetailPage:not(.hide) [data-extended-artwork="expected"]) #itemDetailPage {
            .detailRibbon, .detailPagePrimaryContent { padding-inline-start: 3.3% !important; }
        }</style>
        """;

    // With a parent's name beside it, the logo is the parent's (a show, an artist), so the title stays. Screen readers still get the title.
    private const string HiddenDetailTitle = "#itemDetailPage:has(> .detailLogo:not(.hide)) .nameContainer:not(:has(.parentName)) .itemName { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }";

    // Only where the logo shows. Jellyfin shows it in the desktop layout, on windows wider than 68.75em. The theme adds phones and narrow windows, for users on Jellyfin's Dark.
    private const string HideDetailTitleStyle = $$"""<style>@media (min-width: 68.76em) { .layout-desktop {{HiddenDetailTitle}} }</style>""";

    private const string HideDetailTitleInThemeStyle = $"<style>:is(.layout-desktop, .layout-mobile)[data-theme=\"dark\"] {HiddenDetailTitle}</style>";

    // rating-colors.js marks the ratings. A theme can colour the text around them, so these have to win.
    private const string RatingColorsStyle = """
        <style>
        [data-extended-rating="red"] { color: #ff6b6b !important; }
        [data-extended-rating="orange"] { color: #ff9f43 !important; }
        [data-extended-rating="yellow"] { color: #ffd43b !important; }
        [data-extended-rating="green"] { color: #51cf66 !important; }
        </style>
        """;

    // track-names.js puts the short text before the list. It takes no room, so it lies over the list, whose own text is see-through.
    // The open list has to stay readable, also where a theme draws it in the page.
    private const string TrackNamesStyle = """
        <style>
        .extendedChosen { position: relative; z-index: 1; flex: none; align-self: center; width: 0; white-space: nowrap; pointer-events: none; }
        .trackSelections:has(.extendedChosen:empty) > .selectContainer:not(:focus-within) { visibility: hidden; } /* the lists keep their room and show together once the server answers; one in use stays */
        .extendedChosen + select { -webkit-text-fill-color: transparent; }
        .extendedChosen + select option { -webkit-text-fill-color: currentcolor; }
        </style>
        """;

    // quality-badges.js adds the badges. This comes without a theme, so it only uses colours that suit any.
    private const string QualityBadgesStyle = """
        <style>
        .trackSelections:has([data-extended-wait]) > .selectContainer:not(:focus-within) { visibility: hidden; }
        select[data-extended-wait] { -webkit-text-fill-color: transparent; }
        .selectVideo.selectVideo:has(+ .extendedQuality) { display: none; }
        .extendedQuality.extendedQuality ~ .selectArrowContainer { display: none; }
        .extendedQuality { display: flex; flex-wrap: wrap; gap: .5em; padding: .25em 0; }
        .extendedQuality > span { position: relative; padding: .3em .8em .4em; border-radius: 8px; background: rgba(160, 180, 230, .12); cursor: default; }
        .extendedQuality > [data-extended-tip]:is(:hover, :focus)::after {
            content: attr(data-extended-tip);
            position: absolute;
            top: calc(100% + 6px);
            left: 50%;
            translate: -50%;
            z-index: 1;
            padding: 5px 10px;
            border-radius: 4px;
            background: rgba(97, 97, 97, .95);
            color: #fff;
            font-size: .86rem;
            white-space: nowrap;
            pointer-events: none;
        }
        </style>
        """;

    // collapse-details.js adds the button. It stays away from items with neither credits nor tags.
    private const string CollapseDetailsStyle = """
        <style>
        .extendedMore.extendedMore { gap: .3em; margin: 1em 0 .5em; padding: .4em 0; }
        .detailSection:not(:has(.detailsGroupItem, .itemTags a)) > .extendedMore,
        .extendedMore[aria-expanded="false"] + .itemDetailsGroup,
        .detailSection:has(> .extendedMore[aria-expanded="false"]) .itemTags { display: none !important; }
        </style>
        """;

    private static readonly Regex PagePath = new(
        @"/web/(index\.html)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex StylesheetPath = new(
        @"/web/.+\.css$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex BodyStart = new("<body[^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Lazy<string> Script = new(() => ReadResource("screen-report.js"));

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        => app =>
        {
            app.Use(InvokeAsync);
            next(app);
        };

    private static async Task InvokeAsync(HttpContext context, Func<Task> next)
    {
        // Jellyfin doesn't say its stylesheets are UTF-8, and a browser that guesses wrong shows the icons in them as characters such as î€·.
        if (StylesheetPath.IsMatch(context.Request.Path.Value ?? string.Empty))
        {
            context.Response.OnStarting(() =>
            {
                if (context.Response.ContentType == "text/css")
                {
                    context.Response.ContentType = "text/css; charset=utf-8";
                }

                return Task.CompletedTask;
            });
        }

        if (!HttpMethods.IsGet(context.Request.Method)
            || !PagePath.IsMatch(context.Request.Path.Value ?? string.Empty))
        {
            await next().ConfigureAwait(false);
            return;
        }

        // The editor takes this header away, so that the server sends a page it can read.
        var gzip = context.Request.GetTypedHeaders().AcceptEncoding.Any(e => e.Value.Equals("gzip", StringComparison.OrdinalIgnoreCase) && e.Quality != 0);
        await ResponseEditor.RunAsync(context, next, "text/html", page =>
        {
            var edited = WithScript(page, context.Response);
            return gzip && edited is not null ? Compress(edited, context.Response) : edited;
        }).ConfigureAwait(false);
    }

    private static byte[] Compress(byte[] page, HttpResponse response)
    {
        using var buffer = new MemoryStream();
        using (var stream = new GZipStream(buffer, CompressionLevel.Optimal))
        {
            stream.Write(page);
        }

        response.Headers.ContentEncoding = "gzip";
        return buffer.ToArray();
    }

    private static byte[]? WithScript(byte[] page, HttpResponse response)
    {
        var html = Encoding.UTF8.GetString(page);
        var at = html.IndexOf(HeadEnd, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            return null;
        }

        response.Headers.CacheControl = "no-cache";
        response.Headers.Append(HeaderNames.Vary, HeaderNames.AcceptEncoding);

        // The web client keeps adding its own styles to the head, so the theme goes after it, at the start of the body.
        // The server's custom CSS lands further down the body, so it can still override the theme.
        var settings = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var theme = settings.Theme;
        if (theme != Theme.None && BodyStart.Match(html, at) is { Success: true } body)
        {
            html = html.Insert(body.Index + body.Length, $"<style>{ReadResource($"{theme}.css")}</style>");
        }

        var styles = (settings.HideForgotPassword ? HideForgotPasswordStyle : string.Empty)
            + (settings.HideLibraryViewButton ? HideLibraryViewButtonStyle : string.Empty)
            + (settings.HideLibraryItemCount ? HideLibraryItemCountStyle : string.Empty)
            + (settings.HideLibraryPlayButtons ? HideLibraryPlayButtonsStyle : string.Empty)
            + (settings.HideCardPlayButton ? HideCardPlayButtonStyle : string.Empty)
            + (settings.HideCardStateButtons ? HideCardStateButtonsStyle : string.Empty)
            + (settings.HideCardMenuButton ? HideCardMenuButtonStyle : string.Empty)
            + (settings.HidePersonCardButtons ? HidePersonCardButtonsStyle : string.Empty)
            + (settings.HidePhoneCardButtons ? HidePhoneCardButtonsStyle : string.Empty)
            + (settings.HideDetailPoster ? $"{HideDetailPosterStyle}<script>{ReadResource("detail-poster.js")}</script>" : string.Empty)
            + (settings.HideDetailTitle ? HideDetailTitleStyle : string.Empty)
            + (settings.HideDetailTitle && theme != Theme.None ? HideDetailTitleInThemeStyle : string.Empty)
            + (settings.ColorRatings ? $"{RatingColorsStyle}<script>{ReadResource("rating-colors.js")}</script>" : string.Empty)
            + TrackNamesScript(settings)
            + (settings.QualityBadges ? $"{QualityBadgesStyle}<script>{ReadResource("quality-badges.js")}</script>" : string.Empty)
            + (settings.CollapseDetails ? $"{CollapseDetailsStyle}<script>{ReadResource("collapse-details.js")}</script>" : string.Empty)
            + (settings.MenusUnderButtons ? $"<script>{ReadResource("menu-position.js")}</script>" : string.Empty);
        return Encoding.UTF8.GetBytes(html.Insert(at, $"{styles}<script>{Script.Value}</script>"));
    }

    private static string TrackNamesScript(PluginConfiguration settings)
    {
        var lists = (settings.SimpleAudioNames, settings.SimpleSubtitleNames) switch
        {
            (true, true) => ".selectAudio, .selectSubtitles",
            (true, false) => ".selectAudio",
            (false, true) => ".selectSubtitles",
            _ => null
        };
        return lists is null ? string.Empty : $"{TrackNamesStyle}<script>window.extendedTrackNames = '{lists}';\n{ReadResource("track-names.js")}</script>";
    }

    private static string ReadResource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Jellyfin.Plugin.Extended.{name}")
            ?? throw new InvalidOperationException($"{name} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
