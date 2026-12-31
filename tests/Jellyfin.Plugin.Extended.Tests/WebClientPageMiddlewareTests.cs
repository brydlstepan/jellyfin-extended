using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Plugin.Extended.Tests;

// The running plugin is a static, so the classes that create one can't run at the same time.
[Collection(nameof(Plugin))]
public class WebClientPageMiddlewareTests
{
    private const string Page = "<!doctype html><html><head><title>Jellyfin</title></head><body></body></html>";
    private const string Marker = "X-Extended-Screen";

    private readonly Plugin _plugin = TestPlugin.Create();

    [Theory]
    [InlineData("/web/")]
    [InlineData("/web/index.html")]
    [InlineData("/jellyfin/web/index.html")]
    public async Task AddsTheScriptToThePageBeforeTheHeadEnds(string path)
    {
        var context = await Run(path, Respond(Page));

        var body = Body(context);
        Assert.Contains(Marker, body, StringComparison.Ordinal);
        Assert.True(body.IndexOf(Marker, StringComparison.Ordinal) < body.IndexOf("</head>", StringComparison.Ordinal));
        Assert.Equal(Encoding.UTF8.GetByteCount(body), context.Response.ContentLength);
    }

    [Fact]
    public async Task ThePageCarriesThePlaybackSettingsToggle()
    {
        var body = Body(await Run("/web/", Respond(Page)));

        Assert.Contains("mypreferencesplayback", body, StringComparison.Ordinal);
        Assert.Contains("Extended/Hdr/Device'", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Extended/Hdr/Devices", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HidesForgotPasswordOnlyWhenTheSettingIsOn()
    {
        Assert.DoesNotContain("btnForgotPassword", Body(await Run("/web/", Respond(Page))), StringComparison.Ordinal);

        _plugin.SaveSettings(new() { HideForgotPassword = true });

        var context = await Run("/web/", Respond(Page));
        Assert.Contains("btnForgotPassword", Body(context), StringComparison.Ordinal);
        Assert.Contains(Marker, Body(context), StringComparison.Ordinal);
        Assert.Equal(((MemoryStream)context.Response.Body).Length, context.Response.ContentLength);
    }

    [Fact]
    public async Task HidesEachLibraryPartOnlyWhenItsSettingIsOn()
    {
        const string ViewButton = "library-view-menu";
        const string ItemCount = "MuiChip-root";

        var body = Body(await Run("/web/", Respond(Page)));
        Assert.DoesNotContain(ViewButton, body, StringComparison.Ordinal);
        Assert.DoesNotContain(ItemCount, body, StringComparison.Ordinal);

        _plugin.SaveSettings(new() { HideLibraryViewButton = true });
        body = Body(await Run("/web/", Respond(Page)));
        Assert.Contains(ViewButton, body, StringComparison.Ordinal);
        Assert.DoesNotContain(ItemCount, body, StringComparison.Ordinal);

        _plugin.SaveSettings(new() { HideLibraryViewButton = false, HideLibraryItemCount = true });
        body = Body(await Run("/web/", Respond(Page)));
        Assert.DoesNotContain(ViewButton, body, StringComparison.Ordinal);
        Assert.Contains(ItemCount, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HidesEachGroupOfButtonsOnlyWhenItsSettingIsOn()
    {
        string[] parts = ["ShuffleIcon", "cardOverlayFab-primary", "[data-action=\"none\"]", "[data-action=\"menu\"]", ".personCard", ".card.card", ".detailImageContainer", ".detailLogo", "data-extended-rating", "data-extended-name", "data-extended-quality", "extendedMore", "data-extended-placed", "setAttribute('data-extended-artwork'"];
        await AssertHides();

        _plugin.SaveSettings(new() { HideLibraryPlayButtons = true });
        await AssertHides(parts[0]);
        _plugin.SaveSettings(new() { HideLibraryPlayButtons = false, HideCardPlayButton = true });
        await AssertHides(parts[1]);
        _plugin.SaveSettings(new() { HideCardPlayButton = false, HideCardStateButtons = true });
        await AssertHides(parts[2]);
        _plugin.SaveSettings(new() { HideCardStateButtons = false, HideCardMenuButton = true });
        await AssertHides(parts[3]);
        _plugin.SaveSettings(new() { HideCardMenuButton = false, HidePersonCardButtons = true });
        await AssertHides(parts[4]);
        _plugin.SaveSettings(new() { HidePersonCardButtons = false, HidePhoneCardButtons = true });
        await AssertHides(parts[1], parts[5]);
        _plugin.SaveSettings(new() { HidePhoneCardButtons = false, HideDetailPoster = true });
        await AssertHides(parts[6], parts[7], parts[13]);
        _plugin.SaveSettings(new() { HideDetailPoster = false, HideDetailTitle = true });
        await AssertHides(parts[7]);
        _plugin.SaveSettings(new() { HideDetailTitle = false, ColorRatings = true });
        await AssertHides(parts[8]);
        _plugin.SaveSettings(new() { ColorRatings = false, SimpleSubtitleNames = true });
        await AssertHides(parts[9]);
        _plugin.SaveSettings(new() { SimpleSubtitleNames = false, QualityBadges = true });
        await AssertHides(parts[10]);
        _plugin.SaveSettings(new() { QualityBadges = false, CollapseDetails = true });
        await AssertHides(parts[11]);
        _plugin.SaveSettings(new() { CollapseDetails = false, SimpleAudioNames = true });
        await AssertHides(parts[9]);
        _plugin.SaveSettings(new() { SimpleAudioNames = false, MenusUnderButtons = true });
        await AssertHides(parts[12]);

        async Task AssertHides(params string[] expected)
        {
            var body = Body(await Run("/web/", Respond(Page)));
            Assert.Equal(expected, parts.Where(part => body.Contains(part, StringComparison.Ordinal)));
        }
    }

    [Theory]
    [InlineData(Theme.None, false)]
    [InlineData(Theme.CinematicDark, true)]
    public async Task HidesTheTitleInNarrowWindowsOnlyWithTheTheme(Theme theme, bool everywhere)
    {
        _plugin.SaveSettings(new() { Theme = theme, HideDetailTitle = true });

        var body = Body(await Run("/web/", Respond(Page)));

        // Everyone gets the first. Only users on Jellyfin's Dark see the theme, so only they get the second.
        Assert.Contains("@media (min-width: 68.76em) { .layout-desktop #itemDetailPage", body, StringComparison.Ordinal);
        Assert.Equal(everywhere, body.Contains(":is(.layout-desktop, .layout-mobile)[data-theme=\"dark\"] #itemDetailPage", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, false, "'.selectAudio'")]
    [InlineData(false, true, "'.selectSubtitles'")]
    [InlineData(true, true, "'.selectAudio, .selectSubtitles'")]
    public async Task ShortensOnlyTheNamesWhoseSettingIsOn(bool audio, bool subtitles, string lists)
    {
        _plugin.SaveSettings(new() { SimpleAudioNames = audio, SimpleSubtitleNames = subtitles });

        var body = Body(await Run("/web/", Respond(Page)));

        Assert.Contains($"window.extendedTrackNames = {lists};", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddsTheSelectedThemeAfterTheHead()
    {
        // The web client keeps adding styles to the head, and the theme has to come after them.
        _plugin.SaveSettings(new() { Theme = Theme.CinematicDark });

        var context = await Run("/web/", Respond(Page));

        var body = Body(context);
        Assert.Contains("<body><style>/* Cinematic dark", body, StringComparison.Ordinal);
        Assert.Contains(Marker, body, StringComparison.Ordinal);
        Assert.Equal(((MemoryStream)context.Response.Body).Length, context.Response.ContentLength);
    }

    [Fact]
    public async Task TheThemeOnlyChangesJellyfinsDark()
    {
        _plugin.SaveSettings(new() { Theme = Theme.CinematicDark });

        var body = Body(await Run("/web/", Respond(Page)));

        Assert.Contains(":where(:root[data-theme=\"dark\"]:not(", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("gzip, deflate, br", true)]
    [InlineData("GZIP;q=0.5", true)]
    [InlineData("gzip;q=0", false)]
    [InlineData("br", false)]
    [InlineData(null, false)]
    public async Task CompressesThePageOnlyForBrowsersThatAcceptIt(string? accepted, bool compressed)
    {
        var context = await Run("/web/", Respond(Page), request => request.Headers.AcceptEncoding = accepted);

        var sent = ((MemoryStream)context.Response.Body).ToArray();
        Assert.Equal(sent.Length, context.Response.ContentLength);
        Assert.Equal(compressed ? "gzip" : null, (string?)context.Response.Headers.ContentEncoding);
        Assert.Equal("Accept-Encoding", (string?)context.Response.Headers.Vary);
        using var stream = new MemoryStream(sent);
        using var reader = new StreamReader(compressed ? new GZipStream(stream, CompressionMode.Decompress) : stream);
        Assert.Contains(Marker, await reader.ReadToEndAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddsNoThemeByDefault()
    {
        var body = Body(await Run("/web/", Respond(Page)));
        Assert.Contains("<body></body>", body, StringComparison.Ordinal);
        Assert.Contains(Marker, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryThemeIsEmbeddedAndStaysInsideItsStyleElement()
    {
        foreach (var theme in Enum.GetValues<Theme>())
        {
            _plugin.SaveSettings(new() { Theme = theme });

            var body = Body(await Run("/web/", Respond(Page)));
            Assert.Equal(theme == Theme.None ? 0 : 1, body.Split("</style").Length - 1);
        }
    }

    [Fact]
    public async Task AsksTheServerForAPlainFullPage()
    {
        // Compressed bytes can't be edited, and a 304 or a partial response has no page to edit.
        var seen = new HeaderDictionary();
        await Run(
            "/web/",
            inner =>
            {
                foreach (var header in inner.Request.Headers)
                {
                    seen[header.Key] = header.Value;
                }

                return Respond(Page)(inner);
            },
            request =>
            {
                request.Headers.AcceptEncoding = "gzip, deflate, br";
                request.Headers.IfNoneMatch = "\"abc\"";
                request.Headers.IfModifiedSince = "Sat, 31 Oct 2026 00:00:00 GMT";
                request.Headers.Range = "bytes=0-10";
                request.Headers.IfRange = "\"abc\"";
            });

        Assert.Empty(seen);
    }

    [Fact]
    public async Task DropsValidatorsOfTheUneditedFile()
    {
        var context = await Run("/web/", inner =>
        {
            inner.Response.Headers.ETag = "\"abc\"";
            inner.Response.Headers.LastModified = "Sat, 31 Oct 2026 00:00:00 GMT";
            inner.Response.Headers.AcceptRanges = "bytes";
            return Respond(Page)(inner);
        });

        Assert.False(context.Response.Headers.ContainsKey("ETag"));
        Assert.False(context.Response.Headers.ContainsKey("Last-Modified"));
        Assert.False(context.Response.Headers.ContainsKey("Accept-Ranges"));
        Assert.Equal("no-cache", context.Response.Headers.CacheControl);
    }

    [Fact]
    public async Task LeavesACompressedResponseUntouched()
    {
        var context = await Run("/web/", inner =>
        {
            inner.Response.Headers.ContentEncoding = "gzip";
            return Respond(Page)(inner);
        });

        Assert.Equal(Page, Body(context));
    }

    [Fact]
    public async Task LeavesAPageWithNoHeadUntouched()
    {
        var context = await Run("/web/", Respond("<html><body></body></html>"));

        Assert.Equal("<html><body></body></html>", Body(context));
    }

    [Fact]
    public async Task LeavesFailedResponsesUntouched()
    {
        var context = await Run("/web/", inner =>
        {
            inner.Response.StatusCode = StatusCodes.Status500InternalServerError;
            return Respond(Page)(inner);
        });

        Assert.Equal(Page, Body(context));
    }

    [Fact]
    public async Task LeavesOtherContentTypesUntouched()
    {
        var context = await Run("/web/", inner =>
        {
            var response = Respond(Page)(inner);
            inner.Response.ContentType = "text/plain";
            return response;
        });

        Assert.Equal(Page, Body(context));
    }

    [Theory]
    [InlineData("/web/main.jellyfin.bundle.js")]
    [InlineData("/web/index.html.bak")]
    [InlineData("/System/Info/Public")]
    public async Task LeavesOtherPathsUntouched(string path)
    {
        var context = await Run(path, Respond(Page), request => request.Headers.AcceptEncoding = "gzip");

        Assert.Equal(Page, Body(context));
        Assert.Equal("gzip", context.Request.Headers.AcceptEncoding);
    }

    [Fact]
    public async Task LeavesOtherMethodsUntouched()
    {
        var context = await Run("/web/", Respond(Page), request => request.Method = HttpMethods.Post);

        Assert.Equal(Page, Body(context));
    }

    [Theory]
    [InlineData("/web/1133.abc.css", "text/css", "text/css; charset=utf-8")]
    [InlineData("/jellyfin/web/themes/dark/theme.css", "text/css", "text/css; charset=utf-8")]
    [InlineData("/web/main.css", "text/css; charset=iso-8859-1", "text/css; charset=iso-8859-1")]
    [InlineData("/web/main.css", "text/html", "text/html")]
    [InlineData("/web/main.css", null, null)]
    [InlineData("/web/main.js", "text/javascript", "text/javascript")]
    [InlineData("/Branding/Css.css", "text/css", "text/css")]
    public async Task StylesheetsOfTheWebClientSayTheyAreUtf8(string path, string? sent, string? expected)
    {
        var response = new StartingResponse();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(response);
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;

        await Pipeline(inner =>
        {
            inner.Response.ContentType = sent;
            return response.Start();
        })(context);

        Assert.Equal(expected, context.Response.ContentType);
    }

    [Fact]
    public async Task AnInnerFailureStillRestoresTheResponseStream()
    {
        var original = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/web/";
        context.Response.Body = original;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Pipeline(_ => throw new InvalidOperationException())(context));

        Assert.Same(original, context.Response.Body);
    }

    // The default response never runs what waits for its start.
    private sealed class StartingResponse : HttpResponseFeature
    {
        private Func<Task> _start = () => Task.CompletedTask;

        public Task Start() => _start();

        public override void OnStarting(Func<object, Task> callback, object state) => _start = () => callback(state);
    }

    private static RequestDelegate Respond(string html)
        => async context =>
        {
            var bytes = Encoding.UTF8.GetBytes(html);
            context.Response.ContentType = "text/html";
            context.Response.ContentLength = bytes.Length;
            await context.Response.Body.WriteAsync(bytes);
        };

    private static RequestDelegate Pipeline(RequestDelegate inner)
    {
        var app = new ApplicationBuilder(new ServiceCollection().BuildServiceProvider());
        new WebClientPageMiddleware().Configure(next => next.Run(inner))(app);
        return app.Build();
    }

    private static async Task<DefaultHttpContext> Run(string path, RequestDelegate inner, Action<HttpRequest>? setUp = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        setUp?.Invoke(context.Request);
        await Pipeline(inner)(context);
        return context;
    }

    private static string Body(HttpContext context)
        => Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
}
