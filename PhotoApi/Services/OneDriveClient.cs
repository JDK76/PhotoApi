using System.Net;
using System.Net.Http.Headers;

namespace PhotoApi.Services;

public sealed class OneDriveClient(HttpClient httpClient, OneDriveTokenProvider tokenProvider)
{
    /// <summary>
    /// Downloads the file at <paramref name="relativePath"/> (relative to the OneDrive root) into <paramref name="destination"/>.
    /// Returns false if the file doesn't exist.
    /// </summary>
    public async Task<bool> DownloadAsync(string relativePath, Stream destination, CancellationToken cancellationToken)
    {
        var encodedPath = string.Join('/', relativePath.Split('/').Select(Uri.EscapeDataString));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"me/drive/root:/{encodedPath}:/content");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", await tokenProvider.GetAccessTokenAsync(cancellationToken));

        // Graph redirects to a pre-authenticated download URL; HttpClient strips the Authorization header on redirect.
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        await response.Content.CopyToAsync(destination, cancellationToken);
        return true;
    }
}
