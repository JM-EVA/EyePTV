using IptvPlayer.Engine;
using IptvPlayer.Engine.ViewModels;

namespace IptvPlayer.Tests;

/// <summary>Het Sportcenter.</summary>
public static class SportTests
{
    private static (string, Func<Task>) T(string name, Action a) => ("Sport: " + name, () => { a(); return Task.CompletedTask; });

    private static readonly DateTime Now = new(2026, 11, 6, 20, 0, 0, DateTimeKind.Utc);

    private static Programme P(string id, int from, int to, string title) => new(id, Now.AddMinutes(from), Now.AddMinutes(to), title, null);

    private sealed class Thumbs : IThumbnailService
    {
        public int Captures;
        public string? Cached(string key) => "oud.jpg";
        public Task<string?> CaptureAsync(string key, string url, CancellationToken ct) { Captures++; return Task.FromResult<string?>("vers.jpg"); }
    }

    public static IEnumerable<(string, Func<Task>)> Tests()
    {
        yield return T("herkenning van zenders en programma's", () =>
        {
            Assert.True(Sport.IsSportChannel(new PersonalChannel { Name = "ESPN 2", Group = "NL" }));
            Assert.True(Sport.IsSportChannel(new PersonalChannel { Name = "Kanaal 5", Group = "NL Sport" }));
            Assert.True(!Sport.IsSportChannel(new PersonalChannel { Name = "Transport TV", Group = "NL" }));
            Assert.Equal("Golf", Sport.Classify(P("x", 0, 1, "US Open Golf"), false));
            Assert.Equal("Voetbal", Sport.Classify(P("x", 0, 1, "Eredivisie: Ajax - PSV"), false));
            Assert.True(Sport.Classify(P("x", 0, 1, "Journaal"), false) is null);
            Assert.Equal(Sport.Other, Sport.Classify(P("x", 0, 1, "Voorbeschouwing"), true));
        });

        yield return T("kaarten van nu krijgen het bewaarde beeld en daarna een vers beeld", () =>
        {
            using var tmp = new TempStore();
            var lib = new Library(tmp.Store);
            var src = lib.AddSource(new IptvSource { Name = "XT", Kind = SourceKind.Xtream, Server = "http://srv.test:8080", Username = "jan", Password = "pw" });
            var cat = new List<Channel> { new("k:2", "ESPN", "NL", "http://srv.test/2.ts", EpgId: "espn", Kind: ContentKind.Live) };
            lib.CommitSelection(src.Id, cat, cat.Select(c => c.Key), cat.Select(c => c.Key));
            var epg = new EpgService(new HttpClient(new FakeHandler()), tmp.Store);
            epg.Data.Programmes["espn"] = new List<Programme> { P("espn", -30, 60, "Eredivisie: Ajax - PSV") };
            var channels = new ChannelsViewModel(lib, epg, new FakePlayer(), new FakeDialogs(), () => Now, settings: new SettingsStore(tmp.Store));
            var guide = new GuideViewModel(lib, epg, null, channels, () => { }, () => Now);
            var thumbs = new Thumbs();
            var vm = new SportViewModel(lib, epg, guide, () => Now, thumbnails: thumbs);

            vm.Refresh();
            Assert.Equal("vers.jpg", vm.Now.Single().PreviewPath);
            vm.Refresh(); // binnen een half uur niet opnieuw openen: alleen het bewaarde beeld
            Assert.Equal(1, thumbs.Captures);
            Assert.Equal("oud.jpg", vm.Now.Single().PreviewPath);
        });

        yield return T("nu en straks uit de eigen lijst, met filter en zoeken", () =>
        {
            using var tmp = new TempStore();
            var lib = new Library(tmp.Store);
            var src = lib.AddSource(new IptvSource { Name = "XT", Kind = SourceKind.Xtream, Server = "http://srv.test:8080", Username = "jan", Password = "pw" });
            var cat = new List<Channel>
            {
                new("k:1", "NPO 1", "NL", "http://srv.test/1.ts", EpgId: "npo1", Kind: ContentKind.Live),
                new("k:2", "ESPN", "NL", "http://srv.test/2.ts", EpgId: "espn", Kind: ContentKind.Live),
                new("k:3", "Sport Extra", "NL", "http://srv.test/3.ts", Kind: ContentKind.Live),
                new("k:4", "ESPN HD", "NL", "http://srv.test/4.ts", EpgId: "espn", Kind: ContentKind.Live), // zelfde zender
            };
            lib.CommitSelection(src.Id, cat, cat.Select(c => c.Key), cat.Select(c => c.Key));
            var epg = new EpgService(new HttpClient(new FakeHandler()), tmp.Store);
            epg.Data.Programmes["npo1"] = new List<Programme> { P("npo1", -10, 30, "Journaal"), P("npo1", 30, 90, "Tennis: ATP Finals") };
            epg.Data.Programmes["espn"] = new List<Programme> { P("espn", -30, 60, "Eredivisie: Ajax - PSV"), P("espn", -30, 55, "Eredivisie: Ajax - PSV"), P("espn", 60, 120, "Darts") };
            var clock = Now;
            var channels = new ChannelsViewModel(lib, epg, new FakePlayer(), new FakeDialogs(), () => clock, settings: new SettingsStore(tmp.Store));
            var guide = new GuideViewModel(lib, epg, null, channels, () => { }, () => clock);
            var vm = new SportViewModel(lib, epg, guide, () => clock);

            vm.Refresh();
            Assert.Equal("Eredivisie: Ajax - PSV", vm.Now.Single().Row.Title);
            Assert.Sequence(new[] { "Tennis: ATP Finals", "Darts" }, vm.Upcoming.Select(r => r.Row.Title));
            Assert.Equal("Sport Extra", vm.WithoutGuide.Single().Name);

            vm.SelectedCategory = "Darts";
            Assert.True(!vm.HasNow && !vm.HasWithoutGuide);
            Assert.Equal(1, vm.Upcoming.Count);

            vm.SelectedCategory = SportViewModel.All;
            vm.SearchText = "ajax";
            Assert.Equal(1, vm.Now.Count);
            Assert.True(!vm.HasUpcoming);

            vm.SearchText = "";
            clock = Now.AddMinutes(61);
            vm.Tick();
            Assert.Sequence(new[] { "Darts", "Tennis: ATP Finals" }, vm.Now.Select(r => r.Row.Title).OrderBy(t => t));
        });
    }
}
