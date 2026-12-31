using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.Extended.Tests;

// The running plugin is a static, so the classes that create one can't run at the same time.
[Collection(nameof(Plugin))]
public class OneClickSignInTests
{
    private const string DefaultProvider = "Jellyfin.Server.Implementations.Users.DefaultAuthenticationProvider";
    private const string PublicUsers = "/Users/Public";

    private readonly Plugin _plugin = TestPlugin.Create();

    [Fact]
    public void Setting_IsOffByDefault()
    {
        Assert.False(new PluginConfiguration().OneClickSignIn);
        Assert.False(new SettingsController().GetSettings().Value!.OneClickSignIn);
    }

    [Fact]
    public void Setting_IsSavedAndKeepsTheDeviceSettings()
    {
        _plugin.SetMode("phone", HdrMode.Off);

        var result = new SettingsController().SetSettings(new() { OneClickSignIn = true });

        Assert.IsType<NoContentResult>(result);
        Assert.True(new SettingsController().GetSettings().Value!.OneClickSignIn);
        Assert.Equal(HdrMode.Off, _plugin.GetMode("phone"));
    }

    [Fact]
    public void Setting_ChangesOnlyWhatIsGiven()
    {
        var controller = new SettingsController();
        controller.SetSettings(new() { OneClickSignIn = true });
        controller.SetSettings(new() { HideForgotPassword = true });

        Assert.True(controller.GetSettings().Value!.OneClickSignIn);
        Assert.True(controller.GetSettings().Value!.HideForgotPassword);

        controller.SetSettings(new() { OneClickSignIn = false });

        Assert.False(controller.GetSettings().Value!.OneClickSignIn);
        Assert.True(controller.GetSettings().Value!.HideForgotPassword);
    }

    public static TheoryData<string> Settings => new(typeof(ServerSettings).GetProperties().Select(p => p.Name));

    [Theory]
    [MemberData(nameof(Settings))]
    public void EachSetting_IsOffUntilSavedAndChangesNoOther(string name)
    {
        var controller = new SettingsController();
        var before = Values();
        Assert.True(before[name] is false or Theme.None);

        var changes = new ServerSettings();
        object on = before[name] is false ? true : Theme.CinematicDark;
        typeof(ServerSettings).GetProperty(name)!.SetValue(changes, on);
        Assert.IsType<NoContentResult>(controller.SetSettings(changes));

        before[name] = on;
        Assert.Equal(before, Values());
        Assert.Equal(on, typeof(PluginConfiguration).GetProperty(name)!.GetValue(_plugin.Configuration));

        Dictionary<string, object?> Values()
        {
            var settings = controller.GetSettings().Value!;
            return typeof(ServerSettings).GetProperties().ToDictionary(p => p.Name, p => p.GetValue(settings));
        }
    }

    [Fact]
    public void Theme_IsNoneUntilAnotherIsSaved()
    {
        var controller = new SettingsController();
        Assert.Equal(Theme.None, controller.GetSettings().Value!.Theme);

        Assert.IsType<NoContentResult>(controller.SetSettings(new() { Theme = Theme.CinematicDark }));
        controller.SetSettings(new() { OneClickSignIn = true });

        Assert.Equal(Theme.CinematicDark, controller.GetSettings().Value!.Theme);
    }

    [Fact]
    public void Setting_KeepsBothOfTwoChangesMadeAtTheSameMoment()
    {
        var controller = new SettingsController();
        for (var i = 0; i < 500; i++)
        {
            controller.SetSettings(new() { OneClickSignIn = false, HideForgotPassword = false });

            Parallel.Invoke(
                () => controller.SetSettings(new() { OneClickSignIn = true }),
                () => controller.SetSettings(new() { HideForgotPassword = true }));

            Assert.True(_plugin.Configuration.OneClickSignIn && _plugin.Configuration.HideForgotPassword, $"Lost one in round {i}");
        }
    }

    [Fact]
    public void Setting_RefusesARequestThatChangesNothing()
        => Assert.IsType<BadRequestResult>(new SettingsController().SetSettings(new()));

    [Theory]
    [InlineData(nameof(SettingsController.GetSettings))]
    [InlineData(nameof(SettingsController.SetSettings))]
    public void Endpoints_AreAdminOnly(string action)
    {
        var authorize = typeof(SettingsController).GetMethod(action)!.GetCustomAttribute<AuthorizeAttribute>();

        Assert.Equal("RequiresElevation", authorize?.Policy);
    }

    [Fact]
    public async Task Off_LeavesTheRequestAndResponseUntouched()
    {
        var user = NewUser();
        var json = Json(user);

        var context = await Run(json, [user], request =>
        {
            request.Headers.AcceptEncoding = "gzip";
            request.Headers.IfNoneMatch = "\"abc\"";
        });

        Assert.Equal(json, Body(context));
        Assert.Equal("gzip", context.Request.Headers.AcceptEncoding);
        Assert.Equal("\"abc\"", context.Request.Headers.IfNoneMatch);
        Assert.Equal("\"abc\"", context.Response.Headers.ETag);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task On_MarksAUserWithNoPassword(string? stored)
    {
        _plugin.SaveSettings(new() { OneClickSignIn = true });
        var open = NewUser("open", password: stored);
        var locked = NewUser("locked", password: "$PBKDF2$hash");

        var context = await Run(Json(open, locked), [open, locked]);

        // Only the one value differs: the escapes, spacing and nested HasPassword stay as the server wrote them.
        Assert.Equal(Json(open, locked).Replace(Entry(open), Entry(open, "false"), StringComparison.Ordinal), Body(context));
        Assert.Equal(((MemoryStream)context.Response.Body).Length, context.Response.ContentLength);
        Assert.False(context.Response.Headers.ContainsKey("ETag"));
    }

    [Fact]
    public async Task On_MarksCamelCaseResponses()
    {
        _plugin.SaveSettings(new() { OneClickSignIn = true });
        var user = NewUser();

        var context = await Run($$"""[{"hasPassword":true,"id":"{{user.Id:N}}"}]""", [user]);

        Assert.Equal($$"""[{"hasPassword":false,"id":"{{user.Id:N}}"}]""", Body(context));
    }

    [Fact]
    public async Task On_NeverMarksAnAdministrator()
    {
        var user = NewUser();
        user.SetPermission(PermissionKind.IsAdministrator, true);

        await AssertUntouched(user);
    }

    [Fact]
    public async Task On_NeverMarksADisabledUser()
    {
        var user = NewUser();
        user.SetPermission(PermissionKind.IsDisabled, true);

        await AssertUntouched(user);
    }

    [Fact]
    public async Task On_NeverMarksAUserOfAnotherProvider()
        => await AssertUntouched(NewUser(provider: "Jellyfin.Plugin.LDAP_Auth.LdapAuthenticationProviderPlugin"));

    [Fact]
    public async Task On_NeverAddsAUserTheServerLeftOut()
    {
        _plugin.SaveSettings(new() { OneClickSignIn = true });
        var hidden = NewUser("hidden");
        hidden.SetPermission(PermissionKind.IsHidden, true);

        Assert.Equal("[]", Body(await Run("[]", [hidden])));
    }

    [Fact]
    public async Task On_AsksForAPlainFullResponse()
    {
        _plugin.SaveSettings(new() { OneClickSignIn = true });

        var context = await Run("[]", [], request =>
        {
            request.Headers.AcceptEncoding = "gzip, br";
            request.Headers.IfNoneMatch = "\"abc\"";
        });

        Assert.Empty(context.Request.Headers);
    }

    [Theory]
    [InlineData("/jellyfin/Users/Public")]
    [InlineData("/users/public/")]
    public async Task On_WorksWithABaseUrlAndAnyCase(string path)
    {
        _plugin.SaveSettings(new() { OneClickSignIn = true });
        var user = NewUser();

        Assert.Equal(Json(user).Replace(Entry(user), Entry(user, "false"), StringComparison.Ordinal), Body(await Run(Json(user), [user], request => request.Path = path)));
    }

    [Theory]
    [InlineData("/Users")]
    [InlineData("/Users/Public/More")]
    public async Task On_LeavesOtherPathsUntouched(string path)
        => await AssertUntouched(NewUser(), request => request.Path = path);

    [Fact]
    public async Task On_LeavesOtherMethodsUntouched()
        => await AssertUntouched(NewUser(), request => request.Method = HttpMethods.Post);

    [Fact]
    public async Task On_LeavesFailedResponsesUntouched()
        => await AssertUntouched(NewUser(), respond: response => response.StatusCode = StatusCodes.Status503ServiceUnavailable);

    [Fact]
    public async Task On_LeavesOtherContentTypesUntouched()
        => await AssertUntouched(NewUser(), respond: response => response.ContentType = "text/html");

    [Fact]
    public async Task On_LeavesCompressedResponsesUntouched()
        => await AssertUntouched(NewUser(), respond: response => response.Headers.ContentEncoding = "gzip");

    [Theory]
    [InlineData("")]
    [InlineData("{not json")]
    [InlineData("{\"HasPassword\":true}")]
    [InlineData("[{\"Id\":5,\"HasPassword\":true}]")]
    [InlineData("[{\"HasPassword\":true}]")]
    public async Task On_LeavesUnexpectedBodiesUntouched(string body)
    {
        _plugin.SaveSettings(new() { OneClickSignIn = true });

        Assert.Equal(body, Body(await Run(body, [NewUser()])));
    }

    [Fact]
    public async Task On_AFailedUserLookupLeavesTheResponseUntouched()
    {
        _plugin.SaveSettings(new() { OneClickSignIn = true });
        var json = Json(NewUser());

        Assert.Equal(json, Body(await Run(json, null)));
    }

    [Fact]
    public async Task On_AnInnerFailureStillRestoresTheResponseStream()
    {
        _plugin.SaveSettings(new() { OneClickSignIn = true });
        var original = new MemoryStream();
        var context = NewContext([]);
        context.Response.Body = original;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Pipeline(_ => throw new InvalidOperationException())(context));

        Assert.Same(original, context.Response.Body);
    }

    private async Task AssertUntouched(User user, Action<HttpRequest>? setUp = null, Action<HttpResponse>? respond = null)
    {
        _plugin.SaveSettings(new() { OneClickSignIn = true });

        var context = await Run(Json(user), [user], setUp, respond);

        Assert.Equal(Json(user), Body(context));
        Assert.Equal("\"abc\"", context.Response.Headers.ETag);
    }

    private static User NewUser(string name = "open", string? password = null, string provider = DefaultProvider)
    {
        var user = new User(name, provider, "reset") { Password = password };
        user.AddDefaultPermissions();
        return user;
    }

    private static string Entry(User user, string hasPassword = "true")
        => $$"""{"Name":"{{user.Username}} \u0026 co", "Configuration":{"HasPassword":true},"Id":"{{user.Id:N}}","HasPassword":{{hasPassword}},"HasConfiguredPassword":true}""";

    private static string Json(params User[] users)
        => "[" + string.Join(",", users.Select(u => Entry(u))) + "]";

    private static DefaultHttpContext NewContext(User[]? users)
    {
        var manager = Stub<IUserManager>.Create((method, _) => method.Name == nameof(IUserManager.GetUsers)
            ? users ?? throw new InvalidOperationException()
            : null);
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(manager).BuildServiceProvider()
        };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = PublicUsers;
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static RequestDelegate Pipeline(RequestDelegate inner)
    {
        var app = new ApplicationBuilder(new ServiceCollection().BuildServiceProvider());
        new OneClickSignInMiddleware(NullLogger<OneClickSignInMiddleware>.Instance).Configure(next => next.Run(inner))(app);
        return app.Build();
    }

    private static async Task<DefaultHttpContext> Run(string body, User[]? users, Action<HttpRequest>? setUp = null, Action<HttpResponse>? respond = null)
    {
        var context = NewContext(users);
        setUp?.Invoke(context.Request);
        await Pipeline(async inner =>
        {
            inner.Response.ContentType = "application/json; charset=utf-8";
            inner.Response.Headers.ETag = "\"abc\"";
            respond?.Invoke(inner.Response);
            await inner.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(body));
        })(context);
        return context;
    }

    private static string Body(HttpContext context)
        => Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
}
