using System.Net;
using System.Security.Cryptography;
using System.Text;
using IptvPlayer.Engine;

namespace IptvPlayer.Tests;

/// <summary>Beveiligingsaudit december 2026: grenzen en weigeringen voor wat een afspeellijst of EPG van een derde kan sturen.</summary>
public static class HardeningTests
{
    private static (string, Func<Task>) T(string name, Action a) => ("Hardening: " + name, () => { a(); return Task.CompletedTask; });
    private static (string, Func<Task>) TA(string name, Func<Task> a) => ("Hardening: " + name, a);

    private static Exception? Record(Action a)
    {
        try { a(); return null; }
        catch (Exception e) { return e; }
    }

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

        // ---------- Opslag: bestanden aan hun naam gebonden ----------

        yield return T("opslag: een versleuteld bestand onder een andere naam wordt geweigerd (verwisselen helpt een aanvaller niet)", () =>
        {
            using var tmp = new TempStore();
            var cipher = new FileCipher(RandomNumberGenerator.GetBytes(32));
            var store = new AppStore(tmp.Store.Root, cipher);
            store.Save("downloads.json", new List<string> { "geheime-download" });
            store.Save("recordings.json", new List<string>());
            // Aanvaller met schrijfrechten zet het ene bestand op de plek van het andere.
            File.Copy(store.PathOf("downloads.json"), store.PathOf("recordings.json"), overwrite: true);

            var read = new AppStore(tmp.Store.Root, cipher).Load<List<string>>("recordings.json", () => new List<string> { "leeg" });
            Assert.Sequence(new[] { "leeg" }, read, "verwisseld bestand is niet gebruikt");
            Assert.True(Directory.GetFiles(tmp.Store.Root, "recordings.json.unreadable-*").Length == 1, "apart gezet in plaats van overschreven");
        });

        yield return T("opslag: een oud (versie 1) versleuteld bestand wordt gelezen en meteen aan zijn naam gebonden", () =>
        {
            using var tmp = new TempStore();
            var key = RandomNumberGenerator.GetBytes(32);
            var cipher = new FileCipher(key);

            // Bouw een versie-1-bestand zoals de vorige app dat schreef: zelfde indeling, andere magic, geen stempel.
            var v2 = cipher.Encrypt(Encoding.UTF8.GetBytes("[\"oud\"]")); // zonder stempel
            var v1 = (byte[])v2.Clone();
            v1[6] = (byte)'1';
            Assert.True(FileCipher.IsLegacy(v1));
            File.WriteAllBytes(Path.Combine(tmp.Store.Root, "settings.json"), v1);

            var store = new AppStore(tmp.Store.Root, cipher);
            Assert.Sequence(new[] { "oud" }, store.Load<List<string>>("settings.json", () => new List<string>()));
            var raw = File.ReadAllBytes(store.PathOf("settings.json"));
            Assert.False(FileCipher.IsLegacy(raw), "omgezet naar het nieuwe formaat");
            Assert.True(FileCipher.IsEncrypted(raw));
            Assert.Sequence(new[] { "oud" }, new AppStore(tmp.Store.Root, cipher).Load<List<string>>("settings.json", () => new List<string>()));
        });

        yield return T("opslag: kijkgeschiedenis en herinneringen staan nu versleuteld; een oud leesbaar bestand wordt omgezet", () =>
        {
            using var tmp = new TempStore();
            var cipher = new FileCipher(RandomNumberGenerator.GetBytes(32));
            File.WriteAllText(Path.Combine(tmp.Store.Root, "watch.json"), "[\"LEESBARE-GESCHIEDENIS\"]");
            var store = new AppStore(tmp.Store.Root, cipher);
            Assert.Sequence(new[] { "LEESBARE-GESCHIEDENIS" }, store.Load<List<string>>("watch.json", () => new List<string>()));
            Assert.False(Encoding.UTF8.GetString(File.ReadAllBytes(store.PathOf("watch.json"))).Contains("LEESBARE"), "watch.json is niet meer leesbaar");
            store.Save("reminders.json", new List<string> { "PROGRAMMA-X" });
            Assert.False(Encoding.UTF8.GetString(File.ReadAllBytes(store.PathOf("reminders.json"))).Contains("PROGRAMMA"), "reminders.json is niet leesbaar");
        });

        // ---------- XMLTV: aanvallen via de EPG ----------

        yield return T("XMLTV: een externe entiteit (XXE) wordt geweigerd en niet gelezen", () =>
        {
            var secret = Path.Combine(Path.GetTempPath(), "eyeptv-xxe-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(secret, "GEHEIM-GEHEIM");
            try
            {
                var xml = $"<?xml version=\"1.0\"?><!DOCTYPE tv [<!ENTITY x SYSTEM \"{new Uri(secret).AbsoluteUri}\">]>" +
                          "<tv><channel id=\"a\"><display-name>A</display-name></channel>" +
                          "<programme channel=\"a\" start=\"20260101000000 +0000\" stop=\"20260101010000 +0000\"><title>T</title><desc>&x;</desc></programme></tv>";
                // De DTD wordt genegeerd, dus de entiteit is onbekend en het document wordt geweigerd: er wordt niets gelezen.
                var ex = Record(() => XmltvParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(xml)), new HashSet<string> { "a" }, new HashSet<string>(),
                    new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
                Assert.True(ex is System.Xml.XmlException, "verwachtte een XmlException, kreeg " + (ex?.GetType().Name ?? "niets"));
                Assert.False(ex!.Message.Contains("GEHEIM"));
            }
            finally { File.Delete(secret); }
        });

        yield return T("XMLTV: een 'billion laughs'-bom wordt geweigerd en blijft klein", () =>
        {
            var sb = new StringBuilder("<?xml version=\"1.0\"?><!DOCTYPE tv [<!ENTITY l0 \"lol\">");
            for (var i = 1; i <= 9; i++) sb.Append($"<!ENTITY l{i} \"{string.Concat(Enumerable.Repeat($"&l{i - 1};", 10))}\">");
            sb.Append("]><tv><channel id=\"a\"><display-name>A</display-name></channel>" +
                      "<programme channel=\"a\" start=\"20260101000000 +0000\" stop=\"20260101010000 +0000\"><title>T</title><desc>&l9;</desc></programme></tv>");
            var before = GC.GetTotalAllocatedBytes(true);
            var ex = Record(() => XmltvParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(sb.ToString())), new HashSet<string> { "a" }, new HashSet<string>(),
                new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
            Assert.True(ex is System.Xml.XmlException, "verwachtte een XmlException, kreeg " + (ex?.GetType().Name ?? "niets"));
            Assert.True(GC.GetTotalAllocatedBytes(true) - before < 50_000_000, "de entiteiten mogen niet worden uitgevouwen");
        });

        yield return T("XMLTV: een omschrijving van 150 MB kost geen geheugen en wordt afgekapt", () =>
        {
            var head = Encoding.UTF8.GetBytes("<tv><channel id=\"a\"><display-name>A</display-name></channel>" +
                "<programme channel=\"a\" start=\"20260101000000 +0000\" stop=\"20260101010000 +0000\"><title>Titel</title><desc>");
            var tail = Encoding.UTF8.GetBytes("</desc></programme></tv>");
            using var stream = new RepeatStream(head, (byte)'x', 150_000_000, tail);
            var before = GC.GetTotalAllocatedBytes(true);
            var data = XmltvParser.Parse(stream, new HashSet<string> { "a" }, new HashSet<string>(),
                new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            var allocated = GC.GetTotalAllocatedBytes(true) - before;
            Assert.True(allocated < 100_000_000, $"toegewezen {allocated / 1_000_000} MB, dat is te veel voor een afgekapt element");
            var p = data.Programmes["a"].Single();
            Assert.Equal("Titel", p.Title);
            Assert.Equal(4000, p.Description!.Length);
        });

        yield return T("XMLTV: gewone programma's, lege elementen en kapotte tijden blijven werken", () =>
        {
            var xml = "<tv><channel id=\"a\"><display-name>Eén</display-name><icon src=\"x\"/></channel><channel id=\"b\"/>" +
                "<programme channel=\"a\" start=\"20260101000000 +0000\" stop=\"20260101010000 +0000\"><title lang=\"nl\">Nieuws</title><category>x</category><desc/></programme>" +
                "<programme channel=\"a\" start=\"kapot\" stop=\"20260101010000 +0000\"><title>Fout</title></programme>" +
                "<programme channel=\"a\" start=\"20260101010000 +0000\" stop=\"20260101020000 +0000\"><desc><![CDATA[Uitleg & meer]]></desc></programme></tv>";
            var data = XmltvParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(xml)), new HashSet<string>(), new HashSet<string> { TextUtil.NormalizeLoose("Eén") },
                new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            var list = data.Programmes["a"];
            Assert.Equal(2, list.Count);
            Assert.Equal("Nieuws", list[0].Title);
            Assert.Equal("(geen titel)", list[1].Title);
            Assert.Equal("Uitleg & meer", list[1].Description);
        });
    }
}

/// <summary>Stroom van <c>head</c>, dan <c>count</c> keer één byte, dan <c>tail</c>, zonder dat het geheel in geheugen staat.</summary>
internal sealed class RepeatStream : Stream
{
    private readonly byte[] _head, _tail;
    private readonly byte _fill;
    private readonly long _count;
    private long _pos;

    public RepeatStream(byte[] head, byte fill, long count, byte[] tail) { _head = head; _fill = fill; _count = count; _tail = tail; }

    private long Total => _head.Length + _count + _tail.Length;
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => Total;
    public override long Position { get => _pos; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = 0;
        while (n < count && _pos < Total)
        {
            byte b;
            if (_pos < _head.Length) b = _head[_pos];
            else if (_pos < _head.Length + _count) b = _fill;
            else b = _tail[_pos - _head.Length - _count];
            buffer[offset + n++] = b;
            _pos++;
        }
        return n;
    }
}

