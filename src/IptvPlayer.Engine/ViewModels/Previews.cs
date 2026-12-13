namespace IptvPlayer.Engine.ViewModels;

/// <summary>Momentopnamen van zenders voor kaarten (beginscherm en Sport).</summary>
internal static class Previews
{
    /// <summary>Hoeveel zenders tegelijk een beeld laten maken (snel, maar zonder de provider te veel verbindingen te laten tellen).</summary>
    private const int Workers = 3;

    public static string Key(PersonalChannel p) => p.SourceId + "|" + p.Id;

    /// <summary>
    /// Maakt van elke zender een nieuw beeld, een paar tegelijk, en geeft het pad door.
    /// Stopt zodra <paramref name="busy"/> waar is: een provider laat vaak maar een paar verbindingen toe.
    /// </summary>
    public static Task CaptureAsync(IThumbnailService thumbnails, IReadOnlyList<(PersonalChannel Channel, Action<string> Set)> todo,
        Func<bool> busy, CancellationToken ct)
    {
        var next = -1;

        async Task Worker()
        {
            try
            {
                while (true)
                {
                    var i = Interlocked.Increment(ref next);
                    if (i >= todo.Count) return;
                    var (channel, set) = todo[i];
                    if (ct.IsCancellationRequested || busy()) return;
                    if (!PlayableUrl.IsAllowed(channel.Url)) continue;

                    var path = await thumbnails.CaptureAsync(Key(channel), channel.Url, ct);
                    if (path is not null && !ct.IsCancellationRequested) set(path);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException) { }
        }

        return Task.WhenAll(Enumerable.Range(0, Math.Min(Workers, todo.Count)).Select(_ => Worker()));
    }
}
