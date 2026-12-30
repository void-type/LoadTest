using System.Net;

namespace LoadTest.Helpers;

/// <summary>
/// Follows redirects like <see cref="SocketsHttpHandler"/>, except that custom headers aren't sent to other sites.
/// The inner handler must not follow redirects itself.
/// </summary>
public sealed class RedirectHandler : DelegatingHandler
{
    private const int MaxRedirects = 50;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);

        for (var i = 0; i < MaxRedirects; i++)
        {
            var redirectUri = GetRedirectUri(request.RequestUri, response);

            if (redirectUri is null)
            {
                break;
            }

            if (ShouldChangeToGet(request.Method, response.StatusCode))
            {
                request.Method = HttpMethod.Get;
                request.Content = null;
            }

            response.Dispose();

            request.RequestUri = redirectUri;
            HttpRequestHelper.ApplyAllowedHeaders(request);

            response = await base.SendAsync(request, cancellationToken);
        }

        return response;
    }

    private static Uri? GetRedirectUri(Uri? requestUri, HttpResponseMessage response)
    {
        var location = response.Headers.Location;

        if (requestUri is null || location is null || response.StatusCode is not (
            HttpStatusCode.MultipleChoices or
            HttpStatusCode.MovedPermanently or
            HttpStatusCode.Found or
            HttpStatusCode.SeeOther or
            HttpStatusCode.TemporaryRedirect or
            HttpStatusCode.PermanentRedirect))
        {
            return null;
        }

        if (!Uri.TryCreate(requestUri, location, out var redirectUri))
        {
            return null;
        }

        // Don't follow redirects from HTTPS to HTTP, or to other schemes.
        var isAllowed = redirectUri.Scheme == Uri.UriSchemeHttps ||
            (redirectUri.Scheme == Uri.UriSchemeHttp && requestUri.Scheme == Uri.UriSchemeHttp);

        return isAllowed ? redirectUri : null;
    }

    private static bool ShouldChangeToGet(HttpMethod method, HttpStatusCode statusCode)
    {
        return statusCode switch
        {
            HttpStatusCode.MultipleChoices or HttpStatusCode.MovedPermanently or HttpStatusCode.Found => method == HttpMethod.Post,
            HttpStatusCode.SeeOther => method != HttpMethod.Get && method != HttpMethod.Head,
            _ => false,
        };
    }
}
