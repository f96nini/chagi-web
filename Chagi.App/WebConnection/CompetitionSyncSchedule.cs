using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ITF_Taekwondo_Gradering.WebConnection;

public sealed class CompetitionSyncSchedule(HttpClient client, Uri baseUri)
{
    volatile HashSet<DateOnly> _dates = [];

    public bool Includes(DateOnly date) => _dates.Contains(date);

    public async Task RefreshAsync(CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUri, "competition-sync-days.json"));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        using var response = await client.SendAsync(request, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var schedule = await JsonSerializer.DeserializeAsync<ScheduleFile>(stream, cancellationToken: token).ConfigureAwait(false);
        if (schedule?.Dates is not { } dates)
            throw new InvalidDataException("Tävlingsdatum saknas i competition-sync-days.json.");
        token.ThrowIfCancellationRequested();
        _dates = dates.ToHashSet();
    }

    sealed class ScheduleFile
    {
        [JsonPropertyName("dates")]
        public DateOnly[]? Dates { get; set; }
    }
}
