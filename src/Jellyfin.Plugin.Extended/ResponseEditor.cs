using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace Jellyfin.Plugin.Extended;

/// <summary>
/// Edits one of the server's own responses on its way out.
/// </summary>
internal static class ResponseEditor
{
    /// <summary>
    /// Lets the server answer, then sends the edited answer. Failed, compressed and other kinds of answers go out unchanged.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="next">The rest of the server.</param>
    /// <param name="mediaType">The only content type to edit.</param>
    /// <param name="edit">Returns the new body, or null to keep the server's.</param>
    /// <returns>A task.</returns>
    public static async Task RunAsync(HttpContext context, Func<Task> next, string mediaType, Func<byte[], byte[]?> edit)
    {
        // Compressed bytes can't be edited, and a 304 or a partial response has no whole body to edit.
        var requestHeaders = context.Request.Headers;
        requestHeaders.Remove(HeaderNames.AcceptEncoding);
        requestHeaders.Remove(HeaderNames.IfNoneMatch);
        requestHeaders.Remove(HeaderNames.IfModifiedSince);
        requestHeaders.Remove(HeaderNames.Range);
        requestHeaders.Remove(HeaderNames.IfRange);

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

        var body = buffer.ToArray();
        if (IsPlain(response, mediaType) && edit(body) is { } edited)
        {
            body = edited;

            // The server's validators describe the unedited body.
            response.Headers.Remove(HeaderNames.ETag);
            response.Headers.Remove(HeaderNames.LastModified);
            response.Headers.Remove(HeaderNames.AcceptRanges);
            response.ContentLength = body.Length;
        }

        // The server refuses a write, even an empty one, to an answer that can't have a body, such as a 204.
        if (body.Length > 0)
        {
            await original.WriteAsync(body, context.RequestAborted).ConfigureAwait(false);
        }
    }

    private static bool IsPlain(HttpResponse response, string mediaType)
        => response.StatusCode == StatusCodes.Status200OK
            && StringValues.IsNullOrEmpty(response.Headers.ContentEncoding)
            && MediaTypeHeaderValue.TryParse(response.ContentType, out var type)
            && type.MediaType.Equals(mediaType, StringComparison.OrdinalIgnoreCase);
}
