using IptvPlayer.Engine;
using IptvPlayer.Engine.ViewModels;

namespace IptvPlayer.Tests;

/// <summary>Films en Series openen op een bladerscherm met categorietegels.</summary>
public static class BrowseTests
{
    private static (string, Func<Task>) T(string name, Action a) => ("Bladeren: " + name, () => { a(); return Task.CompletedTask; });

    private static (TempStore, ChannelsViewModel, Library) Create()
    {
        var tmp = new TempStore();
        var lib = new Library(tmp.Store);
        var src = lib.AddSource(new IptvSource { Name = "XT", Kind = SourceKind.Xtream, Server = "http://srv.test:8080", Username = "jan", Password = "pw" });
        var cat = new List<Channel>
        {
            new("xtm:1", "Heat", "Actie", "http://srv.test/1.mp4", Kind: ContentKind.Movie, Added: 100),
            new("xtm:2", "Die Hard", "Actie", "http://srv.test/2.mp4", Kind: ContentKind.Movie, Added: 300),
            new("xtm:3", "Alien", "Horror", "http://srv.test/3.mp4", Kind: ContentKind.Movie, Added: 200),
            new("k:1", "NPO 1", "NL", "http://srv.test/4.ts", Kind: ContentKind.Live),
        };
        lib.CommitSelection(src.Id, cat, cat.Select(c => c.Key), cat.Select(c => c.Key));
        var vm = new ChannelsViewModel(lib, new EpgService(new HttpClient(new FakeHandler()), tmp.Store), new FakePlayer(), new FakeDialogs(), settings: new SettingsStore(tmp.Store));
        return (tmp, vm, lib);
    }

    public static IEnumerable<(string, Func<Task>)> Tests()
    {
        yield return T("Films toont alle posters op naam, een groep filtert, Kanalen niet", () =>
        {
            var (tmp, vm, _) = Create();
            using var _t = tmp;
            vm.SelectKind(ContentKind.Live);
            Assert.True(!vm.ShowBrowse, "live start op de speler");
            vm.SelectKind(ContentKind.Movie);
            Assert.True(vm.ShowBrowse);
            Assert.Sequence(new[] { "Alien", "Die Hard", "Heat" }, vm.BrowseTitles.Select(r => r.Name));
            vm.SelectedGroup = "Horror";
            Assert.True(vm.ShowBrowse, "een groep kiezen blijft op het posterscherm");
            Assert.Equal(1, vm.BrowseTitles.Count);
            Assert.Equal("Horror", vm.BrowseTitle);
            vm.BrowseTitles[0].PlayCommand.Execute(null);
            Assert.True(!vm.ShowBrowse, "een titel kiezen opent de speler");
        });

        yield return T("posters staan in rijen van BrowseColumns, zodat het scherm ze kan virtualiseren", () =>
        {
            var (tmp, vm, _) = Create();
            using var _t = tmp;
            vm.SelectKind(ContentKind.Movie);
            vm.BrowseColumns = 2;
            Assert.Sequence(new[] { 2, 1 }, vm.BrowseRows.Select(r => r.Count));
            Assert.Sequence(new[] { "Alien", "Die Hard", "Heat" }, vm.BrowseRows.SelectMany(r => r).Select(r => r.Name));
            vm.BrowseColumns = 0;
            Assert.Equal(1, vm.BrowseColumns, "minimaal één");
            Assert.Equal(3, vm.BrowseRows.Count);
        });

        yield return T("theatermodus verbergt de zijpanelen alleen als er iets speelt", () =>
        {
            var (tmp, vm, _) = Create();
            using var _t = tmp;
            vm.SelectKind(ContentKind.Movie);
            vm.ToggleTheaterCommand.Execute(null);
            Assert.True(vm.ShowSidePanels, "niets gekozen: lijst blijft");
            vm.BrowseTitles[0].PlayCommand.Execute(null);
            Assert.True(!vm.ShowSidePanels && vm.ShowChrome, "bediening blijft");
            vm.ToggleTheaterCommand.Execute(null);
            Assert.True(vm.ShowSidePanels);
        });

        yield return T("beeld-in-beeld verbergt alles behalve het beeld, zonder de speler te raken", () =>
        {
            var (tmp, vm, _) = Create();
            using var _t = tmp;
            vm.SelectKind(ContentKind.Movie);
            vm.BrowseTitles[0].PlayCommand.Execute(null);
            vm.IsMini = true;
            Assert.True(!vm.ShowChrome && !vm.ShowSidePanels);
            vm.IsMini = false;
            Assert.True(vm.ShowChrome && vm.ShowSidePanels);
        });

        yield return T("zoeken filtert de posters", () =>
        {
            var (tmp, vm, _) = Create();
            using var _t = tmp;
            vm.SelectKind(ContentKind.Movie);
            vm.SearchText = "alien";
            Assert.True(vm.ShowBrowse, "blijft staan tijdens typen");
            Assert.Equal(1, vm.BrowseTitles.Count);
            vm.SearchText = "zzz";
            Assert.True(vm.HasNoBrowseTitles);
        });

        yield return T("nieuwste eerst sorteert films op toevoegdatum, zenders niet", () =>
        {
            var (tmp, vm, _) = Create();
            using var _t = tmp;
            vm.SelectKind(ContentKind.Movie);
            vm.SortNewest = true;
            Assert.Sequence(new[] { "Die Hard", "Alien", "Heat" }, vm.BrowseTitles.Select(r => r.Name));
            vm.SortNewest = false;
            Assert.Equal("Alien", vm.BrowseTitles[0].Name, "terug op naam");
            vm.SelectKind(ContentKind.Live);
            Assert.True(!vm.CanSortNewest);
        });

        yield return T("tijdens afspelen geen bladerscherm (de speler zou erover heen staan)", () =>
        {
            var (tmp, vm, _) = Create();
            using var _t = tmp;
            vm.SelectKind(ContentKind.Movie);
            vm.SelectedGroup = "Actie";
            vm.Rows.First().PlayCommand.Execute(null);
            vm.SelectKind(ContentKind.Movie);
            Assert.True(!vm.ShowBrowse);
        });
    }
}
