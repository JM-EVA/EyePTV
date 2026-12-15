using System.Net;
using System.Text;
using IptvPlayer.Engine;

namespace IptvPlayer.Tests;

/// <summary>Beveiligingsaudit december 2026: grenzen en weigeringen voor wat een afspeellijst of EPG van een derde kan sturen.</summary>
public static class HardeningTests
{
    private static (string, Func<Task>) T(string name, Action a) => ("Hardening: " + name, () => { a(); return Task.CompletedTask; });
    private static (string, Func<Task>) TA(string name, Func<Task> a) => ("Hardening: " + name, a);

    public static IEnumerable<(string, Func<Task>)> All()
    {
        yield return T("M3U: te veel items wordt geweigerd", () =>
        {
            var text = "#EXTM3U\n" + string.Concat(Enumerable.Range(0, 11).Select(i => $"#EXTINF:-1,Z{i}\nhttp://h/{i}\n"));
            Assert.Equal(11, M3uParser.Parse(new StringReader(text), maxChannels: 11).Channels.Count);
            Assert.Throws<InvalidDataException>(() => _ = M3uParser.Parse(new StringReader(text), maxChannels: 10));
        });

        yield return TA("M3U: een te grote download wordt afgebroken", async () =>
        {
            var handler = new FakeHandler().Add("list.m3u", "#EXTM3U\n" + string.Concat(Enumerable.Repeat("#EXTINF:-1,Zender\nhttp://h/x\n", 200)));
            var service = new CatalogService(new HttpClient(handler), maxM3uBytes: 1024);
            var source = new IptvSource { Name = "X", Kind = SourceKind.M3uUrl, M3uUrl = "http://provider.test/list.m3u" };
            await Assert.ThrowsAsync<InvalidDataException>(() => service.FetchAsync(source));
        });
    }
}
