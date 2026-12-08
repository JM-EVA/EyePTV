using System.Windows.Input;

namespace IptvPlayer.Engine.ViewModels;

public sealed partial class ChannelsViewModel
{
    /// <summary>Zoveel titels tonen we maximaal als tegels (alles tegelijk maken is te zwaar bij tienduizenden films).</summary>
    public const int BrowseLimit = 240;

    private bool _browsing;

    /// <summary>
    /// Films en Series openen op een scherm met posters (op naam; de groepen staan links) in plaats van op de speler. Alleen zolang
    /// er niets speelt: de videospeler is een eigen Windows-venster en zou over dit scherm heen blijven staan.
    /// </summary>
    public bool ShowBrowse => _browsing && _selectedKind != ContentKind.Live && _current is null && _openSeries is null
                              && _kindCounts[(int)_selectedKind] > 0;

    /// <summary>De films of series van de gekozen groep, als posters.</summary>
    public IReadOnlyList<ChannelRow> BrowseTitles => ShowBrowse ? _rows.Take(BrowseLimit).ToList() : Array.Empty<ChannelRow>();

    public bool BrowseTitlesTruncated => ShowBrowse && _rows.Count > BrowseLimit;
    public bool HasNoBrowseTitles => ShowBrowse && _rows.Count == 0;

    public string BrowseTitle => _selectedGroup == AllGroups ? KindText.Plural(_selectedKind, capital: true) : _selectedGroup;

    public string BrowseTruncatedText => $"Eerste {BrowseLimit} van {_rows.Count} getoond. Kies een groep of typ in het zoekvak om te verfijnen.";

    // Na het opbouwen van de lijst (Reload) het posterscherm verversen.
    private void RaiseBrowseTitles()
    {
        Raise(nameof(ShowBrowse));
        Raise(nameof(BrowseTitles));
        Raise(nameof(BrowseTitlesTruncated));
        Raise(nameof(HasNoBrowseTitles));
        Raise(nameof(BrowseTitle));
        Raise(nameof(BrowseTruncatedText));
    }
}
