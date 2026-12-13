namespace IptvPlayer.Engine.ViewModels;

/// <summary>Meerdere versies van een film of serie staan als één titel in de lijst; bij openen kies je welke.</summary>
public sealed partial class ChannelsViewModel
{
    /// <summary>Eén item per titel (zenders blijven allemaal staan). Een favoriet of de Nederlandse versie vertegenwoordigt de rest.</summary>
    internal static IEnumerable<PersonalChannel> Bundle(IEnumerable<PersonalChannel> items) =>
        items.GroupBy(p => p.Kind == ContentKind.Live ? p.Id : p.Kind + "|" + Titles.Key(p.DisplayName))
             .Select(g => Preferred(g).First());

    private static IEnumerable<PersonalChannel> Preferred(IEnumerable<PersonalChannel> versions) =>
        versions.OrderByDescending(p => p.IsFavorite).ThenByDescending(p => Titles.Language(p.Name) == "NL");

    /// <summary>Openen vanuit de lijst of het posterraster.</summary>
    internal void Open(ChannelRow row)
    {
        if (ChooseVersion(row.Model) is not { } chosen) return;
        Play(ReferenceEquals(chosen, row.Model) ? row : RowFor(chosen));
    }

    /// <summary>Vraagt welke versie je wilt als er meer zijn. Null: geannuleerd.</summary>
    public PersonalChannel? ChooseVersion(PersonalChannel item)
    {
        if (item.Kind == ContentKind.Live) return item;
        var key = Titles.Key(item.DisplayName);
        var versions = Preferred(_library.Ordered().Where(p => p.Kind == item.Kind && Titles.Key(p.DisplayName) == key)).ToList();
        if (versions.Count < 2) return item;

        var options = versions.Select((p, i) => new ChannelChoice(p.Id, VersionName(p, i), VersionDetail(p), false)).ToList();
        var id = _dialogs.PickOne($"{item.DisplayName}: kies een versie", options);
        return versions.FirstOrDefault(p => p.Id == id);
    }

    private static string VersionName(PersonalChannel p, int index) =>
        string.Join(" · ", new[] { $"Versie {index + 1}", Titles.Language(p.Name), Titles.Quality(p.Name) }.Where(s => s is not null));

    private static string VersionDetail(PersonalChannel p)
    {
        // Films hebben een bestand met een extensie; een serie heeft geen eigen link.
        var ext = Uri.TryCreate(p.Url, UriKind.Absolute, out var url) ? Path.GetExtension(url.AbsolutePath).TrimStart('.') : "";
        return ext.Length is > 1 and < 5 ? $"{p.Group} · {ext.ToUpperInvariant()}" : p.Group;
    }
}
