using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.Extended;

/// <summary>
/// Adds the screen reporting and toggle script to the web client's page, and the style that hides Forgot Password when that setting is on.
/// Anything unexpected passes through untouched: an unreported screen is better than a broken page.
/// </summary>
public sealed class WebClientPageMiddleware : IStartupFilter
{
    private const string HeadEnd = "</head>";

    // The login page marks whichever of its two forms isn't showing with .hide, and the button sits below both.
    private const string HideForgotPasswordStyle = "<style>#loginPage .visualLoginForm:not(.hide) ~ .readOnlyContent .btnForgotPassword { display: none; }</style>";

    private static readonly Regex PagePath = new(
        @"/web/(index\.html)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Lazy<string> Script = new(ReadScript);

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        => app =>
        {
            app.Use(InvokeAsync);
            next(app);
        };

    private static async Task InvokeAsync(HttpContext context, Func<Task> next)
    {
        if (!HttpMethods.IsGet(context.Request.Method)
            || !PagePath.IsMatch(context.Request.Path.Value ?? string.Empty))
        {
            await next().ConfigureAwait(false);
            return;
        }

        // shortcut: the page goes out uncompressed, fine while it is this small.
        await ResponseEditor.RunAsync(context, next, "text/html", page => WithScript(page, context.Response)).ConfigureAwait(false);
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
        var style = Plugin.Instance?.Configuration.HideForgotPassword == true ? HideForgotPasswordStyle : string.Empty;
        return Encoding.UTF8.GetBytes(html.Insert(at, $"{style}<script>{Script.Value}</script>"));
    }

    private static string ReadScript()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Jellyfin.Plugin.Extended.screen-report.js")
            ?? throw new InvalidOperationException("The screen reporting script is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
