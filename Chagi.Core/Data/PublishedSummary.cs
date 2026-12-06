using System.Text.Json.Serialization;
using ITF_Taekwondo_Gradering.Logic;
using ITF_Taekwondo_Gradering.Models.Ranking;
using ITF_Taekwondo_Gradering.WebConnection;

namespace Chagi.Core.Data;

public sealed class PublishedSummary
{
    [JsonPropertyName("sourceVersion")]
    public string? SourceVersion { get; set; }

    [JsonPropertyName("sourceUpdated")]
    public string? SourceUpdated { get; set; }

    [JsonPropertyName("competitionCount")]
    public int CompetitionCount { get; set; }

    [JsonPropertyName("fighterCount")]
    public int FighterCount { get; set; }

    [JsonPropertyName("medalCount")]
    public int MedalCount { get; set; }

    public static PublishedSummary Build(ChagiDataManifest manifest, IReadOnlyList<Competitor> fighters)
        => new()
        {
            SourceVersion = manifest.Version,
            SourceUpdated = manifest.Updated,
            CompetitionCount = CompetitionCatalogService.BuildCatalog(fighters).Count,
            FighterCount = fighters.Count,
            MedalCount = fighters.Sum(fighter => fighter.Results.Count(result => result.Placement is >= 1 and <= 3))
        };

    public bool Matches(ChagiDataManifest manifest)
        => SourceVersion == manifest.Version && SourceUpdated == manifest.Updated &&
           CompetitionCount >= 0 && FighterCount >= 0 && MedalCount >= 0;
}
