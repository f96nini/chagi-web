using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ITF_Taekwondo_Gradering.WebConnection;

public sealed record AvailableAndroidAppRelease(int VersionCode, string VersionName, Uri DownloadUri);

public sealed class ChagiAppReleaseClient(HttpClient client, Uri baseUri)
{
    static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<AvailableAndroidAppRelease?> CheckAsync(int installedVersionCode, CancellationToken token = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUri, "app-release.json"));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var release = await JsonSerializer.DeserializeAsync<AppReleaseManifest>(stream, JsonOptions, token).ConfigureAwait(false);
        var android = release?.Android;
        if (android == null || android.VersionCode <= installedVersionCode) return null;

        if (android.VersionCode < 1 || android.VersionName == null ||
            !Regex.IsMatch(android.VersionName, @"^\d+(?:\.\d+){1,2}$") ||
            android.ApkPath != $"downloads/Chagi-v{android.VersionName}.apk")
            throw new InvalidDataException("Ogiltig Android-release i app-release.json.");

        return new AvailableAndroidAppRelease(android.VersionCode, android.VersionName, new Uri(baseUri, android.ApkPath));
    }

    sealed class AppReleaseManifest
    {
        public AndroidRelease? Android { get; set; }
    }

    sealed class AndroidRelease
    {
        public int VersionCode { get; set; }
        public string? VersionName { get; set; }
        public string? ApkPath { get; set; }
    }
}
