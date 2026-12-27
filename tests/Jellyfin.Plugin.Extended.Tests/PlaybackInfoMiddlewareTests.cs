using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.Extended.Tests;

// The running plugin is a static, so the classes that create one can't run at the same time.
[Collection(nameof(Plugin))]
public class PlaybackInfoMiddlewareTests
{
    private const string PlaybackInfo = "/Items/0123456789abcdef0123456789abcdef/PlaybackInfo";
    private const string Profile = """{"DeviceProfile":{"Name":"é"}}""";

    private readonly Plugin _plugin = TestPlugin.Create();

    [Theory]
    [InlineData(HdrMode.Off, null, true)]
    [InlineData(HdrMode.Auto, "sdr", true)]
    [InlineData(HdrMode.Auto, null, false)]
    [InlineData(HdrMode.On, "sdr", false)]
    public async Task LimitsTheRequestOnlyWhenTheDeviceShouldGetSdr(HdrMode mode, string? screen, bool limited)
    {
        _plugin.SetMode("phone", mode);

        var (body, length) = await Send(Profile, request => request.Headers[ScreenReport.HeaderName] = screen);

        Assert.Equal(limited ? SdrProfile.Rewrite(Profile) : Profile, body);
        Assert.Equal(Encoding.UTF8.GetByteCount(body), length);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("")]
    public async Task PassesUnexpectedBodiesThroughWhole(string sent)
    {
        _plugin.SetMode("phone", HdrMode.Off);

        Assert.Equal(sent, (await Send(sent)).Body);
    }

    [Fact]
    public async Task PassesTheRequestThroughWhenTheDeviceLookupFails()
    {
        _plugin.SetMode("phone", HdrMode.Off);

        Assert.Equal(Profile, (await Send(Profile, lookupFails: true)).Body);
    }

    [Fact]
    public async Task LeavesOtherPathsUntouched()
    {
        _plugin.SetMode("phone", HdrMode.Off);

        Assert.Equal(Profile, (await Send(Profile, request => request.Path = "/Items/Latest")).Body);
    }

    // Returns what the server receives.
    private static async Task<(string Body, long? Length)> Send(string body, Action<HttpRequest>? setUp = null, bool lookupFails = false)
    {
        var authorization = Stub<IAuthorizationContext>.Create((_, _) => lookupFails
            ? throw new InvalidOperationException()
            : Task.FromResult(new AuthorizationInfo { DeviceId = "phone" }));
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(authorization).BuildServiceProvider()
        };
        var bytes = Encoding.UTF8.GetBytes(body);
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = PlaybackInfo;
        context.Request.Body = new MemoryStream(bytes);
        context.Request.ContentLength = bytes.Length;
        setUp?.Invoke(context.Request);

        var received = string.Empty;
        var app = new ApplicationBuilder(context.RequestServices);
        new PlaybackInfoMiddleware(NullLogger<PlaybackInfoMiddleware>.Instance).Configure(next => next.Run(async inner =>
        {
            using var reader = new StreamReader(inner.Request.Body, Encoding.UTF8);
            received = await reader.ReadToEndAsync();
        }))(app);
        await app.Build()(context);
        return (received, context.Request.ContentLength);
    }
}
