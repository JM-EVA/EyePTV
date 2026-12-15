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

        yield return T("HostPolicy: privé-, lokale en gereserveerde adressen worden herkend (ook verpakt in IPv6)", () =>
        {
            foreach (var host in new[] { "127.0.0.1", "localhost", "10.1.2.3", "192.168.1.1", "172.16.0.9", "169.254.1.1", "100.64.0.1", "0.0.0.0",
                                         "::1", "[::1]", "fe80::1", "fd00::5", "::ffff:10.0.0.1", "::ffff:127.0.0.1", "router", "nas.local", "x.internal", "224.0.0.251" })
                Assert.True(HostPolicy.IsPrivateHost(host), host + " hoort privé te zijn");
            foreach (var host in new[] { "8.8.8.8", "epg.example.com", "93.184.216.34", "172.32.0.1", "100.128.0.1", "2606:4700::1111" })
                Assert.False(HostPolicy.IsPrivateHost(host), host + " is publiek");
        });

        yield return T("EPG uit een afspeellijst: alleen 'van een derde' als de host verschilt en er geen eigen EPG-link is", () =>
        {
            var m3u = new IptvSource { Kind = SourceKind.M3uUrl, M3uUrl = "http://prov.test/list.m3u", DiscoveredEpgUrl = "http://other.test/epg.xml" };
            Assert.True(EpgService.IsFromPlaylist(m3u));
            m3u.DiscoveredEpgUrl = "http://prov.test/epg.xml";
            Assert.False(EpgService.IsFromPlaylist(m3u), "zelfde host als je eigen bron");
            m3u.DiscoveredEpgUrl = "http://other.test/epg.xml"; m3u.EpgUrl = "http://mine.test/epg.xml";
            Assert.False(EpgService.IsFromPlaylist(m3u), "jij koos de link zelf");
            Assert.False(EpgService.IsFromPlaylist(new IptvSource { Kind = SourceKind.Xtream, DiscoveredEpgUrl = "http://x/xmltv.php" }));
        });

        yield return TA("EPG uit een afspeellijst naar een adres in je netwerk wordt niet opgehaald", async () =>
        {
            using var tmp = new TempStore();
            var handler = new FakeHandler().Add("epg", "<tv/>");
            var source = new IptvSource { Name = "Prov", Kind = SourceKind.M3uUrl, M3uUrl = "http://prov.test/l.m3u", DiscoveredEpgUrl = "http://192.168.1.1/epg.xml" };
            var personal = new List<PersonalChannel> { new() { SourceId = source.Id, Key = "k", Name = "A" } };
            var errors = await new EpgService(new HttpClient(handler), tmp.Store).RefreshAsync(new[] { source }, personal);
            Assert.Equal(1, errors.Count);
            Assert.Equal(0, handler.Requests.Count, "er is niets verstuurd");
        });

        yield return TA("HttpFactory: de client voor links van een derde komt niet bij localhost, de gewone wel", async () =>
        {
            using var listener = new HttpListener();
            var port = new Random().Next(20000, 40000);
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();
            var served = 0;
            _ = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    try
                    {
                        var ctx = await listener.GetContextAsync();
                        Interlocked.Increment(ref served);
                        ctx.Response.OutputStream.Write(Encoding.UTF8.GetBytes("ok"));
                        ctx.Response.Close();
                    }
                    catch { return; }
                }
            });

            var url = $"http://127.0.0.1:{port}/x";
            using (var normal = HttpFactory.Create()) Assert.Equal("ok", await normal.GetStringAsync(url));

            using var untrusted = HttpFactory.CreateUntrusted();
            var before = served;
            await Assert.ThrowsAsync<HttpRequestException>(() => untrusted.GetStringAsync(url));
            await Assert.ThrowsAsync<HttpRequestException>(() => untrusted.GetStringAsync($"http://localhost:{port}/x"));
            Assert.Equal(before, served, "de server kreeg niets te zien");
        });

        yield return T("Bestandsnaam: apparaatnamen (CON, NUL, COM1 …) en rare tekens worden onschadelijk gemaakt", () =>
        {
            foreach (var bad in new[] { "CON", "nul", "Com1", "LPT9", "aux", "PRN " })
                Assert.True(DownloadManager.Clean(bad).StartsWith("_"), bad + " moet een voorvoegsel krijgen");
            Assert.Equal("Console", DownloadManager.Clean("Console"));
            Assert.Equal("COM10", DownloadManager.Clean("COM10"));
            Assert.Equal(".._.._x", DownloadManager.Clean("../..\\x").Replace("_", "_"));
            Assert.Equal("download", DownloadManager.Clean("..."));
        });
    }
}
