using System.Security.Cryptography;
using System.Text.Json;
using Chagi.Core.Data;
using ITF_Taekwondo_Gradering.Logic;
using ITF_Taekwondo_Gradering.Models.Ranking;
using ITF_Taekwondo_Gradering.WebConnection;

if (args.Length != 1)
    throw new ArgumentException("Usage: Chagi.Summary <chagi-data-directory>");

var root = Path.GetFullPath(args[0]);
var manifestPath = Path.Combine(root, "manifest.json");
var manifest = JsonSerializer.Deserialize<ChagiDataManifest>(File.ReadAllText(manifestPath))
    ?? throw new InvalidDataException("Manifest saknas.");
var entries = DataIntegrity.ValidateManifest(manifest);

string ReadVerified(ChagiDataManifestFile entry)
{
    var path = Path.Combine(root, entry.Path.Replace('/', Path.DirectorySeparatorChar));
    var bytes = File.ReadAllBytes(path);
    if (!DataIntegrity.MatchesChecksum(bytes, entry))
        throw new InvalidDataException($"Felaktig checksumma: {entry.Path}");
    return System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
}

var resultFiles = entries
    .Where(entry => entry.Path.StartsWith("results/", StringComparison.Ordinal) &&
                    entry.Path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
    .Select(entry => (entry.Path, ReadVerified(entry)))
    .ToList();
var history = new List<CompetitionMatchHistory>();
var indexEntry = entries.SingleOrDefault(entry => entry.Path == "matches/index.json");
if (indexEntry != null)
{
    foreach (var item in CompetitionMatchParser.ParseIndex(ReadVerified(indexEntry))
                 .Where(item => item.CompetitionDate.Date <= DateTime.Today))
    {
        var matchEntry = entries.SingleOrDefault(entry => entry.Path == "matches/" + item.File)
            ?? throw new InvalidDataException($"Matchfil saknas i manifestet: {item.File}");
        history.Add(new CompetitionMatchHistory(item.CompetitionDate, item.CompetitionName,
            CompetitionMatchParser.DeserializeMatches(ReadVerified(matchEntry))));
    }
}

var fighters = CompetitorResultsParser.Parse(resultFiles, history);
var summary = PublishedSummary.Build(manifest, fighters);
var options = new JsonSerializerOptions { WriteIndented = true };
var summaryPath = Path.Combine(root, "summary.json");
var summaryJson = JsonSerializer.Serialize(summary, options) + Environment.NewLine;
var summaryChanged = !File.Exists(summaryPath) ||
    !string.Equals(File.ReadAllText(summaryPath), summaryJson, StringComparison.Ordinal);
if (summaryChanged) File.WriteAllText(summaryPath, summaryJson);

var summaryHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(summaryPath))).ToLowerInvariant();
var manifestEntry = entries.SingleOrDefault(entry => entry.Path == "summary.json");
var manifestChanged = manifestEntry == null || !string.Equals(manifestEntry.Sha256, summaryHash, StringComparison.OrdinalIgnoreCase);
if (manifestEntry == null)
    manifest.Files.Add(new ChagiDataManifestFile { Path = "summary.json", Sha256 = summaryHash });
else
    manifestEntry.Sha256 = summaryHash;
if (manifestChanged)
    File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, options) + Environment.NewLine);

Console.WriteLine($"SUMMARY_FILE_CHANGED={(summaryChanged ? 1 : 0)}");
Console.WriteLine($"MANIFEST_FILE_CHANGED={(manifestChanged ? 1 : 0)}");
Console.WriteLine($"Tävlingar: {summary.CompetitionCount}, fighters: {summary.FighterCount}, medaljer: {summary.MedalCount}");
