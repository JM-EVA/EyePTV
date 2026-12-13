using IptvPlayer.Engine;
using IptvPlayer.Engine.ViewModels;

namespace IptvPlayer.Tests;

/// <summary>Erotiek wordt geweerd; en het hernoemen van zenders.</summary>
public static class AdultTests
{
    private static (string, Func<Task>) T(string name, Action a) => ("Erotiek/namen: " + name, () => { a(); return Task.CompletedTask; });

    private sealed class Env : IDisposable
    {
        public required TempStore Tmp { get; init; }
        public required Library Lib { get; init; }
        public required SettingsStore Settings { get; init; }
        public required FakePlayer Player { get; init; }
        public required FakeDialogs Dialogs { get; init; }
        public required ChannelsViewModel Vm { get; init; }
        public void Dispose() => Tmp.Dispose();
    }

    private static Env Create()
    {
        var tmp = new TempStore();
        var lib = new Library(tmp.Store);
        var src = lib.AddSource(new IptvSource
        {
            Name = "XT", Kind = SourceKind.Xtream, Server = "http://srv.test:8080", Username = "jan", Password = "pw", ServerTimeZone = "UTC"
        });
        var cat = new List<Channel>
        {
            new("k:1", "NPO 1", "Nederland", "http://srv.test/1.ts", Kind: ContentKind.Live),
            new("k:2", "Spice Night", "18| FOR ADULTS", "http://srv.test/2.ts", Kind: ContentKind.Live),
            new("k:3", "Gewone Film", "Actie", "http://srv.test/3.mp4", Kind: ContentKind.Movie),
            new("k:4", "[X] Studio Titel", "Films", "http://srv.test/4.mp4", Kind: ContentKind.Movie),
        };
        lib.CommitSelection(src.Id, cat, cat.Select(c => c.Key), cat.Select(c => c.Key));

        var settings = new SettingsStore(tmp.Store);
        var player = new FakePlayer();
        var dialogs = new FakeDialogs();
        var epg = new EpgService(new HttpClient(new FakeHandler()), tmp.Store);
        var vm = new ChannelsViewModel(lib, epg, player, dialogs, () => new DateTime(2026, 10, 27, 12, 0, 0, DateTimeKind.Utc),
            settings: settings);
        return new Env { Tmp = tmp, Lib = lib, Settings = settings, Player = player, Dialogs = dialogs, Vm = vm };
    }

    public static IEnumerable<(string, Func<Task>)> Tests()
    {
        yield return T("erotiek komt niet door een update: niet in de catalogus, het live-bestand, de nieuwe zenders of de lijst", () =>
        {
            using var tmp = new TempStore();
            var lib = new Library(tmp.Store);
            var src = lib.AddSource(new IptvSource { Name = "Prov", Kind = SourceKind.M3uUrl, M3uUrl = "http://x/list.m3u" });
            CatalogService Service(params (string, string, string)[] channels) =>
                new(new HttpClient(new FakeHandler().Add("list.m3u", Samples.M3u(channels))));

            var first = lib.SyncAsync(src, Service(("a", "NPO 1", "Nederland"), ("b", "Spice Night", "18| FOR ADULTS"))).GetAwaiter().GetResult();
            Assert.Sequence(new[] { "NPO 1" }, first.Catalog.Channels.Select(x => x.Name));
            var keys = first.Catalog.Channels.Select(x => x.Key).ToList();
            lib.CommitSelection(src.Id, first.Catalog.Channels, keys, keys);

            var next = lib.SyncAsync(src, Service(("a", "NPO 1", "Nederland"), ("c", "XXX Een", "XXX"), ("d", "RTL 4", "Nederland"))).GetAwaiter().GetResult();
            Assert.Sequence(new[] { "RTL 4" }, next.Diff!.New.Select(x => x.Name));

            var again = new Library(tmp.Store);
            Assert.Sequence(new[] { "RTL 4" }, again.PendingDiff(src.Id)!.New.Select(x => x.Name));
            Assert.Sequence(new[] { "NPO 1", "RTL 4" }, again.LoadLiveChannels(src.Id).Select(x => x.Name));
            Assert.Sequence(new[] { "NPO 1" }, again.Personal.Select(x => x.Name));
        });

        yield return T("erotiek die al in een bewaarde lijst stond, verdwijnt bij het openen, ook van schijf", () =>
        {
            using var env = Create();
            Assert.Equal(4, env.Lib.Personal.Count, "de proefopstelling zet ze er rechtstreeks in");
            var reopened = new Library(env.Tmp.Store);
            Assert.Sequence(new[] { "NPO 1", "Gewone Film" }, reopened.Ordered().Select(p => p.Name));
            Assert.Equal(2, env.Tmp.Store.Load("personal.json", () => new List<PersonalChannel>()).Count);
        });

        yield return T("naam wijzigen: eigen weergavenaam, officiële naam blijft, terugzetten kan", () =>
        {
            using var env = Create();
            var row = env.Vm.Rows.First(r => r.Name == "NPO 1");
            env.Dialogs.TextAnswer = "  Mijn Een ";
            row.RenameCommand.Execute(null);
            Assert.Equal("NPO 1", env.Dialogs.TextQuestions.Single(), "het dialoogvenster begint bij de huidige naam");
            Assert.Equal("Mijn Een", row.Name);
            Assert.True(row.IsRenamed);
            Assert.Equal("NPO 1", row.Model.Name, "officiële naam blijft");

            // Zoeken werkt op beide namen.
            env.Vm.SearchText = "mijn";
            Assert.Equal(1, env.Vm.Rows.Count);
            env.Vm.SearchText = "npo";
            Assert.Equal(1, env.Vm.Rows.Count);
            env.Vm.SearchText = "";

            // Bewaard.
            var reloaded = new Library(env.Tmp.Store);
            Assert.Equal("Mijn Een", reloaded.Personal.First(p => p.Key == "k:1").DisplayName);

            // Annuleren verandert niets; leeg of de officiële naam zet terug.
            env.Dialogs.TextAnswer = null;
            row.RenameCommand.Execute(null);
            Assert.Equal("Mijn Een", row.Name);
            row.ResetNameCommand.Execute(null);
            Assert.Equal("NPO 1", row.Name);
            Assert.False(row.IsRenamed);
            env.Dialogs.TextAnswer = "NPO 1";
            row.RenameCommand.Execute(null);
            Assert.False(row.IsRenamed, "dezelfde naam als het origineel telt niet als eigen naam");
        });

        yield return T("een update van de bron wijzigt de officiële naam maar laat de eigen naam staan", () =>
        {
            using var env = Create();
            var p = env.Lib.Personal.First(x => x.Key == "k:1");
            env.Lib.Rename(p, "Mijn Een");
            p.UpdateFrom(new Channel("k:1", "NPO 1 HD", "Nederland", "http://srv.test/1.ts", Kind: ContentKind.Live));
            Assert.Equal("NPO 1 HD", p.Name);
            Assert.Equal("Mijn Een", p.DisplayName);
        });
    }
}
