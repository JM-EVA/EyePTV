using System.Windows.Input;

namespace IptvPlayer.Engine.ViewModels;

/// <summary>Een sportuitzending, met de acties uit de gids (kijken, herinneren, opnemen).</summary>
public sealed class SportRow(PersonalChannel channel, string sport, GuideProgrammeRow row, double progress, string whenText) : ObservableObject
{
    private string? _previewPath;

    public PersonalChannel Channel => channel;
    public string Sport => sport;
    public GuideProgrammeRow Row => row;
    public double Progress => progress;
    public string WhenText => whenText;
    public string ChannelName => channel.DisplayName;
    public string? LogoUrl => channel.LogoUrl;

    /// <summary>Beeld van de uitzending (alleen bij wat nu loopt); null = het logo tonen.</summary>
    public string? PreviewPath { get => _previewPath; set { if (Set(ref _previewPath, value)) Raise(nameof(HasPreview)); } }
    public bool HasPreview => _previewPath is not null;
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
    private readonly IThumbnailService? _thumbnails;
    private readonly Func<bool> _busy;
    private readonly SettingsStore? _settings;
    private readonly Dictionary<string, DateTime> _shotAt = new();
    private CancellationTokenSource? _previewCts;

    public SportViewModel(Library library, EpgService epg, GuideViewModel guide, Func<DateTime>? utcNow = null,
        ReminderManager? reminders = null, IThumbnailService? thumbnails = null, Func<bool>? busy = null, SettingsStore? settings = null)
    {
        _thumbnails = thumbnails;
        _busy = busy ?? (() => false);
        _settings = settings;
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

            // Een gids noemt soms twee keer (bijna) hetzelfde blok op één zender: sport die voor meer dan de helft
            // samenvalt met de vorige sportuitzending slaan we over.
            var coveredUntil = DateTime.MinValue;
            foreach (var p in _epg.Data.Schedule(ch, now, now.AddHours(24)))
            {
                if (p.StopUtc <= now) continue;
                if (Sport.Classify(p, sportChannel) is not { } sport) continue;
                if (p.StartUtc + (p.StopUtc - p.StartUtc) / 2 < coveredUntil) continue;
                coveredUntil = p.StopUtc;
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

        StartPreviews(now);

        foreach (var name in new[] { nameof(Now), nameof(Upcoming), nameof(WithoutGuide), nameof(HasNow), nameof(HasUpcoming), nameof(HasWithoutGuide), nameof(IsEmpty) })
            Raise(name);
    }

    /// <summary>Het laatst bewaarde beeld meteen op de kaart, en oude beelden verversen.</summary>
    private void StartPreviews(DateTime now)
    {
        StopPreviews();
        if (_thumbnails is null || !(_settings?.Current.ChannelPreviews ?? true)) return;

        var todo = new List<(PersonalChannel, Action<string>)>();
        foreach (var row in Now)
        {
            var key = Previews.Key(row.Channel);
            row.PreviewPath = _thumbnails.Cached(key);
            if (!_shotAt.TryGetValue(key, out var at) || now - at > TimeSpan.FromMinutes(30))
                todo.Add((row.Channel, path => { row.PreviewPath = path; _shotAt[key] = _utcNow(); }));
        }
        if (todo.Count == 0) return;
        _previewCts = new CancellationTokenSource();
        _ = Previews.CaptureAsync(_thumbnails, todo, _busy, _previewCts.Token);
    }

    /// <summary>Bij het verlaten van Sport: geen streams meer openen.</summary>
    public void StopPreviews()
    {
        _previewCts?.Cancel();
        _previewCts = null;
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
