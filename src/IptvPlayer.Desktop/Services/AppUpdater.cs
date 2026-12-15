using System.Windows;
using Velopack;
using Velopack.Sources;

namespace IptvPlayer.Desktop.Services;

/// <summary>
/// Kijkt bij het starten of er een nieuwe versie in de GitHub Releases staat en vraagt of die nu geïnstalleerd mag worden.
/// Doet niets als de app niet via de installer is geïnstalleerd (bijv. een losse publish of tijdens het ontwikkelen).
/// </summary>
internal static class AppUpdater
{
    private const string Repository = "https://github.com/JM-EVA/EyePTV";

    public static async Task CheckAsync()
    {
        try
        {
            var manager = new UpdateManager(new GithubSource(Repository, null, false));
            if (!manager.IsInstalled) return;

            var update = await manager.CheckForUpdatesAsync();
            if (update is null) return;

            await manager.DownloadUpdatesAsync(update);
            var answer = MessageBox.Show(
                $"EyePTV {update.TargetFullRelease.Version} is klaar om te installeren.\n\nNu herstarten en bijwerken?",
                "EyePTV: nieuwe versie", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes) manager.ApplyUpdatesAndRestart(update);
            else manager.WaitExitThenApplyUpdates(update); // anders bij het afsluiten
        }
        catch (Exception)
        {
            // Geen internet of nog geen release: updaten is nooit een reden om de app te storen.
        }
    }
}
