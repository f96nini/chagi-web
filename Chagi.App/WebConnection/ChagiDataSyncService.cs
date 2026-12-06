using ITF_Taekwondo_Gradering.Logic;
using System.Globalization;

namespace ITF_Taekwondo_Gradering.WebConnection;

public static class ChagiDataSyncService
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    static readonly Uri BaseUri = new(ChagiVersion.BaseUrl);
    static readonly Lazy<ChagiDataSyncEngine> Engine = new(() => new(Http, BaseUri, FileSystem.AppDataDirectory));
    static readonly ChagiAppReleaseClient AppReleaseClient = new(Http, BaseUri);
    static readonly CompetitionSyncSchedule Schedule = new(Http, BaseUri);
    static readonly ForegroundSyncLoop Foreground = new(
        CheckWhileForegroundAsync,
        ChagiDataSyncEngine.AutomaticInterval,
        error => AppDiagnostics.Log(error, "Automatisk datasynkning"),
        onEnter: CheckOnForegroundEntryAsync);
    static DateTime _lastAppReleaseCheckUtc;
    static int _promptedVersionCode;

    static bool _initialized;
    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        try { Engine.Value.PruneOldSnapshots(); }
        catch (Exception ex) { AppDiagnostics.Log(ex, "Rensa tidigare dataversioner"); }
    }
    public static void SetForeground(bool active)
    {
        Foreground.SetForeground(active);
        if (active) MainThread.BeginInvokeOnMainThread(async () =>
        {
            try { await ResultsDataRefreshService.RefreshVisiblePagesAsync(); }
            catch (Exception ex) { AppDiagnostics.Log(ex, "Uppdatera resultat vid återgång"); }
        });
    }

    public static async Task WarmupAsync()
    {
        await SyncAsync(ChagiDataSyncTrigger.Automatic).ConfigureAwait(false);
        await CompetitorRepository.InitializeAsync().ConfigureAwait(false);
    }

    public static Task<ChagiDataSyncResult> SyncAsync(ChagiDataSyncTrigger trigger, CancellationToken cancellationToken = default)
        => Task.Run(async () =>
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, Foreground.Token);
            try
            {
                var result = await Engine.Value.SyncAsync(trigger, linked.Token).ConfigureAwait(false);
                AppDiagnostics.RecordDataSync($"{trigger}: {result.Outcome}, notModified={result.ManifestNotModified}, files={result.FilesDownloaded}, bytes={result.BytesDownloaded}");
                if (result.Outcome == ChagiDataSyncOutcome.Updated)
                {
                    // A published snapshot must also reach readers if the app backgrounds now.
                    await CompetitorRepository.ReloadFromSourceAsync().ConfigureAwait(false);
                    await MainThread.InvokeOnMainThreadAsync(() => Foreground.Token.IsCancellationRequested
                        ? Task.CompletedTask : ResultsDataRefreshService.RefreshVisiblePagesAsync()).ConfigureAwait(false);
                }
                if (trigger == ChagiDataSyncTrigger.Manual && !linked.IsCancellationRequested)
                    await ToastService.ShowAsync(result.Message).ConfigureAwait(false);
                return result;
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return new ChagiDataSyncResult { Outcome = ChagiDataSyncOutcome.Skipped, AttemptedAtUtc = DateTime.UtcNow, Message = "Synkningen pausades." };
            }
        });

    public static Task<ChagiDataSyncStatus> GetStatusAsync() => Engine.Value.GetStatusAsync();

    static Task CheckOnForegroundEntryAsync(CancellationToken token)
    {
        _ = CheckForAppUpdateAsync(token);
        return Task.WhenAll(SyncAsync(ChagiDataSyncTrigger.Foreground, token), RefreshScheduleAsync(token));
    }

    static Task CheckWhileForegroundAsync(CancellationToken token)
    {
        _ = CheckForAppUpdateAsync(token);
        return Schedule.Includes(DateOnly.FromDateTime(DateTime.Today))
            ? SyncAsync(ChagiDataSyncTrigger.Automatic, token)
            : Task.CompletedTask;
    }

    static async Task RefreshScheduleAsync(CancellationToken token)
    {
        try { await Schedule.RefreshAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { AppDiagnostics.Log(ex, "Hämta tävlingsdagar för resultatsynkning"); }
    }

    static async Task CheckForAppUpdateAsync(CancellationToken token)
    {
        if (!OperatingSystem.IsAndroid() ||
            !int.TryParse(AppInfo.Current.BuildString, NumberStyles.None, CultureInfo.InvariantCulture, out var installedVersionCode))
            return;

        var now = DateTime.UtcNow;
        if (now - _lastAppReleaseCheckUtc < ChagiDataSyncEngine.AutomaticInterval) return;
        _lastAppReleaseCheckUtc = now;

        try
        {
            var release = await AppReleaseClient.CheckAsync(installedVersionCode, token).ConfigureAwait(false);
            if (release == null || token.IsCancellationRequested) return;

            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                if (token.IsCancellationRequested || release.VersionCode <= _promptedVersionCode) return;
                var page = Shell.Current?.CurrentPage;
                if (page == null) return;

                _promptedVersionCode = release.VersionCode;
                var download = await page.DisplayAlert("Ny version av Chagi",
                    $"Chagi {release.VersionName} finns att ladda ned. Vill du hämta den nu?",
                    "Ladda ned", "Senare");
                if (!download) return;

                try
                {
                    if (!await Browser.Default.OpenAsync(release.DownloadUri, BrowserLaunchMode.External))
                        await page.DisplayAlert("Nedladdningen kunde inte öppnas", "Försök igen senare.", "OK");
                }
                catch (Exception ex)
                {
                    AppDiagnostics.Log(ex, "Öppna APK-nedladdning");
                    await page.DisplayAlert("Nedladdningen kunde inte öppnas", "Försök igen senare.", "OK");
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { AppDiagnostics.Log(ex, "Kontrollera appversion"); }
    }
}
