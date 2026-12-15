using IptvPlayer.Engine;
using IptvPlayer.Engine.ViewModels;

namespace IptvPlayer.Tests;

public static class VersionTests
{
    private static (string, Func<Task>) T(string name, Action a) => ("Titels/versies: " + name, () => { a(); return Task.CompletedTask; });

    public static IEnumerable<(string, Func<Task>)> All()
    {
        yield return T("log: inlog uit links en meldingen gehaald", () =>
        {
            Assert.Equal("fout bij http://***@host/x", LogText.Redact("fout bij http://u:p@host/x"));
            Assert.Equal("http://h/get.php?username=***&password=***&type=m3u", LogText.Redact("http://h/get.php?username=bob&password=geheim&type=m3u"));
            Assert.Equal("http://h:80/live/***/1.ts", LogText.Redact("http://h:80/live/bob/geheim/1.ts"));
            Assert.Equal("gewone tekst", LogText.Redact("gewone tekst"));
        });

        yield return T("landcode weg, gewone titels blijven heel", () =>
        {
            Assert.Equal("BACKROOMS (2026)", Titles.Clean("NL - BACKROOMS (2026)"));
            Assert.Equal("Dune", Titles.Clean("NL-  Dune"));
            Assert.Equal("Dune", Titles.Clean("|EN| Dune"));
            Assert.Equal("IT: Chapter Two", Titles.Clean("IT: Chapter Two"));
            Assert.Equal("Spider-Man", Titles.Clean("Spider-Man"));
            Assert.Equal("NL - ", Titles.Clean("NL - "));
        });

        yield return T("versies delen een sleutel, remakes niet", () =>
        {
            Assert.Equal(Titles.Key("NL - Fallen (1998)"), Titles.Key("EN - FALLEN (1998) 4K"));
            Assert.Equal(Titles.Key("NL - Fallen (1998)"), Titles.Key("Fallen (1998) [MULTI SUB]"));
            Assert.False(Titles.Key("Fallen (1998)") == Titles.Key("Fallen (2016)"));
            Assert.False(Titles.Key("The Office (US)") == Titles.Key("The Office"));
        });

        yield return T("lijst en home tonen één titel en openen de gekozen versie", () =>
        {
            using var tmp = new TempStore();
            var lib = new Library(tmp.Store);
            var src = lib.AddSource(new IptvSource { Name = "XT", Kind = SourceKind.Xtream, Server = "http://srv.test:8080", Username = "jan", Password = "pw", ServerTimeZone = "UTC" });
            var cat = new List<Channel>
            {
                new("m:1", "EN - Dune (2021)", "Actie", "http://srv.test/1.mp4", Kind: ContentKind.Movie),
                new("m:2", "NL - Dune (2021)", "Actie", "http://srv.test/2.mkv", Kind: ContentKind.Movie),
            };
            lib.CommitSelection(src.Id, cat, cat.Select(c => c.Key), cat.Select(c => c.Key));
            var dialogs = new FakeDialogs { OneAnswer = 1 };
            var player = new FakePlayer();
            var vm = new ChannelsViewModel(lib, new EpgService(new HttpClient(), tmp.Store), player, dialogs);
            vm.SelectKind(ContentKind.Movie);

            Assert.Equal("Dune (2021)", vm.Rows.Single().Name);
            vm.Rows.Single().PlayCommand.Execute(null);
            Assert.Equal(2, dialogs.OneQuestions.Single().Count);
            Assert.Equal("m:1", vm.Current!.Model.Key); // NL staat bovenaan, de tweede keuze is EN

            dialogs.OneAnswer = null; // annuleren: er verandert niets
            vm.Rows.Single().PlayCommand.Execute(null);
            Assert.Equal("m:1", vm.Current!.Model.Key);
        });

        yield return T("favoriet, hernoemen en verwijderen gelden voor alle versies", () =>
        {
            using var tmp = new TempStore();
            var lib = new Library(tmp.Store);
            var src = lib.AddSource(new IptvSource { Name = "XT", Kind = SourceKind.Xtream, Server = "http://srv.test:8080", Username = "jan", Password = "pw", ServerTimeZone = "UTC" });
            var cat = new List<Channel>
            {
                new("m:1", "EN - Dune (2021)", "Actie", "http://srv.test/1.mp4", Kind: ContentKind.Movie),
                new("m:2", "NL - Dune (2021)", "Actie", "http://srv.test/2.mkv", Kind: ContentKind.Movie),
                new("m:3", "NL - Heat (1995)", "Actie", "http://srv.test/3.mkv", Kind: ContentKind.Movie),
            };
            lib.CommitSelection(src.Id, cat, cat.Select(c => c.Key), cat.Select(c => c.Key));
            var dune = lib.Personal.First(p => p.Name.Contains("Dune"));

            lib.SetFavorite(dune, true);
            Assert.Equal(2, lib.Personal.Count(p => p.IsFavorite));
            lib.Rename(dune, "Duin");
            Assert.Equal(2, lib.Personal.Count(p => p.CustomName == "Duin"));
            lib.Rename(dune, null);
            Assert.Equal(0, lib.Personal.Count(p => p.CustomName != null));
            lib.Remove(dune);
            Assert.Equal(1, lib.Personal.Count);
            Assert.Equal("Heat (1995)", lib.Personal.Single().DisplayName);
        });
    }
}
