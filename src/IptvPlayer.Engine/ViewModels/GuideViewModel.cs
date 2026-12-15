using System.Windows.Input;

namespace IptvPlayer.Engine.ViewModels;

/// <summary>Een zender in de gids (links).</summary>
public sealed class GuideChannelRow : ObservableObject
{
    private string? _nowTitle;

    internal GuideChannelRow(PersonalChannel model) => Model = model;

    public PersonalChannel Model { get; }
    public string Name => Model.DisplayName;
    public string? LogoUrl => Model.LogoUrl;
    public bool IsFavorite => Model.IsFavorite;
    public bool HasCatchup => CatchupUrl.IsAvailable(Model);

    /// <summary>Wat er nu op is.</summary>
    public string? NowTitle { get => _nowTitle; internal set => Set(ref _nowTitle, value); }
}

/// <summary>Een programma in de gids (rechts) met opnemen, terugkijken en live kijken.</summary>
public sealed class GuideProgrammeRow : ObservableObject
{
    private bool _isRecorded;
    private bool _isRecordingNow;
    private bool _isReminded;

    internal GuideProgrammeRow(Programme programme, bool isNow, bool isPast, bool canReplay, bool canRecord, bool isRecorded,
        Action<GuideProgrammeRow> record, Action<GuideProgrammeRow> replay, Action<GuideProgrammeRow> watch,
        Action<GuideProgrammeRow>? remind = null, bool isReminded = false)
    {
        _isReminded = isReminded;
        CanRemind = remind is not null && !isPast && !isNow;
        RemindCommand = new RelayCommand(() => remind?.Invoke(this), () => CanRemind);
        Programme = programme;
        IsNow = isNow;
        IsPast = isPast;
        CanReplay = canReplay;
        CanRecord = canRecord;
        _isRecorded = isRecorded;
        _isRecordingNow = false;
        RecordCommand = new RelayCommand(() => record(this), () => canRecord);
        ReplayCommand = new RelayCommand(() => replay(this), () => canReplay);
        WatchCommand = new RelayCommand(() => watch(this));
    }

    public Programme Programme { get; }
    public string Title => Programme.Title;
    public string? Description => Programme.Description;
    public bool IsNow { get; }
    public bool IsPast { get; }
    public bool CanReplay { get; }
    public bool CanRecord { get; }
    public string TimeText => $"{Programme.StartUtc.ToLocalTime():HH:mm} – {Programme.StopUtc.ToLocalTime():HH:mm}";

    /// <summary>Dit programma staat gepland of wordt opgenomen.</summary>
    public bool IsRecorded => _isRecorded;

    /// <summary>De opname loopt nu.</summary>
    public bool IsRecordingNow => _isRecordingNow;

    internal void SetRecording(Recording? recording)
    {
        _isRecorded = recording is not null;
        _isRecordingNow = recording?.Status == RecordingStatus.Recording;
        Raise(nameof(IsRecorded));
        Raise(nameof(IsRecordingNow));
        Raise(nameof(RecordText));
    }

    public string RecordText => _isRecordingNow ? "Neemt op" : _isRecorded ? "Opname gepland" : "Opnemen";

    /// <summary>Het programma moet nog beginnen, dus er kan een herinnering voor gezet worden.</summary>
    public bool CanRemind { get; }
    public bool IsReminded => _isReminded;
    public string RemindText => _isReminded ? "Herinnering aan" : "Herinner mij";
    public ICommand RemindCommand { get; }

    internal void SetReminded(bool value)
    {
        _isReminded = value;
        Raise(nameof(IsReminded));
        Raise(nameof(RemindText));
    }

    public ICommand RecordCommand { get; }
    public ICommand ReplayCommand { get; }
    public ICommand WatchCommand { get; }
}

/// <summary>
/// Het tabblad Gids: kies een zender en een dag, zie het programma, en neem programma's op, kijk ze terug of kijk live.
/// Alleen voor zenders in je persoonlijke lijst.
/// </summary>
public sealed partial class GuideViewModel : ObservableObject
{
    private readonly Library _library;
    private readonly EpgService _epg;
    private readonly RecordingManager? _recordings;
    private readonly ChannelsViewModel _channels;
    private readonly Action _showPlayer;
    private readonly Func<DateTime> _utcNow;
    private readonly ReminderManager? _reminders;

    private IReadOnlyList<GuideChannelRow> _channelRows = Array.Empty<GuideChannelRow>();
    private string _searchText = "";
    private bool _favoritesOnly;
    private string? _message;

    public GuideViewModel(Library library, EpgService epg, RecordingManager? recordings, ChannelsViewModel channels, Action showPlayer,
        Func<DateTime>? utcNow = null, ReminderManager? reminders = null)
    {
        _reminders = reminders;
        _library = library;
        _epg = epg;
        _recordings = recordings;
        _channels = channels;
        _showPlayer = showPlayer;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);

        if (_reminders is not null) _reminders.Changed += RefreshReminders;
    }

    public IReadOnlyList<GuideChannelRow> Channels { get => _channelRows; private set => Set(ref _channelRows, value); }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value ?? "")) BuildChannels();
        }
    }

    public bool FavoritesOnly
    {
        get => _favoritesOnly;
        set
        {
            if (Set(ref _favoritesOnly, value)) BuildChannels();
        }
    }

    /// <summary>Melding bij de programma's ("Geen programma-informatie…", "Opname ingepland…").</summary>
    public string? Message
    {
        get => _message;
        private set
        {
            if (Set(ref _message, value)) Raise(nameof(HasMessage));
        }
    }

    public bool HasMessage => !string.IsNullOrEmpty(_message);
    public bool HasNoChannels => _channelRows.Count == 0;

    // ---- Opbouwen ----

    /// <summary>Wordt aangeroepen als je naar de Gids gaat: lijst van zenders en wat er nu op is bijwerken.</summary>
    public void Refresh()
    {
        BuildGroups();
        BuildChannels();
        RefreshReminders();
        Search();
    }

    private void BuildChannels()
    {
        var now = _utcNow();
        IEnumerable<PersonalChannel> q = _library.Ordered().Where(p => p.Kind == ContentKind.Live);
        if (_favoritesOnly) q = q.Where(p => p.IsFavorite);
        if (_selectedGroup != AllGroups) q = q.Where(p => p.Group == _selectedGroup);
        var term = _searchText.Trim();
        if (term.Length > 0)
            q = q.Where(p => p.DisplayName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                             p.Name.Contains(term, StringComparison.OrdinalIgnoreCase));

        var rows = q.Select(p => new GuideChannelRow(p) { NowTitle = _epg.Data.NowNext(p, now).Now?.Title }).ToList();
        Channels = rows;
        BuildGrid();
        Raise(nameof(HasNoChannels));
    }

    private bool CanRecord(PersonalChannel ch, Programme p, DateTime now) =>
        _recordings is not null &&
        Uri.TryCreate(ch.Url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) &&
        p.StopUtc + _recordings.After > now;
}
