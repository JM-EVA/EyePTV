using System.Windows.Input;

namespace IptvPlayer.Engine.ViewModels;

/// <summary>Een sportuitzending, met de acties uit de gids (kijken, herinneren, opnemen).</summary>
public sealed record SportRow(PersonalChannel Channel, string Sport, GuideProgrammeRow Row, double Progress, string WhenText)
{
    public string ChannelName => Channel.DisplayName;
    public string? LogoUrl => Channel.LogoUrl;
}

/// <summary>Een sportzender zonder gidsinformatie: alleen kijken.</summary>
public sealed record SportChannelRow(string Name, string? LogoUrl, ICommand WatchCommand);

/// <summary>Het Sportcenter: wat er nu en de komende 24 uur aan sport op de zenders in je eigen lijst is.</summary>
public sealed class SportViewModel : ObservableObject
{
    public const string All = "Alles";

    /// <summary>Zoveel komende uitzendingen tonen we hooguit.</summary>
    public const int UpcomingLimit = 150;

    private readonly Library _library;
    private readonly EpgService _epg;
    private readonly Func<DateTime> _utcNow;
    private string _selectedCategory = All;
    private string _searchText = "";
    private DateTime _nextChange = DateTime.MaxValue;

    public SportViewModel(Library library, EpgService epg, GuideViewModel guide, Func<DateTime>? utcNow = null,
        ReminderManager? reminders = null)
    {
        _library = library;
        _epg = epg;
        Guide = guide;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        if (reminders is not null)
            reminders.Changed += () =>
            {
                foreach (var r in Now.Concat(Upcoming)) r.Row.SetReminded(reminders.Has(r.Channel.Id, r.Row.Programme.StartUtc));
            };
    }

    /// <summary>De gids levert de acties en de meldingen daarvan.</summary>
    public GuideViewModel Guide { get; }

    public IReadOnlyList<string> Categories { get; } = new[] { All }.Concat(Sport.Categories).ToList();

    public string SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (string.IsNullOrEmpty(value) || !Set(ref _selectedCategory, value)) return;
            Refresh();
        }
    }

    /// <summary>Zoeken op titel of zender, bijvoorbeeld een club.</summary>
    public string SearchText
    {
        get => _searchText;
        set { if (Set(ref _searchText, value ?? "")) Refresh(); }
    }

    public IReadOnlyList<SportRow> Now { get; private set; } = Array.Empty<SportRow>();
    public IReadOnlyList<SportRow> Upcoming { get; private set; } = Array.Empty<SportRow>();
    public IReadOnlyList<SportChannelRow> WithoutGuide { get; private set; } = Array.Empty<SportChannelRow>();

    public bool HasNow => Now.Count > 0;
    public bool HasUpcoming => Upcoming.Count > 0;
    public bool HasWithoutGuide => WithoutGuide.Count > 0;
    public bool IsEmpty => !HasNow && !HasUpcoming && !HasWithoutGuide;

    public void Refresh()
    {
        var now = _utcNow();
        var term = _searchText.Trim();
        var current = new List<SportRow>();
        var upcoming = new List<(PersonalChannel Channel, Programme Programme, string Sport)>();
        var without = new List<SportChannelRow>();
        var nextChange = DateTime.MaxValue;

        bool Matches(params string?[] texts) => term.Length == 0 || texts.Any(t => t is not null && TextUtil.ContainsLoose(t, term));

        foreach (var ch in OnePerChannel())
        {
            var sportChannel = Sport.IsSportChannel(ch);
            if (_epg.Data.Resolve(ch) is null)
            {
                if (sportChannel && _selectedCategory == All && Matches(ch.DisplayName))
                    without.Add(new SportChannelRow(ch.DisplayName, ch.LogoUrl, new RelayCommand(() => Guide.WatchFor(ch))));
                continue;
            }

            foreach (var p in _epg.Data.Schedule(ch, now, now.AddHours(24)))
            {
                if (p.StopUtc <= now) continue;
                if (Sport.Classify(p, sportChannel) is not { } sport) continue;
                if (_selectedCategory != All && sport != _selectedCategory) continue;
                if (!Matches(p.Title, p.Description, ch.DisplayName)) continue;

                var change = p.StartUtc > now ? p.StartUtc : p.StopUtc;
                if (change < nextChange) nextChange = change;

                if (p.StartUtc > now) upcoming.Add((ch, p, sport));
                else
                    current.Add(new SportRow(ch, sport, Guide.MakeRow(ch, p),
                        Math.Clamp((now - p.StartUtc) / (p.StopUtc - p.StartUtc), 0, 1) * 100,
                        $"tot {p.StopUtc.ToLocalTime():HH:mm}"));
            }
        }

        var today = now.ToLocalTime().Date;
        Now = current;
        Upcoming = upcoming.OrderBy(u => u.Programme.StartUtc).Take(UpcomingLimit)
            .Select(u =>
            {
                var start = u.Programme.StartUtc.ToLocalTime();
                var when = start.Date == today ? $"{start:HH:mm}" : $"morgen {start:HH:mm}";
                return new SportRow(u.Channel, u.Sport, Guide.MakeRow(u.Channel, u.Programme), 0, when);
            }).ToList();
        WithoutGuide = without;
        _nextChange = nextChange;

        foreach (var name in new[] { nameof(Now), nameof(Upcoming), nameof(WithoutGuide), nameof(HasNow), nameof(HasUpcoming), nameof(HasWithoutGuide), nameof(IsEmpty) })
            Raise(name);
    }

    /// <summary>
    /// Elke zender één keer (HD, 4K en dubbele regels tellen als dezelfde): een favoriet gaat voor, dan een met gids.
    /// "+1" en dergelijke blijven aparte zenders.
    /// </summary>
    private IEnumerable<PersonalChannel> OnePerChannel() =>
        _library.Ordered().Where(p => p.Kind == ContentKind.Live)
            .GroupBy(p => ChannelsViewModel.ChannelKey(p.DisplayName) is { Length: > 0 } key
                ? key + (p.DisplayName.Contains('+') ? "+" : "")
                : p.Id)
            .Select(g => g.OrderByDescending(p => p.IsFavorite).ThenByDescending(p => _epg.Data.Resolve(p) is not null).First());

    /// <summary>Elke halve minuut: alleen opnieuw opbouwen als er iets is begonnen of afgelopen (anders springt de lijst).</summary>
    public void Tick()
    {
        if (_utcNow() >= _nextChange) Refresh();
    }
}
