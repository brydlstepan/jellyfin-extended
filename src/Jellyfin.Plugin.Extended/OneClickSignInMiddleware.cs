using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace Jellyfin.Plugin.Extended;

/// <summary>
/// Tells the login page which visible profiles have no password, so it signs in to them with one click.
/// Jellyfin still checks the empty password. Anything unexpected passes through untouched: an extra click is better than a broken login page.
/// </summary>
public sealed class OneClickSignInMiddleware : IStartupFilter
{
    // The type name Jellyfin stores with each user. Its assembly isn't in a package a plugin can reference.
    private const string DefaultProvider = "Jellyfin.Server.Implementations.Users.DefaultAuthenticationProvider";

    private static readonly Regex PublicUsersPath = new(
        @"/Users/Public/?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly ILogger<OneClickSignInMiddleware> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OneClickSignInMiddleware"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public OneClickSignInMiddleware(ILogger<OneClickSignInMiddleware> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        => app =>
        {
            app.Use(InvokeAsync);
            next(app);
        };

    private async Task InvokeAsync(HttpContext context, Func<Task> next)
    {
        if (!HttpMethods.IsGet(context.Request.Method)
            || !PublicUsersPath.IsMatch(context.Request.Path.Value ?? string.Empty)
            || Plugin.Instance?.OneClickSignIn != true)
        {
            await next().ConfigureAwait(false);
            return;
        }

        // Compressed bytes can't be edited, and a 304 has no users to edit.
        context.Request.Headers.Remove(HeaderNames.AcceptEncoding);
        context.Request.Headers.Remove(HeaderNames.IfNoneMatch);
        context.Request.Headers.Remove(HeaderNames.IfModifiedSince);

        var response = context.Response;
        var original = response.Body;
        using var buffer = new MemoryStream();
        response.Body = buffer;
        try
        {
            await next().ConfigureAwait(false);
        }
        finally
        {
            response.Body = original;
        }

        byte[]? marked = null;
        try
        {
            marked = IsPlainJson(response) ? Mark(buffer.ToArray(), context) : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "One-click sign-in skipped for {Path}", context.Request.Path);
        }

        if (marked is null)
        {
            buffer.Position = 0;
            await buffer.CopyToAsync(original, context.RequestAborted).ConfigureAwait(false);
            return;
        }

        // Any validators describe the response without the marks.
        response.Headers.Remove(HeaderNames.ETag);
        response.Headers.Remove(HeaderNames.LastModified);
        response.ContentLength = marked.Length;
        await original.WriteAsync(marked, context.RequestAborted).ConfigureAwait(false);
    }

    private static bool IsPlainJson(HttpResponse response)
        => response.StatusCode == StatusCodes.Status200OK
            && StringValues.IsNullOrEmpty(response.Headers.ContentEncoding)
            && MediaTypeHeaderValue.TryParse(response.ContentType, out var type)
            && type.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase);

    private static byte[]? Mark(byte[] json, HttpContext context)
    {
        var matching = context.RequestServices.GetRequiredService<IUserManager>().GetUsers()
            .Where(HasNoPassword)
            .Select(u => u.Id)
            .ToHashSet();
        var values = FindHasPassword(json, matching);
        if (values.Count == 0)
        {
            return null;
        }

        // Only these bytes change, so the rest of the response stays exactly as the server wrote it.
        using var marked = new MemoryStream(json.Length + values.Count);
        var from = 0;
        foreach (var at in values)
        {
            marked.Write(json, from, at - from);
            marked.Write("false"u8);
            from = at + "true".Length;
        }

        marked.Write(json, from, json.Length - from);
        return marked.ToArray();
    }

    private static bool HasNoPassword(User user)
        => string.IsNullOrEmpty(user.Password)
            && string.Equals(user.AuthenticationProviderId, DefaultProvider, StringComparison.OrdinalIgnoreCase)
            && !user.HasPermission(PermissionKind.IsDisabled)
            && !user.HasPermission(PermissionKind.IsAdministrator);

    // Gets where each matching user's own "HasPassword": true value starts, in order.
    private static List<int> FindHasPassword(byte[] json, HashSet<Guid> matching)
    {
        var found = new List<int>();
        var reader = new Utf8JsonReader(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray)
        {
            return found;
        }

        var id = Guid.Empty;
        var at = -1;
        while (reader.Read())
        {
            if (reader.CurrentDepth == 1 && reader.TokenType == JsonTokenType.StartObject)
            {
                id = Guid.Empty;
                at = -1;
            }
            else if (reader.CurrentDepth == 1 && reader.TokenType == JsonTokenType.EndObject)
            {
                if (at >= 0 && matching.Contains(id))
                {
                    found.Add(at);
                }
            }
            else if (reader.CurrentDepth == 2 && reader.TokenType == JsonTokenType.PropertyName)
            {
                // Clients can ask for either casing.
                var isId = reader.ValueTextEquals("Id") || reader.ValueTextEquals("id");
                var isHasPassword = reader.ValueTextEquals("HasPassword") || reader.ValueTextEquals("hasPassword");
                reader.Read();
                if (isId && reader.TokenType == JsonTokenType.String)
                {
                    _ = Guid.TryParse(reader.GetString(), out id);
                }
                else if (isHasPassword && reader.TokenType == JsonTokenType.True)
                {
                    at = (int)reader.TokenStartIndex;
                }
            }
        }

        return found;
    }
}
