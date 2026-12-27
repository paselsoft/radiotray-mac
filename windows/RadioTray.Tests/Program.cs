// Test della logica senza interfaccia (stazioni, playlist, titoli, ICY, formati, messaggi del proxy).
// Gli stessi casi di tests/test_logic.m della versione Mac, dove la logica è la stessa.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using RadioTray;

static class Program
{
    static int checks, failures;

    static void Check(bool cond, [CallerArgumentExpression("cond")] string expr = "", [CallerLineNumber] int line = 0)
    {
        checks++;
        if (!cond) { failures++; Console.Error.WriteLine($"FALLITO riga {line}: {expr}"); }
    }

    static void Eq<T>(T got, T expected, [CallerArgumentExpression("got")] string expr = "", [CallerLineNumber] int line = 0)
    {
        checks++;
        if (!Equals(got, expected))
        {
            failures++;
            Console.Error.WriteLine($"FALLITO riga {line}: {expr}\n  ottenuto: {got}\n  atteso:   {expected}");
        }
    }

    static void EqList(IEnumerable<string> got, string[] expected, [CallerArgumentExpression("got")] string expr = "", [CallerLineNumber] int line = 0)
    {
        checks++;
        if (got == null || !got.SequenceEqual(expected))
        {
            failures++;
            Console.Error.WriteLine($"FALLITO riga {line}: {expr}\n  ottenuto: {(got == null ? "null" : string.Join(" | ", got))}\n  atteso:   {string.Join(" | ", expected)}");
        }
    }

    static byte[] D(string s) => Encoding.UTF8.GetBytes(s);

    static List<string> Parse(string text, string ct, out string format) =>
        PlaylistParser.UrlsFromData(D(text), ct, new Uri("http://radio.example.com/liste/stazione.pls"), out format);

    static void TestBookmarks()
    {
        string json = "[ {\"group\":\"Jazz\",\"image\":\"/tmp/j.png\",\"stations\":[{\"name\":\"A\",\"url\":\"http://a/x.pls\"}," +
                      "{\"name\":\"B\",\"url\":\"http://b\",\"notifications\":false,\"direct\":true},{\"name\":\"A\",\"url\":\"http://doppio\"}]}," +
                      "{\"group\":\"root\",\"stations\":[{\"name\":\"R\",\"url\":\"http://r\",\"mirrors\":[\"http://r2\",\"ftp://no\",\"http://r\"]}]}," +
                      "{\"group\":\"Vuoto\"} ]";
        var b = Bookmarks.Parse(json, out string error);
        Check(b != null);
        Eq(error, null);
        Eq(b.Groups.Count, 3);
        Eq(b.StationCount, 3);   // il doppione "A" viene scartato
        Eq(b.GroupNamed("Jazz").Image, "/tmp/j.png");
        Check(b.GroupNamed("root").IsRoot);
        Check(!b.GroupNamed("Jazz").IsRoot);
        Eq(b.StationNamed("A", "Jazz").Url, "http://a/x.pls");
        Check(b.StationNamed("A", "Jazz").Notifications);
        Check(!b.StationNamed("A", "Jazz").Direct);
        Check(!b.StationNamed("B", "Jazz").Notifications);
        Check(b.StationNamed("B", "Jazz").Direct);
        Eq(b.StationNamed("R", "root").Url, "http://r");
        EqList(b.StationNamed("R", "root").Mirrors, new[] { "http://r2" });
        Check(b.StationNamed("R", "Jazz") == null);
        Eq(b.GroupNamed("Vuoto").Stations.Count, 0);

        Check(Bookmarks.Parse("[ {\"group\":\"x\", ", out error) == null);
        Check(error.Contains("JSON"));
        Check(Bookmarks.Parse("{\"group\":\"x\"}", out error) == null);
        Check(error.Length > 0);
        Check(Bookmarks.Parse("[{\"stations\":[]}]", out error) == null);
        Check(error.Contains("group"));
        Check(Bookmarks.Parse("[{\"group\":\"a\",\"stations\":[{\"name\":\"x\"}]}]", out error) == null);
        Check(error.Contains("url"));
        Check(Bookmarks.Parse("[{\"group\":\"a\"},{\"group\":\"a\"}]", out error) == null);
        Check(error.Contains("due volte"));
        Eq(Bookmarks.Parse("[]", out _).Groups.Count, 0);
        // BOM all'inizio (Blocco note lo aggiunge)
        Check(Bookmarks.Parse("﻿[]", out _) != null);
    }

    static void TestJson()
    {
        var o = (Dictionary<string, object>)Json.Parse("{\"a\": [1, 2.5, -3e2], \"b\": \"x\\\"y\\u00e8\\/\", \"c\": true, \"d\": null}");
        Eq(((List<object>)o["a"]).Count, 3);
        Eq((double)((List<object>)o["a"])[2], -300.0);
        Eq((string)o["b"], "x\"yè/");
        Eq((bool)o["c"], true);
        Check(o["d"] == null);
        string w = Json.Write(new Dictionary<string, object> { ["url"] = "http://a/b", ["n"] = 70, ["list"] = new List<object> { "x" } });
        Check(!w.Contains("\\/"));
        var back = (Dictionary<string, object>)Json.Parse(w);
        Eq((string)back["url"], "http://a/b");
        Eq((double)back["n"], 70.0);
        try { Json.Parse("[1,\n 2,,]"); Check(false); }
        catch (Json.JsonException e) { Check(e.Message.Contains("riga 2")); }
    }

    static void TestBundled(string path)
    {
        var b = Bookmarks.FromFile(path, out string error);
        Check(b != null, $"{path}: {error}");
        if (b != null) Check(b.StationCount > 0);
        Console.WriteLine($"{Path.GetFileName(path)}: {b?.StationCount ?? 0} stazioni");
    }

    static void TestDirect()
    {
        Check(PlaylistParser.UrlLooksDirect("http://x/stream.mp3"));
        Check(PlaylistParser.UrlLooksDirect("https://x/a/b.AAC?token=1"));
        Check(PlaylistParser.UrlLooksDirect("https://x/live/master.m3u8"));
        Check(!PlaylistParser.UrlLooksDirect("http://x/listen.pls"));
        Check(!PlaylistParser.UrlLooksDirect("http://x/stream"));
        Check(!PlaylistParser.UrlLooksDirect("http://x/radio.m3u"));

        Check(PlaylistParser.ContentTypeIsAudio("audio/mpeg"));
        Check(PlaylistParser.ContentTypeIsAudio("audio/aacp; charset=x"));
        Check(PlaylistParser.ContentTypeIsAudio("application/ogg"));
        Check(!PlaylistParser.ContentTypeIsAudio("audio/x-mpegurl"));
        Check(!PlaylistParser.ContentTypeIsAudio("audio/x-scpls"));
        Check(!PlaylistParser.ContentTypeIsAudio("text/html"));
        Check(!PlaylistParser.ContentTypeIsAudio(null));

        Check(PlaylistParser.IsHls("application/vnd.apple.mpegurl", D("")));
        Check(PlaylistParser.IsHls("audio/x-mpegurl", D("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=1\nlow.m3u8\n")));
        Check(!PlaylistParser.IsHls("audio/x-mpegurl", D("#EXTM3U\nhttp://a/b\n")));
    }

    static void TestPLS()
    {
        var u = Parse("[playlist]\r\nNumberOfEntries=3\r\nFile1=http://s1.example.com:8000/\r\nTitle1=Uno\r\n" +
                      "File2= http://s2.example.com/live \r\nfile3=relativo/stream\r\nFile4=http://s1.example.com:8000/\r\nVersion=2\r\n",
                      "audio/x-scpls", out string format);
        Eq(format, "PLS");
        EqList(u, new[] { "http://s1.example.com:8000/", "http://s2.example.com/live", "http://radio.example.com/liste/relativo/stream" });
        u = Parse("[Playlist]\nFile1=http://a/b\n", "text/plain", out format);
        Eq(format, "PLS");
        EqList(u, new[] { "http://a/b" });
        u = Parse("[playlist]\nNumberOfEntries=0\n", "audio/x-scpls", out _);
        Check(u != null && u.Count == 0);
    }

    static void TestDroppedPlaylists()
    {
        var st = PlaylistParser.StationsFromPlaylistData(D("[playlist]\nNumberOfEntries=3\n" +
            "File1=http://a.example/stream\nTitle1=(#1 - 12/500) Radio Paradise\n" +
            "File2=http://b.example/stream\nTitle2=(#2 - 3/500) Radio Paradise\n" +
            "File3=http://c.example/stream\nVersion=2\n"), "radioparadise.pls", out string problem);
        Eq(st.Count, 1);
        Eq(st[0].Name, "Radio Paradise");
        Eq(st[0].Url, "http://a.example/stream");
        EqList(st[0].Mirrors, new[] { "http://b.example/stream", "http://c.example/stream" });
        st = PlaylistParser.StationsFromPlaylistData(D("#EXTM3U\n#EXTINF:-1,Radio Uno\nhttp://x/1\n#EXTINF:-1,Radio Due\nhttps://x/2\n"), "lista.m3u", out _);
        Eq(st.Count, 2);
        Eq(st[1].Name, "Radio Due");
        st = PlaylistParser.StationsFromPlaylistData(D("http://y/live.mp3\r\nhttp://y/backup.mp3\r\n"), @"C:\Scaricati\radio_italia-anni_60.m3u", out _);
        Eq(st.Count, 1);
        Eq(st[0].Name, "radio italia anni 60");
        Check(PlaylistParser.StationsFromPlaylistData(D("#EXTM3U\n#EXT-X-VERSION:3\nseg1.ts\n"), "a.m3u8", out problem) == null);
        Check(problem.Contains("HLS"));
        Check(PlaylistParser.StationsFromPlaylistData(D("[playlist]\nNumberOfEntries=0\n"), "x.pls", out problem) == null);
        Check(PlaylistParser.StationsFromPlaylistData(new byte[] { 0xFF, 0xFB, 0x90, 0 }, "x.pls", out problem) == null);

        Eq(PlaylistParser.LinkFromText("https://icecast.unitedradio.it/r101"), "https://icecast.unitedradio.it/r101");
        Eq(PlaylistParser.LinkFromText("  <http://a.example.com/live.pls>  "), "http://a.example.com/live.pls");
        Eq(PlaylistParser.LinkFromText("Radio X\r\nhttp://x.example/stream.mp3 (128k)"), "http://x.example/stream.mp3");
        Check(PlaylistParser.LinkFromText("ciao") == null);
        Check(PlaylistParser.LinkFromText("file:///C:/a.pls") == null);
        Check(PlaylistParser.LinkFromText(null) == null);
        Check(PlaylistParser.IsPlaylistFileName(@"C:\a\Radio.PLS"));
        Check(PlaylistParser.IsPlaylistFileName("b.m3u"));
        Check(!PlaylistParser.IsPlaylistFileName("c.mp3"));
    }

    const string SampleFeed = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><rss xmlns:itunes=\"http://www.itunes.com/dtds/podcast-1.0.dtd\" version=\"2.0\"><channel>" +
        "<title><![CDATA[La Zanzara]]></title><itunes:image href=\"https://x/podcast.jpg\"/>" +
        "<item><title><![CDATA[La Zanzara del 3 dicembre 2026]]></title><itunes:title>Altro</itunes:title>" +
        "<pubDate>Thu, 03 Dec 2026 20:45:00 GMT</pubDate><itunes:image href=\"https://x/3.jpg\"/>" +
        "<enclosure length=\"1000\" type=\"audio/mpeg\" url=\"https://p/261203-lazanzara.mp3?a=1&amp;b=2\"/></item>" +
        "<item><title>La zanzara\n  del 4 dicembre 2026</title><pubDate>Fri, 4 Dec 2026 21:45:00 +0100</pubDate>" +
        "<enclosure type=\"audio/mpeg\" url=\"https://p/261204-lazanzara.mp3\"/></item>" +
        "<item><title>Senza audio</title><pubDate>Sat, 05 Dec 2026 10:00:00 GMT</pubDate></item>" +
        "<item><title>Video</title><pubDate>Sat, 05 Dec 2026 10:00:00 GMT</pubDate><enclosure type=\"video/mp4\" url=\"https://p/v.mp4\"/></item>" +
        "<item><title>Vecchia</title><pubDate>Mon, 30 Nov 2026 20:45:00 GMT</pubDate><enclosure url=\"https://p/old.mp3\"/></item>" +
        "</channel></rss>";

    static void TestPodcasts()
    {
        string json = "{\"results\":[{\"collectionName\":\"La Zanzara 1966\",\"artistName\":\"Altri\",\"feedUrl\":\"https://a/1.xml\"}," +
                      "{\"collectionName\":\"La zanzara\",\"artistName\":\"Radio 24\",\"feedUrl\":\"https://backr24.ilsole24ore.com/podcast/lazanzara.xml\"}]}";
        Eq(Podcasts.FeedUrlFromJson(json, "La Zanzara", "Radio 24"), "https://backr24.ilsole24ore.com/podcast/lazanzara.xml");
        Check(Podcasts.FeedUrlFromJson(json, "La Zanzara", "Radio 105") == null);
        Check(Podcasts.FeedUrlFromJson("{\"results\":[{\"collectionName\":\"X\",\"artistName\":\"Radio 24\"}]}", "X", "Radio 24") == null);
        Check(Podcasts.FeedUrlFromJson("<html>", "X", "Radio 24") == null);

        var list = Podcasts.EpisodesFromRss(SampleFeed);
        Eq(list.Count, 3);
        Eq(list[0].Title, "La zanzara del 4 dicembre 2026");
        Eq(list[0].Url, "https://p/261204-lazanzara.mp3");
        Eq(list[0].Date, new DateTime(2026, 12, 4, 20, 45, 0, DateTimeKind.Utc));
        Check(list[0].Image == null);
        Eq(list[1].Title, "La Zanzara del 3 dicembre 2026");
        Eq(list[1].Url, "https://p/261203-lazanzara.mp3?a=1&b=2");
        Eq(list[1].Image, "https://x/3.jpg");
        Eq(list[2].Url, "https://p/old.mp3");
        Eq(Podcasts.EpisodesFromRss(SampleFeed, 1).Count, 1);
        Check(Podcasts.EpisodesFromRss("<html><body>no</body></html>") == null);
        Check(Podcasts.EpisodesFromRss("non è xml") == null);
        Eq(Podcasts.EpisodesFromRss("<rss><channel></channel></rss>").Count, 0);

        Eq(Podcasts.ParseDate("Fri, 04 Dec 2026 20:45:00 GMT"), new DateTime(2026, 12, 4, 20, 45, 0, DateTimeKind.Utc));
        Eq(Podcasts.ParseDate("Mon, 6 Jul 2026 08:00 +0200"), new DateTime(2026, 7, 6, 6, 0, 0, DateTimeKind.Utc));
        Check(Podcasts.ParseDate("ieri") == null);
        Check(Podcasts.ParseDate("Fri, 31 Feb 2026 20:45:00 GMT") == null);
        string label = Podcasts.Label(new Episode { Title = "La zanzara", Date = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc) });
        Eq(label, "ven 4 dic · La zanzara");
        Eq(Podcasts.Label(new Episode { Title = "Senza data" }), "Senza data");
    }

    // tag ID3v2.4 con un frame di testo (codifica UTF-8)
    static byte[] Id3Text(string id, string text)
    {
        var body = new List<byte> { 3 };
        body.AddRange(Encoding.UTF8.GetBytes(text));
        byte[] Syncsafe(int n) => new[] { (byte)((n >> 21) & 0x7F), (byte)((n >> 14) & 0x7F), (byte)((n >> 7) & 0x7F), (byte)(n & 0x7F) };
        var frame = new List<byte>(Encoding.ASCII.GetBytes(id));
        frame.AddRange(Syncsafe(body.Count)); frame.Add(0); frame.Add(0); frame.AddRange(body);
        var tag = new List<byte>(Encoding.ASCII.GetBytes("ID3")) { 4, 0, 0 };
        tag.AddRange(Syncsafe(frame.Count)); tag.AddRange(frame);
        return tag.ToArray();
    }

    static void TestRtlTitles()
    {
        Eq(OnAir.RtlHlsUrl("https://streamingv2.shoutcast.com/rtl-1025"), "https://dd782ed59e2a4e86aabf6fc508674b59.msvdn.net/live/S97044836/WjpMtPyNjHwj/playlist_audio.m3u8");
        Eq(OnAir.RtlHlsUrl("http://streamingv2.shoutcast.com/RadioFreccia/"), "https://dd782ed59e2a4e86aabf6fc508674b59.msvdn.net/live/S3160845/D6MENOraq6Qy/playlist_audio.m3u8");
        Check(OnAir.RtlHlsUrl("https://streamingv2.shoutcast.com/rtl-1025-bestof") == null);
        Check(OnAir.RtlHlsUrl("https://streamingv2.shoutcast.com/rtl-1025_48.aac") != null);
        Check(OnAir.RtlHlsUrl("https://streamingv2.shoutcast.com/radiofreccia.aac")?.Contains("S3160845") == true);
        Check(OnAir.RtlHlsUrl("https://icy.unitedradio.it/RMC.aac") == null);
        Check(OnAir.RtlHlsUrl(null) == null);

        string music = "{\"songInfo\":{\"show\":{\"prg_title\":\"Miseria e nobiltà\"},\"present\":{\"class\":\"Music\",\"mus_art_name\":\"Avicii\"," +
                       "\"mus_sng_title\":\"Hey Brother\",\"mus_sng_itunescoverbig\":\"https://cloud.rtl.it/a.jpg\"},\"future\":null}}";
        var seg = Id3Text("PRIV", "com.apple.streaming.transportStreamTimestamp").Concat(Id3Text("TEXT", music)).Concat(new byte[] { 0xFF, 0xF1, 0x4C }).ToArray();
        var song = OnAir.SongFromRtlSegment(seg, seg.Length, out string cover);
        Eq(song?.title, "Hey Brother");
        Eq(song?.artist, "Avicii");
        Eq(cover, "https://cloud.rtl.it/a.jpg");
        string talk = "{\"songInfo\":{\"show\":{\"prg_title\":\"Miseria e nobiltà\"},\"present\":{\"class\":\"Commercial\",\"mus_sng_title\":\"Spot\"}}}";
        var t = Id3Text("TEXT", talk);
        song = OnAir.SongFromRtlSegment(t, t.Length, out cover);
        Eq(song?.title, "Miseria e nobiltà");
        Eq(song?.artist, "");
        Check(cover == null);
        var none = Id3Text("TIT2", "qualcosa");
        Check(OnAir.SongFromRtlSegment(none, none.Length, out _) == null);
        Check(OnAir.SongFromRtlSegment(new byte[] { 0xFF, 0xF1 }, 2, out _) == null);
        // lo stesso JSON dentro l'HLS suonato dal lettore (Id3.StreamTitle)
        var only = Id3Text("TEXT", music);
        Eq(Id3.StreamTitle(only, 0, only.Length), "Avicii - Hey Brother");
    }

    static void TestTracksSync()
    {
        FavoriteTracks L(string json) => FavoriteTracks.Parse(json, out _);
        var baseList = L("[{\"title\":\"A\",\"artist\":\"X\"},{\"title\":\"B\",\"artist\":\"Y\"}]");
        // qui: tolto B, aggiunto C; sul sito: tolto A? no, aggiunto D
        var local = L("[{\"title\":\"A\",\"artist\":\"X\"},{\"title\":\"C\",\"artist\":\"Z\",\"station\":\"RDS\"}]");
        var remote = L("[{\"title\":\"a\",\"artist\":\"x\"},{\"title\":\"B\",\"artist\":\"Y\"},{\"title\":\"D\",\"artist\":\"W\",\"added\":\"2026-12-07T10:00:00Z\"}]");
        var m = FavoriteTracks.SyncMerge(baseList, local, remote);
        EqList(m.Tracks.Select(t => t.Title), new[] { "A", "C", "D" });
        Eq(m.Tracks[1].Station, "RDS");
        Eq(m.Tracks[2].Added, new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc));
        // prima volta (senza base): si uniscono
        m = FavoriteTracks.SyncMerge(null, local, remote);
        EqList(m.Tracks.Select(t => t.Title), new[] { "A", "C", "B", "D" });
        // tolto dal sito: sparisce anche qui
        m = FavoriteTracks.SyncMerge(baseList, baseList, L("[{\"title\":\"B\",\"artist\":\"Y\"}]"));
        EqList(m.Tracks.Select(t => t.Title), new[] { "B" });
        Check(m.SameTracks(L("[{\"title\":\"b\",\"artist\":\"y\"}]")));
        Check(!m.SameTracks(baseList));

        // il Gist con i due file
        var g = BookmarksSync.ParseGist("{\"id\":\"abc\",\"files\":{\"radiotray-brani.json\":{\"content\":\"[]\",\"raw_url\":\"https://r/b\"}}}");
        Check(g.Content == null);
        Eq(g.TracksContent, "[]");
        Eq(g.TracksRawUrl, "https://r/b");
        Eq(BookmarksSync.FindGistId("[{\"id\":\"1\",\"files\":{\"altro.txt\":{}}},{\"id\":\"2\",\"files\":{\"radiotray-brani.json\":{}}},{\"id\":\"3\",\"files\":{\"radiotray-bookmarks.json\":{}}}]"), "3");
        Eq(BookmarksSync.FindGistId("[{\"id\":\"2\",\"files\":{\"radiotray-brani.json\":{}}}]"), "2");
        string body = BookmarksSync.GistBody(null, "[1]", false);
        Check(body.Contains("radiotray-brani.json") && !body.Contains("radiotray-bookmarks.json"));
        body = BookmarksSync.GistBody("[]", "[]", true);
        Check(body.Contains("radiotray-brani.json") && body.Contains("radiotray-bookmarks.json") && body.Contains("\"public\""));
    }

    static void TestEpisodePlayback()
    {
        Eq(Podcasts.ParseDuration("01:03:41"), 3821.0);
        Eq(Podcasts.ParseDuration("63:41"), 3821.0);
        Eq(Podcasts.ParseDuration("3821"), 3821.0);
        Eq(Podcasts.ParseDuration("boh"), 0.0);
        Eq(Podcasts.Clock(3909), "1:05:09");
        Eq(Podcasts.Clock(754), "12:34");
        Eq(Podcasts.Clock(-3), "0:00");

        string prog = "{\"title\":\"Radio2 Caterpillar\",\"block\":{\"title\":\"Puntate\",\"cards\":[" +
            "{\"title\":\"Radio2 Caterpillar del 03/12/2026\",\"episode_title\":\"Radio2 Caterpillar del 03/12/2026\",\"create_date\":\"03-12-2026\"," +
            "\"image\":\"/dl/img/c.jpg\",\"audio\":{\"url\":\"https://mediapolisvod.rai.it/relinker/relinkerServlet.htm?cont=B\",\"duration\":\"01:03:41\"}}," +
            "{\"title\":\"Radio2 Caterpillar del 04/12/2026\",\"create_date\":\"04-12-2026\",\"audio\":{\"url\":\"https://mediapolisvod.rai.it/relinker/relinkerServlet.htm?cont=A\",\"poster\":\"/dl/img/p.jpg\"}}," +
            "{\"title\":\"Senza audio\",\"create_date\":\"05-12-2026\"}]}}";
        var eps = Podcasts.EpisodesFromRaiProgramJson(prog);
        Eq(eps.Count, 2);
        Eq(eps[0].Title, "Radio2 Caterpillar del 04/12/2026");
        Eq(eps[0].Url, "https://mediapolisvod.rai.it/relinker/relinkerServlet.htm?cont=A");
        Eq(eps[0].Image, "https://www.raiplaysound.it/dl/img/p.jpg");
        Eq(eps[1].Duration, 3821.0);
        Eq(eps[1].Image, "https://www.raiplaysound.it/dl/img/c.jpg");
        Eq(eps[1].Date?.Day, 3);
        Check(Podcasts.EpisodesFromRaiProgramJson("{\"title\":\"x\"}") == null);
        Check(Podcasts.EpisodesFromRaiProgramJson("<html>") == null);

        string pal = "{\"events\":[{\"title\":\"Caterpillar\",\"start_date\":\"2026-12-07T18:45:00+0000\",\"end_date\":\"2026-12-07T20:00:00+0000\"," +
                     "\"program\":{\"path_id\":\"/programmi/radio2caterpillar.json\"}},{\"title\":\"GR\",\"start_date\":\"2026-12-07T20:00:00+0000\",\"end_date\":\"2026-12-07T20:05:00+0000\"}]}";
        Eq(OnAir.RaiProgramPathFromJson(pal, new DateTime(2026, 12, 7, 19, 0, 0, DateTimeKind.Utc)), "/programmi/radio2caterpillar.json");
        Check(OnAir.RaiProgramPathFromJson(pal, new DateTime(2026, 12, 7, 20, 1, 0, DateTimeKind.Utc)) == null);

        var pos = EpisodePositions.Parse(null);
        pos.Set("https://a/1.mp3", 754, 3600);
        pos.Set("https://a/2.mp3", 10, 3600);      // troppo presto: niente
        pos.Set("https://a/3.mp3", 3590, 3600);    // quasi finita: niente
        Eq(pos.Get("https://a/1.mp3"), 754.0);
        Eq(pos.Get("https://a/2.mp3"), 0.0);
        Eq(pos.Get("https://a/3.mp3"), 0.0);
        var again = EpisodePositions.Parse(pos.ToJson());
        Eq(again.Get("https://a/1.mp3"), 754.0);
        again.Set("https://a/1.mp3", 3599, 3600);
        Eq(again.Get("https://a/1.mp3"), 0.0);

        // due frame MP3 da 128 kbps a 44,1 kHz (417 byte ciascuno), dopo qualche byte di altro
        var mp3 = new byte[1000];
        void Frame(int at) { mp3[at] = 0xFF; mp3[at + 1] = 0xFB; mp3[at + 2] = 0x90; mp3[at + 3] = 0x00; }
        Frame(5); Frame(5 + 417);
        Eq(AudioFormat.Mp3Bitrate(mp3, mp3.Length), 128);
        Eq(AudioFormat.Mp3Bitrate(new byte[100], 100), 0);
    }

    static void TestPodcastLibrary()
    {
        string json = "{\"generated\":\"x\",\"podcasts\":[{\"id\":\"p1\",\"title\":\"Digitalia\",\"image\":\"https://d/i.jpg\",\"episodes\":[" +
            "{\"id\":\"e1\",\"title\":\"Vecchia\",\"date\":\"2026-11-30T10:00:00Z\",\"duration\":3600,\"url\":\"https://d/1.mp3\"}," +
            "{\"id\":\"e2\",\"title\":\"Nuova\",\"date\":\"2026-12-07T10:00:00Z\",\"duration\":0,\"url\":\"https://d/2.mp3\",\"link\":\"https://d/2\"}," +
            "{\"id\":\"\",\"title\":\"Senza id\",\"url\":\"https://d/3.mp3\"},{\"id\":\"e4\",\"title\":\"Senza audio\",\"url\":\"\"}]}," +
            "{\"title\":\"Senza id\"},{\"id\":\"p2\",\"title\":\"EasyApple\",\"episodes\":[{\"id\":\"e5\",\"title\":\"Mezzo\",\"date\":\"2026-12-05T10:00:00Z\",\"url\":\"https://e/5.mp3\"}]}]}";
        var shows = PodcastLibrary.Parse(json);
        Eq(shows.Count, 2);
        EqList(shows[0].Episodes.Select(e => e.Id), new[] { "e2", "e1" });
        Eq(shows[0].Episodes[1].Duration, 3600.0);
        Eq(shows[0].Episodes[0].Podcast, "Digitalia");
        Eq(shows[0].Episodes[0].PodcastImage, "https://d/i.jpg");
        Eq(shows[0].Episodes[0].Link, "https://d/2");
        Check(PodcastLibrary.Parse("<html>") == null);
        Check(PodcastLibrary.Find(shows, "e5").Title == "Mezzo");

        var st = new PodcastState();
        var now = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
        EqList(PodcastLibrary.Latest(shows, st, 2).Select(e => e.Id), new[] { "e2", "e5" });
        Check(PodcastLibrary.IsNew(shows[0].Episodes[0], st, now));
        Check(!PodcastLibrary.IsNew(shows[0].Episodes[1], st, now));
        st.SetPosition("e5", 750, 0, 1000);
        Eq(st.Position("e5"), 750.0);
        Check(PodcastLibrary.Label(PodcastLibrary.Find(shows, "e5"), st, now, true).StartsWith("EasyApple · "));
        Check(PodcastLibrary.Label(PodcastLibrary.Find(shows, "e5"), st, now, false).EndsWith("(riprendi da 12:30)"));
        st.SetPosition("e5", 3, 0, 1100);                 // primi secondi: non cambia niente
        Eq(st.Position("e5"), 750.0);
        st.ToggleQueue("e1", 2000);
        st.ToggleQueue("e2", 2001);
        Eq(st.NextInQueue("e1"), "e2");
        Eq(st.NextInQueue("zz"), "e1");
        Check(st.NextInQueue("e2") == null);
        st.SetPosition("e1", 3590, 3600, 3000);           // quasi finita: ascoltata e fuori dalla coda
        Check(st.IsDone("e1") && !st.InQueue("e1") && st.Position("e1") == 0);
        EqList(PodcastLibrary.Latest(shows, st, 5).Select(e => e.Id), new[] { "e2", "e5" });
        Check(PodcastLibrary.Label(shows[0].Episodes[1], st, now, false).StartsWith("✓ "));

        // stesso formato del sito, andata e ritorno (i podcast aggiunti dal sito restano com'erano)
        string site = "{\"pos\":{\"e9\":{\"s\":100,\"t\":5000,\"d\":1800}},\"done\":{\"e8\":4000},\"queue\":[\"e9\",\"e9\"],\"queueAt\":4500," +
                      "\"added\":[{\"key\":\"apple:1\",\"title\":\"AppStories\"}],\"addedAt\":42}";
        var remote = PodcastState.Parse(site);
        Eq(remote.Position("e9"), 100.0);
        EqList(remote.Queue, new[] { "e9" });
        var again = PodcastState.Parse(remote.ToJson());
        Check(again.Same(remote));
        Check(again.ToJson().Contains("AppStories"));
        Check(PodcastState.Parse("non json").Positions.Count == 0);

        // unione: posizione più recente, ascoltate sommate, coda modificata per ultima
        var local = new PodcastState();
        local.SetPosition("e9", 200, 1800, 6000);         // più recente di quella del Gist
        local.SetPosition("e8", 50, 0, 4500);             // ripresa dopo essere stata ascoltata (4000): torna da ascoltare
        local.Done["e7"] = 100;
        local.Queue = new List<string> { "e7" }; local.QueueAt = 1000;
        var m = PodcastState.Merge(local, remote);
        Eq(m.Position("e9"), 200.0);
        Check(!m.IsDone("e8") && m.Position("e8") == 50);
        Check(m.IsDone("e7"));
        EqList(m.Queue, new[] { "e9" });
        Eq(m.AddedAt, 42L);
        var m2 = PodcastState.Merge(remote, local);
        Check(m2.Positions.Count == m.Positions.Count && m2.Done.Count == m.Done.Count && m2.Position("e9") == 200);
        // podcast aggiunti dal sito con Scopri: Apple Podcasts e Spreaker, con gli stessi id del sito
        var withAdded = PodcastState.Parse("{\"added\":[{\"key\":\"a1438\",\"source\":\"apple\",\"id\":1438,\"title\":\"AppStories\",\"image\":\"https://a/i.jpg\"}," +
                                           "{\"key\":\"s99\",\"source\":\"spreaker\",\"id\":99,\"title\":\"Spr\"},{\"key\":\"x\",\"source\":\"altro\",\"id\":1,\"title\":\"No\"}],\"addedAt\":5}");
        var addedShows = PodcastLibrary.AddedShows(withAdded);
        Eq(addedShows.Count, 2);
        Eq(addedShows[0].remoteId, "1438");
        Check(addedShows[0].show.Added && addedShows[0].show.Id == "a1438");
        Check(PodcastLibrary.AddedEpisodesUrl("apple", "1438").Contains("lookup?id=1438&entity=podcastEpisode"));
        Eq(PodcastLibrary.AddedEpisodesUrl("spreaker", "99"), "https://api.spreaker.com/v2/shows/99/episodes?limit=30");
        var apple = PodcastLibrary.EpisodesFromApple("{\"results\":[{\"wrapperType\":\"track\",\"collectionId\":1438}," +
            "{\"wrapperType\":\"podcastEpisode\",\"trackId\":7001,\"trackName\":\"Vecchia\",\"episodeUrl\":\"https://a/1.mp3\",\"releaseDate\":\"2026-11-30T10:00:00Z\",\"trackTimeMillis\":3600000}," +
            "{\"wrapperType\":\"podcastEpisode\",\"trackId\":7002,\"trackName\":\"Nuova\",\"episodeUrl\":\"https://a/2.mp3\",\"releaseDate\":\"2026-12-07T10:00:00Z\",\"trackViewUrl\":\"https://p/2\"}]}", addedShows[0].show);
        EqList(apple.Select(e => e.Id), new[] { "a7002", "a7001" });
        Eq(apple[1].Duration, 3600.0);
        Eq(apple[0].Podcast, "AppStories");
        Eq(apple[0].Link, "https://p/2");
        var spr = PodcastLibrary.EpisodesFromSpreaker("{\"response\":{\"items\":[{\"episode_id\":55,\"title\":\"Uno\",\"playback_url\":\"https://s/55.mp3\"," +
            "\"published_at\":\"2026-12-01 08:30:00\",\"duration\":125000,\"image_url\":\"https://s/i.jpg\"}]}}", addedShows[1].show);
        Eq(spr[0].Id, "s55");
        Eq(spr[0].Date, new DateTime(2026, 12, 1, 8, 30, 0, DateTimeKind.Utc));
        Eq(spr[0].Duration, 125.0);
        Check(PodcastLibrary.EpisodesFromApple("<html>", addedShows[0].show) == null);
        Check(PodcastLibrary.AddedShows(new PodcastState()).Count == 0);

        var older = new PodcastState(); older.SetPosition("e1", 60, 0, 10); older.Done["e1"] = 20;
        Check(PodcastState.Merge(older, new PodcastState()).IsDone("e1"));   // ascoltata dopo l'ultima posizione: vince ascoltata
    }

    static void TestSeriesLibrary()
    {
        string catalog = "{\"titles\":{\"marefuori\":{\"kind\":\"serie\",\"title\":\"Mare fuori\",\"image\":\"/dl/img/m.jpg\",\"blocks\":[" +
            "{\"name\":\"Episodi\",\"sets\":[{\"name\":\"Stagione 1\",\"path\":\"/programmi/marefuori/ContentSet-1.json\"},{\"name\":\"Stagione 2\",\"path\":\"/programmi/marefuori/ContentSet-2.json\"}]}," +
            "{\"name\":\"Extra\",\"sets\":[{\"name\":\"X\",\"path\":\"/programmi/marefuori/ContentSet-x.json\"}]}]}," +
            "\"report\":{\"kind\":\"programmi\",\"title\":\"Report\",\"blocks\":[{\"name\":\"Inchieste\",\"sets\":[{\"path\":\"/programmi/report/ContentSet-i.json\"}]}," +
            "{\"name\":\"Puntate\",\"sets\":[{\"path\":\"/programmi/report/ContentSet-p1.json\"},{\"path\":\"/programmi/report/ContentSet-p0.json\"}]}]},\"vuoto\":{\"title\":\"\"}}}";
        var titles = SeriesLibrary.ParseCatalog(catalog);
        Eq(titles.Count, 2);
        EqList(titles["marefuori"].SetPaths, new[] { "/programmi/marefuori/ContentSet-1.json", "/programmi/marefuori/ContentSet-2.json" });
        EqList(titles["report"].SetPaths, new[] { "/programmi/report/ContentSet-p1.json" });
        Check(titles["report"].Image == null);
        Check(SeriesLibrary.ParseCatalog("<html>") == null);

        string set = "{\"items\":[{\"id\":\"ContentItem-a1\",\"season\":\"6\",\"episode\":\"1\",\"episode_title\":\"La legge\",\"name\":\"Mare fuori - S6E1\"," +
            "\"duration_in_minutes\":\"69 min\",\"weblink\":\"/video/2026/02/Mare-fuori-a1.html\",\"images\":{\"landscape\":\"/dl/img/a1.jpg\"}}," +
            "{\"id\":\"ContentItem-a2\",\"name\":\"Puntata del 6/12\",\"path_id\":\"/video/2026/12/Report-a2.json\"},{\"id\":\"ContentItem-a3\"}]}";
        var eps = SeriesLibrary.ParseSet(set, "marefuori");
        Eq(eps.Count, 2);
        Eq(eps[0].Id, "a1");
        Eq(eps[0].Label, "S6 E1 · La legge");
        Eq(eps[0].Url, "https://www.raiplay.it/video/2026/02/Mare-fuori-a1.html");
        Eq(eps[0].Image, "https://www.raiplay.it/resizegd/400x-/dl/img/a1.jpg");
        Eq(eps[1].Label, "Puntata del 6/12");
        Eq(eps[1].Url, "https://www.raiplay.it/video/2026/12/Report-a2.html");

        var st = SeriesState.Parse("{\"follow\":{\"marefuori\":{\"on\":true,\"t\":10},\"report\":{\"on\":false,\"t\":5}},\"seen\":{\"a1\":{\"on\":true,\"t\":7}}}");
        Check(st.IsFollowing("marefuori") && !st.IsFollowing("report"));
        EqList(st.Followed, new[] { "marefuori" });
        Check(st.IsSeen("a1"));
        var list = new List<SeriesEpisode> { new SeriesEpisode { Id = "a1" }, new SeriesEpisode { Id = "a2" }, new SeriesEpisode { Id = "a3" } };
        Eq(SeriesLibrary.Next(titles["marefuori"], list, st).Id, "a2");
        st.SetSeen("a3", true, 20);
        Eq(SeriesLibrary.Next(titles["marefuori"], list, st).Id, "a2");   // dopo l'ultimo visto (a3) non c'è niente: il primo non visto
        Eq(SeriesLibrary.Next(titles["report"], list, st).Id, "a2");
        st.SetSeen("a2", true, 21);
        Check(SeriesLibrary.Next(titles["marefuori"], list, st) == null);
        Check(SeriesState.Parse(st.ToJson()).Same(st));

        var other = SeriesState.Parse("{\"follow\":{\"marefuori\":{\"on\":false,\"t\":30}},\"seen\":{\"a1\":{\"on\":false,\"t\":1}}}");
        var m = SeriesState.Merge(st, other);
        Check(!m.IsFollowing("marefuori"));    // tolta dopo (30 > 10)
        Check(m.IsSeen("a1"));                 // la modifica di "non visto" è più vecchia (1 < 7)
        Check(SeriesState.Merge(other, st).Same(m));
    }

    static void TestShowTimes()
    {
        var show = new Show { Name = "Effetto notte", Days = 31, Slots = "21:00-22:00", BuiltIn = true, Station = "Radio 24" };
        Eq(Shows.DescribeTimes(show, new DateTime(2026, 12, 7, 21, 5, 0)), "21:00–22:00 · mancano 55 min");
        Check(Shows.DescribeTimes(show, new DateTime(2026, 12, 7, 22, 0, 0)) == null);
        var night = new Show { Name = "Notte", Days = 1, Slots = "23:00-02:00" };
        Eq(Shows.DescribeTimes(night, new DateTime(2026, 12, 8, 1, 30, 0)), "23:00–02:00 · mancano 30 min");   // martedì notte, iniziato lunedì
        var midnight = new Show { Name = "Fino a mezzanotte", Days = 127, Slots = "21:00-24:00" };
        Eq(Shows.DescribeTimes(midnight, new DateTime(2026, 12, 7, 23, 59, 0)), "21:00–00:00 · mancano 1 min");
        string site = "{\"generated\":\"x\",\"radios\":{\"Radio 24\":{\"Smart Car\":[{\"title\":\"Automotive\",\"date\":\"2026-12-03T09:00:00+00:00\"," +
                      "\"url\":\"https://podcast-radio24.ilsole24ore.com/a.mp3\",\"image\":null}]}}}";
        var eps = Podcasts.EpisodesFromSiteJson(site, "Radio 24", "Smart Car");
        Eq(eps.Count, 1);
        Eq(eps[0].Title, "Automotive");
        Eq(eps[0].Date, new DateTime(2026, 12, 3, 9, 0, 0, DateTimeKind.Utc));
        Check(Podcasts.EpisodesFromSiteJson(site, "Radio 24", "Altro") == null);
        Check(Podcasts.EpisodesFromSiteJson("<html>", "Radio 24", "Smart Car") == null);
    }

    static void TestM3U()
    {
        var u = Parse("#EXTM3U\n#EXTINF:-1,Radio\nhttp://a.example.com/stream\n\n#commento\nhttps://b.example.com/x.aac\n", "audio/x-mpegurl", out string format);
        Eq(format, "M3U");
        EqList(u, new[] { "http://a.example.com/stream", "https://b.example.com/x.aac" });
        EqList(Parse("http://a/1\nhttp://a/2\n", "text/plain", out _), new[] { "http://a/1", "http://a/2" });
        Check(Parse("<!DOCTYPE html><html><body>ciao</body></html>", "text/html", out _) == null);
        Check(Parse("ID3\x03 qualcosa", "application/octet-stream", out _) == null);
        Check(PlaylistParser.UrlsFromData(new byte[] { 0xFF, 0xFB, 0x90, 0x00, 0x00, 0x41 }, "text/plain", null, out _) == null);
        Check(Parse("http://a/1\n", "image/png", out _) == null);
    }

    static void TestASXAndXSPF()
    {
        var u = Parse("<ASX version=\"3.0\"><Entry><REF HREF=\"http://a.example.com/s?x=1&amp;y=2\"/></Entry>" +
                      "<entry><ref href='mms://b.example.com/s' /></entry></ASX>", "video/x-ms-asf", out string format);
        Eq(format, "ASX");
        EqList(u, new[] { "http://a.example.com/s?x=1&y=2", "mms://b.example.com/s" });
        u = Parse("<?xml version=\"1.0\"?><playlist version=\"1\" xmlns=\"http://xspf.org/ns/0/\"><trackList>" +
                  "<track><location>http://a.example.com/1</location></track>" +
                  "<track><location>\n  http://a.example.com/2\n</location></track></trackList></playlist>", "application/xspf+xml", out format);
        Eq(format, "XSPF");
        EqList(u, new[] { "http://a.example.com/1", "http://a.example.com/2" });
    }

    static void TestTrackInfo()
    {
        var t = TrackInfo.FromStreamTitle("Miles Davis - So What");
        Eq(t.Artist, "Miles Davis");
        Eq(t.Title, "So What");
        Eq(t.Text, "So What\nMiles Davis");
        t = TrackInfo.FromStreamTitle("Miles Davis - So What", split: false);
        Eq(t.Title, "Miles Davis - So What");
        Eq(t.Artist, "");
        t = TrackInfo.FromStreamTitle("  Notiziario  ");
        Eq(t.Title, "Notiziario");
        Eq(t.Text, "Notiziario");
        t = TrackInfo.FromStreamTitle("Artista - Brano - Remix");
        Eq(t.Artist, "Artista");
        Eq(t.Title, "Brano - Remix");
        Check(TrackInfo.FromStreamTitle(" - ").IsEmpty);
        Check(TrackInfo.FromStreamTitle("-").IsEmpty);
        Check(TrackInfo.FromStreamTitle(null).IsEmpty);
        t = TrackInfo.FromStreamTitle("Adele - title=\"Hello\" text=\"Hello\" song_spot=\"M\"");
        Eq(t.Artist, "Adele");
        Eq(t.Title, "Hello");
        Check(TrackInfo.Create("a", "b").SameAs(TrackInfo.Create(" a ", "b")));
        Check(!TrackInfo.Create("a", "b").SameAs(TrackInfo.Create("a", "c")));

        // Mediaset e RDS
        t = TrackInfo.FromStreamTitle("VASCO ROSSI~ALBACHIARA~ALBUM~1979~ISRC~240~0~0~RADIO 105");
        Eq(t.Artist, "Vasco Rossi");
        Eq(t.Title, "Albachiara");
        t = TrackInfo.FromStreamTitle("~GAZZELLE - OGNI VOLTA CHE SEI QUI~~0~~122~2026-11-23T09:58:40~2026-11-23T09:58:40~Radio 105");
        Eq(t.Artist, "Gazzelle");
        Eq(t.Title, "Ogni Volta Che Sei Qui");
        t = TrackInfo.FromStreamTitle("Cada Vez [Grant Nelson Club Mix [RMC Edit]]~Negrocan~~1996~~219~2026-12-04T03:00:18~2026-12-04T03:02:40~Radio Monte Carlo Vip Lounge~142.41~1656cdaa-fd2d-4801-af85-53fd6cdfcde5");
        Eq(t.Artist, "Negrocan");
        Eq(t.Title, "Cada Vez [Grant Nelson Club Mix [RMC Edit]]");
        t = TrackInfo.FromStreamTitle("Imposter~Louis Tomlinson~~2026~GB5KW2501851~154~2026-12-05T22:26:54~2026-12-05T22:28:16~Radio 105 Hits~82.01~e2a719f4-76b2-4c3f-92c0-e1523f688802");
        Eq(t.Artist, "Louis Tomlinson");
        Eq(t.Title, "Imposter");
        Check(Artwork.KnownLogo("http://edge.radiomontecarlo.net/rmcweb001").StartsWith("https://img-api.cloud.mediaset.net/"));
        Eq(Artwork.KnownLogo("https://icy.unitedradio.it/rmcweb020"), Artwork.KnownLogo("http://edge.radiomontecarlo.net/RMCWEB020"));
        Eq(Artwork.KnownLogo("https://icy.unitedradio.it/rmcweb024"), null);   // Summer: niente logo sul sito
        Eq(Artwork.KnownLogo("http://icecast.unitedradio.it/RMC.mp3"), null);
        Eq(Artwork.KnownLogo(null), null);
        Check(Artwork.KnownLogo("https://icestreaming.rai.it/6.mp3").Contains("isoradio"));
        Check(Artwork.KnownLogo("https://mediapolis.rai.it/relinker/relinkerServlet.htm?cont=173875").Contains("isoradio"));
        Check(Artwork.KnownLogo("https://icestreaming.rai.it/1.mp3").Contains("radio-1"));
        Check(Artwork.KnownLogo("http://icecast.unitedradio.it/Radio105.mp3") != null);
        Eq(Artwork.KnownLogo("http://icy.unitedradio.it/105Hits.mp3"), Artwork.KnownLogo("http://icecast.unitedradio.it/Radio105.mp3"));
        // logo grande di TuneIn quando quello dell'archivio è una favicon (Smooth Jazz Global)
        Eq(Artwork.HomepageHostFromJson("[{\"homepage\":\"\"},{\"homepage\":\"https://www.smoothjazz.com/\"}]"), "smoothjazz.com");
        Eq(Artwork.HomepageHostFromJson("[]"), null);
        Check(Artwork.TuneInSearchUrl("Smooth Jazz Global").Contains("query=Smooth%20Jazz%20Global"));
        string tunein = "{\"body\":[{\"item\":\"station\",\"text\":\"Funkmania Smooth Jazz\",\"image\":\"http://cdn-profiles.tunein.com/p1/images/logoq.png?t=4\"},"
            + "{\"item\":\"show\",\"text\":\"SmoothJazz.com Global show\",\"image\":\"http://cdn-profiles.tunein.com/p2/images/logoq.png\"},"
            + "{\"item\":\"station\",\"text\":\"SmoothJazz.com Global\",\"image\":\"http://cdn-profiles.tunein.com/s16735/images/logoq.png?t=162377\"}]}";
        Eq(Artwork.TuneInLogoFromJson(tunein, "Smooth Jazz Global", null), "https://cdn-profiles.tunein.com/s16735/images/logog.png");
        Eq(Artwork.TuneInLogoFromJson(tunein, "Altro nome", "smoothjazz.com"), "https://cdn-profiles.tunein.com/s16735/images/logog.png");
        Eq(Artwork.TuneInLogoFromJson(tunein, "Radio Pippo", "pippo.it"), null);
        Eq(Artwork.TuneInLogoFromJson("[]", "x", null), null);
        // palinsesti scaricati da GitHub uniti a quelli dell'app, radio per radio
        string app = "{\"radios\":[{\"name\":\"A\",\"updated\":\"2026-12\",\"match\":[\"aaaa\"],\"shows\":[]},{\"name\":\"B\",\"updated\":\"2026-12\",\"match\":[\"bbbb\"],\"shows\":[]}]}";
        string net = "{\"radios\":[{\"name\":\"A\",\"updated\":\"2026-11\",\"match\":[\"vecchio\"],\"shows\":[]},{\"name\":\"B\",\"updated\":\"2027-01\",\"match\":[\"nuovo\"],\"shows\":[]},{\"name\":\"C\",\"updated\":\"2027-01\",\"match\":[\"cccc\"],\"shows\":[]}]}";
        string merged = Shows.MergeSchedules(app, net);
        Check(merged.Contains("aaaa") && !merged.Contains("vecchio"));   // A: quello dell'app è più nuovo
        Check(merged.Contains("nuovo") && !merged.Contains("bbbb"));     // B: quello scaricato è più nuovo
        Check(merged.Contains("cccc"));                                  // C: solo su GitHub
        Check(Shows.MergeSchedules(app, "non è json").Contains("bbbb"));
        string appFm = "{\"radios\":[{\"name\":\"A\",\"updated\":\"2026-12\",\"match\":[\"aaaa\"],\"fm\":{\"SI\":[\"90.8\"]},\"shows\":[]}]}";
        string netNoFm = "{\"radios\":[{\"name\":\"A\",\"updated\":\"2026-12\",\"match\":[\"aaaa\"],\"shows\":[]}]}";
        Check(Shows.MergeSchedules(appFm, netNoFm).Contains("90.8"));   // il campo nuovo dell'app resta
        Check(Shows.MergeSchedules(app, null).Contains("bbbb"));
        t = TrackInfo.FromStreamTitle("Azzurro * Adriano Celentano * 11712");
        Eq(t.Title, "Azzurro");
        Eq(t.Artist, "Adriano Celentano");
        Check(TrackInfo.FromStreamTitle("LINK * 1002264").IsEmpty);
        // maiuscole ammorbidite solo se tutto maiuscolo
        Eq(TrackInfo.Create("PINGUINI TATTICI NUCLEARI", null).Title, "Pinguini Tattici Nucleari");
        Eq(TrackInfo.Create("ABC", null).Title, "ABC");
        Eq(TrackInfo.Create("Bella CIAO", null).Title, "Bella CIAO");

        Eq(TrackInfo.FromStreamTitle("A - B").Swapped().Title, "A");
        // jingle
        Check(TrackInfo.FromStreamTitle("Radio 105").IsFillerForStation("Radio 105 Network"));
        Check(TrackInfo.FromStreamTitle("RADIO SUBASIO").IsFillerForStation("Subasio"));
        Check(TrackInfo.FromStreamTitle("Radiofreccia - Il rock").IsFillerForStation("RadioFreccia"));
        Check(!TrackInfo.FromStreamTitle("Miles Davis - So What").IsFillerForStation("Radio Jazz"));

        Eq(TrackInfo.Truncate("abcdef", 10), "abcdef");
        Eq(TrackInfo.Truncate("abcdefghij", 5), "abcd…");
        Eq(TrackInfo.Truncate("Città più lunga di così", 8).Length, 8);
    }

    /// Stream ICY finto: [audio metaint][len][meta]... ; un titolo per blocco ("" = blocco vuoto)
    static byte[] IcyStream(int metaint, string[] titles, Encoding enc)
    {
        var d = new List<byte>();
        foreach (var t in titles)
        {
            d.AddRange(Enumerable.Repeat((byte)0xAB, metaint));
            if (t.Length == 0) { d.Add(0); continue; }
            var meta = enc.GetBytes($"StreamTitle='{t}';StreamUrl='';").ToList();
            int blocks = (meta.Count + 15) / 16;
            while (meta.Count < blocks * 16) meta.Add(0);
            d.Add((byte)blocks);
            d.AddRange(meta);
        }
        return d.ToArray();
    }

    static void TestIcy()
    {
        var titles = new[] { "Miles Davis - So What", "", "Mina - L'importante è finire", "Mina - L'importante è finire" };
        var stream = IcyStream(100, titles, Encoding.UTF8);

        int audio = 0;
        bool clean = true;
        void Audio(byte[] b, int o, int n) { audio += n; for (int k = 0; k < n; k++) if (b[o + k] != 0xAB) clean = false; }

        var p = new IcyParser(100);
        EqList(p.Feed(stream, 0, stream.Length, Audio), new[] { "Miles Davis - So What", "Mina - L'importante è finire", "Mina - L'importante è finire" });
        Eq(audio, 400);
        Check(clean);

        // a pezzetti di 7 byte e un byte alla volta: i blocchi di rete tagliano ovunque
        foreach (int step in new[] { 7, 1 })
        {
            p = new IcyParser(100);
            audio = 0;
            var found = new List<string>();
            for (int i = 0; i < stream.Length; i += step) found.AddRange(p.Feed(stream, i, Math.Min(step, stream.Length - i), Audio));
            Eq(found.Count, 3);
            Eq(found[0], "Miles Davis - So What");
            Eq(audio, 400);
            Check(clean);
        }

        // Latin-1
        var latin = IcyStream(50, new[] { "Battiato - Centro di gravità" }, PlaylistParser.Latin1);
        EqList(new IcyParser(50).Feed(latin, 0, latin.Length, null), new[] { "Battiato - Centro di gravità" });

        // senza metadati: tutto audio
        audio = 0;
        Check(new IcyParser(0).Feed(new byte[10], 0, 10, Audio).Count == 0);
        Eq(audio, 10);

        Eq(IcyParser.StreamTitleFromMetadata(D("StreamTitle='';")), "");
        Eq(IcyParser.StreamTitleFromMetadata(D("StreamUrl='x';")), null);
        Eq(IcyParser.StreamTitleFromMetadata(D("StreamTitle='Senza fine")), "Senza fine");
        Eq(IcyParser.StreamTitleFromMetadata(D("streamtitle=\"A - B\";")), "A - B");
        Eq(IcyParser.StreamTitleFromMetadata(D("StreamTitle='L'amore';")), "L'amore");
    }

    static void TestStationName()
    {
        Eq(IcyParser.StationNameFromHeader(" Radio 105 "), "Radio 105");
        Eq(IcyParser.StationNameFromHeader("no name"), null);
        Eq(IcyParser.StationNameFromHeader("Unspecified"), null);
        Eq(IcyParser.StationNameFromHeader(""), null);
        Eq(IcyParser.StationNameFromHeader(null), null);
        Eq(IcyParser.StationNameFromHeader("server_tecnico"), null);
        string mangled = PlaylistParser.Latin1.GetString(Encoding.UTF8.GetBytes("Radio Città"));
        Eq(IcyParser.StationNameFromHeader(mangled), "Radio Città");
        Eq(IcyParser.StationNameFromHeader("Radio Città"), "Radio Città");
    }

    static byte[] Mp3Frames(int count)
    {
        // MPEG1 layer III, 128 kbps, 44100 Hz, senza padding: 417 byte
        var d = new List<byte>();
        for (int i = 0; i < count; i++)
        {
            var f = new byte[417];
            f[0] = 0xFF; f[1] = 0xFB; f[2] = 0x90; f[3] = 0x00;
            d.AddRange(f);
        }
        return d.ToArray();
    }

    static byte[] AdtsFrames(int count)
    {
        var d = new List<byte>();
        for (int i = 0; i < count; i++)
        {
            int len = 200;
            var f = new byte[len];
            f[0] = 0xFF; f[1] = 0xF1; f[2] = 0x50; f[3] = (byte)(0x80 | (len >> 11));
            f[4] = (byte)((len >> 3) & 0xFF); f[5] = (byte)(((len & 7) << 5) | 0x1F); f[6] = 0xFC;
            d.AddRange(f);
        }
        return d.ToArray();
    }

    static void TestAudioFormat()
    {
        Eq(AudioFormat.FromContentType("audio/mpeg"), AudioKind.Mp3);
        Eq(AudioFormat.FromContentType("audio/aacp; charset=x"), AudioKind.Aac);
        Eq(AudioFormat.FromContentType("application/ogg"), AudioKind.Ogg);
        Eq(AudioFormat.FromContentType("text/html; charset=utf-8"), AudioKind.Html);
        Eq(AudioFormat.FromContentType("application/octet-stream"), AudioKind.Unknown);
        Eq(AudioFormat.FromContentType(null), AudioKind.Unknown);

        var mp3 = Mp3Frames(4);
        Eq(AudioFormat.Sniff(mp3, mp3.Length), AudioKind.Mp3);
        // con un pezzo di frame davanti (lo stream si prende a metà)
        var shifted = new byte[] { 1, 2, 3, 0xFF, 0x00 }.Concat(mp3).ToArray();
        Eq(AudioFormat.Sniff(shifted, shifted.Length), AudioKind.Mp3);
        var aac = AdtsFrames(4);
        Eq(AudioFormat.Sniff(aac, aac.Length), AudioKind.Aac);
        Eq(AudioFormat.Sniff(D("ID3\x04\x00 tag"), 9), AudioKind.Mp3);
        Eq(AudioFormat.Sniff(D("OggS\x00\x02"), 6), AudioKind.Ogg);
        Eq(AudioFormat.Sniff(D("  <!DOCTYPE html><html>"), 23), AudioKind.Html);
        Eq(AudioFormat.Sniff(new byte[64], 64), AudioKind.Unknown);
    }

    static void TestNetMessages()
    {
        Check(NetMessages.ForHttpStatus(403, true, true).StartsWith(NetMessages.ProxyBlocked));
        Check(NetMessages.ForHttpStatus(403, true, false).StartsWith(NetMessages.ProxyBlocked));
        Check(NetMessages.ForHttpStatus(503, true, true).StartsWith(NetMessages.ProxyBlocked));
        Check(NetMessages.ForHttpStatus(407, false, false).Contains("proxy"));
        Eq(NetMessages.ForHttpStatus(404, true, true), "Stazione non trovata (HTTP 404)");
        Check(!NetMessages.ForHttpStatus(403, false, false).Contains("proxy"));
        Check(NetMessages.ForHttpStatus(502, true, false).Contains("proxy"));
        Eq(NetMessages.ForHttpStatus(500, false, false), null);
        Eq(NetMessages.ForHttpStatus(500, true, false), null);
        Check(NetMessages.ForHtmlInsteadOfAudio(true).StartsWith(NetMessages.ProxyBlocked));
    }


    static void TestHlsPlaylist()
    {
        var master = HlsPlaylist.Parse("#EXTM3U\n#EXT-X-STREAM-INF:PROGRAM-ID=1,BANDWIDTH=122225,CODECS=\"mp4a.40.5\"\nplay1.m3u8\n" +
                                       "#EXT-X-STREAM-INF:BANDWIDTH=64000,CODECS=\"mp4a.40.29\"\nhttps://cdn.example.com/low.m3u8\n" +
                                       "#EXT-X-STREAM-INF:BANDWIDTH=900000,CODECS=\"avc1.42e01e,mp4a.40.2\",RESOLUTION=640x360\nvideo.m3u8\n",
                                       new Uri("https://x.example.com/radio/master.m3u8"));
        Check(master.IsMaster);
        Eq(master.Variants.Count, 3);
        Eq(master.Variants[0].Url, "https://x.example.com/radio/play1.m3u8");
        Eq(master.Variants[0].Codecs, "mp4a.40.5");
        Check(master.Variants[2].HasVideo);
        Eq(master.ChooseVariant().Bandwidth, 122225);   // solo audio, la migliore fino a 320 kbit/s

        var media = HlsPlaylist.Parse("#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:5\n#EXT-X-MEDIA-SEQUENCE:173979102\n" +
                                      "#EXT-X-DISCONTINUITY-SEQUENCE:0\n#MY-USER-HEADER-DATA:SERVER=\"primary\"\n#EXTINF:3.968,\nmedia_173979102.aac\n" +
                                      "#EXTINF:4.032,\nmedia_173979103.aac\n#EXTINF:3.968,\nmedia_173979104.aac\n",
                                      new Uri("https://stream.rds.radio/audio/rds.stream_aac/chunklist.m3u8"));
        Check(!media.IsMaster);
        Eq(media.TargetDuration, 5.0);
        Eq(media.Segments.Count, 3);
        Eq(media.Segments[0].Sequence, 173979102L);
        Eq(media.Segments[2].Sequence, 173979104L);
        Eq(media.Segments[1].Url, "https://stream.rds.radio/audio/rds.stream_aac/media_173979103.aac");
        Eq(media.Segments[1].Duration, 4.032);
        Check(!media.EndList && !media.HasInitSegment && !media.Encrypted);

        var other = HlsPlaylist.Parse("#EXTM3U\n#EXT-X-MAP:URI=\"init.mp4\"\n#EXT-X-KEY:METHOD=AES-128,URI=\"k\"\n#EXTINF:6,titolo, con virgola\nseg1.m4s\n#EXT-X-ENDLIST\n",
                                      new Uri("http://a/b/c.m3u8"));
        Check(other.HasInitSegment && other.Encrypted && other.EndList);
        Eq(other.Segments[0].Url, "http://a/b/seg1.m4s");
        Eq(other.Segments[0].Sequence, 0L);
        var a = HlsPlaylist.Attributes("#EXT-X-STREAM-INF:BANDWIDTH=1,CODECS=\"a,b\",X=y");
        Eq(a["CODECS"], "a,b");
        Eq(a["X"], "y");
    }

    /// Tag ID3v2.4 con i frame dati
    static byte[] Id3Tag(params (string id, byte[] data)[] frames)
    {
        var body = new List<byte>();
        foreach (var (id, data) in frames)
        {
            body.AddRange(Encoding.ASCII.GetBytes(id));
            int n = data.Length;
            body.AddRange(new[] { (byte)((n >> 21) & 0x7F), (byte)((n >> 14) & 0x7F), (byte)((n >> 7) & 0x7F), (byte)(n & 0x7F), (byte)0, (byte)0 });
            body.AddRange(data);
        }
        int size = body.Count;
        var tag = new List<byte> { (byte)'I', (byte)'D', (byte)'3', 4, 0, 0,
                                   (byte)((size >> 21) & 0x7F), (byte)((size >> 14) & 0x7F), (byte)((size >> 7) & 0x7F), (byte)(size & 0x7F) };
        tag.AddRange(body);
        return tag.ToArray();
    }

    static byte[] TextFrame(string s) => new byte[] { 3 }.Concat(Encoding.UTF8.GetBytes(s)).ToArray();

    static void TestId3()
    {
        string rdsJson = "{\"type\":\"song\",\"id\":\"56145\",\"traccia\":\"Buonanotte Anche Stanotte\",\"artista\":\"Tananai\",\"cover\":\"https://web.rds.it/m/l56145?radio_id\\u003d1\"}";
        var priv = Id3Tag(("PRIV", Encoding.ASCII.GetBytes("com.apple.streaming.transportStreamTimestamp\0\0\0\0\0Â\u0091ÚÎ")));
        var info = Id3Tag(("EXTR", new byte[] { 0, 0, 3, (byte)'{', (byte)'}' }), ("SERV", Encoding.ASCII.GetBytes("\0\0\u0003primary")),
                          ("JSI3", new byte[] { 0, 0, 3 }.Concat(Encoding.UTF8.GetBytes(rdsJson)).ToArray()));
        var adts = AdtsFrames(3);
        var segment = priv.Concat(info).Concat(adts).ToArray();
        Eq(Id3.TagLength(segment, 0, segment.Length), priv.Length);
        Eq(Id3.LeadingTagsLength(segment, segment.Length), priv.Length + info.Length);
        Eq(Id3.StreamTitle(segment, priv.Length, segment.Length - priv.Length), "Tananai - Buonanotte Anche Stanotte");
        Eq(Id3.StreamTitle(segment, 0, segment.Length), null);   // solo il timestamp
        var song = TrackInfo.StationSongFromData(Encoding.UTF8.GetBytes("owner\0" + rdsJson));
        Check(song != null);
        Eq(song.Value.cover, "https://web.rds.it/m/l56145?radio_id=1");
        Check(TrackInfo.StationSongFromData(Encoding.UTF8.GetBytes("{\"type\":\"spot\",\"traccia\":\"x\"}")) == null);

        var tags = Id3Tag(("TIT2", TextFrame("So What")), ("TPE1", TextFrame("Miles Davis")));
        Eq(Id3.StreamTitle(tags, 0, tags.Length), "Miles Davis - So What");
        var utf16 = Id3Tag(("TIT2", new byte[] { 1 }.Concat(Encoding.Unicode.GetPreamble()).Concat(Encoding.Unicode.GetBytes("Città")).ToArray()));
        Eq(Id3.StreamTitle(utf16, 0, utf16.Length), "Città");
        Eq(Id3.TagLength(new byte[] { 0xFF, 0xF1, 0, 0, 0, 0, 0, 0, 0, 0 }, 0, 10), 0);
    }

    /// Pacchetti TS: PAT → PMT (audio AAC su 0x101, ID3 su 0x102) → PES audio e ID3
    static byte[] TsStream(byte[] audio, byte[] id3, int audioType = 0x0F)
    {
        var packets = new List<byte>();
        void Packet(int pid, bool start, byte[] payload, int offset, int count)
        {
            var p = new byte[188];
            p[0] = 0x47; p[1] = (byte)((start ? 0x40 : 0) | (pid >> 8)); p[2] = (byte)pid;
            int room = 184;
            if (count < room)
            {
                // adaptation field di riempimento
                int stuffing = room - count;
                p[3] = 0x30;
                p[4] = (byte)(stuffing - 1);
                if (stuffing > 1) { p[5] = 0; for (int k = 6; k < 4 + stuffing; k++) p[k] = 0xFF; }
                Buffer.BlockCopy(payload, offset, p, 4 + stuffing, count);
            }
            else
            {
                p[3] = 0x10;
                Buffer.BlockCopy(payload, offset, p, 4, 184);
            }
            packets.AddRange(p);
        }
        void Section(int pid, byte[] section) => Packet(pid, true, new byte[] { 0 }.Concat(section).ToArray(), 0, section.Length + 1);
        Section(0, new byte[] { 0x00, 0xB0, 0x0D, 0x00, 0x01, 0xC1, 0x00, 0x00, 0x00, 0x01, 0xE1, 0x00, 0, 0, 0, 0 });
        Section(0x100, new byte[] { 0x02, 0xB0, 0x17, 0x00, 0x01, 0xC1, 0x00, 0x00, 0xE1, 0x01, 0xF0, 0x00,
                                    (byte)audioType, 0xE1, 0x01, 0xF0, 0x00, 0x15, 0xE1, 0x02, 0xF0, 0x00, 0, 0, 0, 0 });
        void Pes(int pid, byte streamId, byte[] data)
        {
            var pes = new byte[] { 0, 0, 1, streamId, 0, 0, 0x80, 0x80, 5, 0x21, 0, 1, 0, 1 }.Concat(data).ToArray();
            for (int k = 0; k < pes.Length; k += 184) Packet(pid, k == 0, pes, k, Math.Min(184, pes.Length - k));
        }
        Pes(0x102, 0xBD, id3);
        Pes(0x101, 0xC0, audio);
        return packets.ToArray();
    }

    static void TestTs()
    {
        var audio = AdtsFrames(10);
        var id3 = Id3Tag(("TIT2", TextFrame("Azzurro")), ("TPE1", TextFrame("Adriano Celentano")));
        var ts = TsStream(audio, id3);
        foreach (int step in new[] { ts.Length, 100, 7 })
        {
            var demux = new TsDemuxer();
            var got = new List<byte>();
            var titles = new List<string>();
            demux.AudioData += (b, o, n) => { for (int k = 0; k < n; k++) got.Add(b[o + k]); };
            demux.Title += t => titles.Add(t);
            for (int i = 0; i < ts.Length; i += step) demux.Feed(ts, i, Math.Min(step, ts.Length - i));
            demux.Flush();
            Eq(demux.Audio, AudioKind.Aac);
            Check(got.SequenceEqual(audio), $"audio estratto a blocchi di {step}");
            EqList(titles, new[] { "Adriano Celentano - Azzurro" });
        }
        var mp3 = new TsDemuxer();
        mp3.Feed(TsStream(Mp3Frames(2), new byte[0], 0x03), 0, TsStream(Mp3Frames(2), new byte[0], 0x03).Length);
        Eq(mp3.Audio, AudioKind.Mp3);
    }

    static void TestOnAir()
    {
        // Radio Italia: brano dal servizio del sito, programma se non c'è il brano
        Check(OnAir.IsRadioItalia("https://radioitaliasmi.akamaized.net/hls/live/2093120/RISMI/master.m3u8"));
        Check(!OnAir.IsRadioItalia("https://str01.fluidstream.net/anni60.mp3"));
        var ri = OnAir.SongFromRadioItaliaJson(@"{""__typename"":""OnAirInfo"",""program"":""Paoletta"",""title"":""ESTATE"",""artist"":""Negramaro"",""image"":""https://x/a.jpg""}");
        Eq(ri.Value.title, "Estate");
        Eq(ri.Value.artist, "Negramaro");
        var rp = OnAir.SongFromRadioItaliaJson(@"{""program"":""Radio Italia News"",""title"":"""",""artist"":""""}");
        Eq(rp.Value.title, "Radio Italia News");
        Eq(rp.Value.artist, "");
        Check(OnAir.SongFromRadioItaliaJson(@"{""title"":"""",""artist"":""""}") == null);
        Check(OnAir.SongFromRadioItaliaJson("<html>") == null);
        Eq(OnAir.Sentence("MADE IN ITALY"), "Made in italy");
        Eq(OnAir.Sentence("Sere nere"), "Sere nere");
        Eq(OnAir.Sentence("'O SOLE MIO"), "'O sole mio");
        Eq(OnAir.Sentence("2024"), "2024");
        // Rai: canale dall'indirizzo, programma dal palinsesto del giorno di RaiPlay Sound
        Eq(OnAir.RaiChannel("https://icestreaming.rai.it/2.mp3"), "rai-radio-2");
        Eq(OnAir.RaiChannel("http://icestreaming.rai.it/6.mp3"), "rai-isoradio");
        Eq(OnAir.RaiChannel("https://mediapolis.rai.it/relinker/relinkerServlet.htm?cont=162841&output=16"), "rai-radio-3");
        Eq(OnAir.RaiChannel("https://icestreaming.rai.it/9.mp3"), null);
        Eq(OnAir.RaiChannel("http://icecast.unitedradio.it/Radio105.mp3"), null);
        Eq(OnAir.RaiScheduleUrl("rai-radio-2", new DateTime(2026, 12, 3, 23, 30, 0, DateTimeKind.Utc)),
           "https://www.raiplaysound.it/palinsesto/app/rai-radio-2/04-12-2026.json");   // già venerdì in Italia
        Eq(OnAir.RaiScheduleUrl("rai-radio-1", new DateTime(2026, 7, 10, 21, 59, 0, DateTimeKind.Utc)),
           "https://www.raiplaysound.it/palinsesto/app/rai-radio-1/10-07-2026.json");   // ora legale: 23:59
        string rai = @"{""events"":[
            {""title"":""Radio2 un'altra Notte"",""name"":""RADIO2 UN'ALTRA NOTTE"",""start_date"":""2026-12-03T23:00:00+0000"",""end_date"":""2026-12-04T01:00:00+0000""},
            {""title"":"""",""name"":""Caterpillar AM"",""start_date"":""2026-12-04T05:00:00+0000"",""end_date"":""2026-12-04T06:30:00+0000""}]}";
        Eq(OnAir.ProgramFromRaiJson(rai, new DateTime(2026, 12, 4, 0, 30, 0, DateTimeKind.Utc)), "Radio2 un'altra Notte");
        Eq(OnAir.ProgramFromRaiJson(rai, new DateTime(2026, 12, 4, 5, 0, 0, DateTimeKind.Utc)), "Caterpillar AM");
        Eq(OnAir.ProgramFromRaiJson(rai, new DateTime(2026, 12, 4, 6, 30, 0, DateTimeKind.Utc)), null);   // finito
        Eq(OnAir.ProgramFromRaiJson("nulla", DateTime.UtcNow), null);
        string rai2 = @"{""events"":[{""title"":""Wikiradio"",""image"":""/dl/img/b.jpg"",""images"":{""square"":""/dl/img/a-2048x2048.jpg""},
            ""start_date"":""2026-12-04T05:00:00+0000"",""end_date"":""2026-12-04T06:00:00+0000""}]}";
        Eq(OnAir.ProgramInfoFromRaiJson(rai2, new DateTime(2026, 12, 4, 5, 30, 0, DateTimeKind.Utc), out string rcover), "Wikiradio");
        Eq(rcover, "https://www.raiplaysound.it/resizegd/600x-/dl/img/a-2048x2048.jpg");
        OnAir.ProgramInfoFromRaiJson(rai, new DateTime(2026, 12, 4, 0, 30, 0, DateTimeKind.Utc), out string nocover);
        Eq(nocover, null);
        Eq(OnAir.ProgramInfoFromRaiJson(rai, new DateTime(2026, 12, 4, 0, 30, 0, DateTimeKind.Utc), out _, out string rnext, out DateTime rnextStart), "Radio2 un'altra Notte");
        Eq(rnext, "Caterpillar AM");
        Eq(rnextStart, new DateTime(2026, 12, 4, 5, 0, 0, DateTimeKind.Utc));
        OnAir.ProgramInfoFromRaiJson(rai, new DateTime(2026, 12, 4, 5, 30, 0, DateTimeKind.Utc), out _, out string nonext, out _);
        Eq(nonext, null);   // l'ultimo del giorno

        // a seguire, dal palinsesto
        var sched = new List<Show>
        {
            new Show { Name = "Effetto giorno", Days = Alarm.Weekdays, Slots = "13:00-13:45" },
            new Show { Name = "La Zanzara", Days = Alarm.Weekdays, Slots = "18:30-21:00" },
            new Show { Name = "Sabato", Days = Alarm.DayBit(new DateTime(2026, 12, 5)), Slots = "6:00-9:00" },
        };
        var thu = new DateTime(2026, 12, 3, 13, 10, 0);   // giovedì
        Eq(Shows.Next(sched, thu, out DateTime st1).Name, "La Zanzara");
        Eq(st1, new DateTime(2026, 12, 3, 18, 30, 0));
        Eq(Shows.DescribeNext("La Zanzara", st1, thu), "A seguire alle 18:30: La Zanzara");
        var friNight = new DateTime(2026, 12, 4, 22, 0, 0);
        Eq(Shows.Next(sched, friNight, out DateTime st2).Name, "Sabato");
        Eq(Shows.DescribeNext("Sabato", st2, friNight), "Domani alle 6:00: Sabato");
        Check(Shows.Next(sched, new DateTime(2026, 12, 5, 10, 0, 0), out _) == null);   // sabato: niente nelle 24 ore

        // programmi seguiti
        var zanzara = new Show { Name = "La Zanzara", Station = "Radio 24", BuiltIn = true, Days = Alarm.Weekdays, Slots = "18:30-21:00" };
        var melog = new Show { Name = "Melog", Group = "Radio italiane", Station = "Radio 24", Days = Alarm.Weekdays, Slots = "12:15-13:00, 23:10-24:00" };
        Eq(Shows.FollowKey(zanzara), "\tRadio 24\tLa Zanzara");
        Eq(Shows.FollowKey(melog), "Radio italiane\tRadio 24\tMelog");
        Eq(Shows.FollowLabel(Shows.FollowKey(zanzara)), "La Zanzara (Radio 24)");
        var today = Shows.Today(new[] { zanzara, melog }, new DateTime(2026, 12, 3));
        Eq(string.Join(",", today.Select(x => x.minute + " " + x.show.Name)), "735 Melog,1110 La Zanzara,1390 Melog");
        Eq(Shows.Today(new[] { zanzara }, new DateTime(2026, 12, 5)).Count, 0);   // sabato
        var followed = new HashSet<string> { Shows.FollowKey(zanzara) };
        var both = new[] { zanzara, melog };
        Eq(Shows.DueAlerts(both, followed, new DateTime(2026, 12, 3, 18, 20, 0), 5).Count, 0);
        var due = Shows.DueAlerts(both, followed, new DateTime(2026, 12, 3, 18, 25, 0), 5);
        Eq(due.Count, 1);
        Eq(due[0].start, new DateTime(2026, 12, 3, 18, 30, 0));
        Eq(Shows.DueAlerts(both, followed, new DateTime(2026, 12, 3, 18, 30, 30), 0).Count, 1);   // all'inizio
        Eq(Shows.DueAlerts(both, followed, new DateTime(2026, 12, 3, 18, 32, 0), 0).Count, 0);    // troppo tardi
        Eq(Shows.DescribeAlert("Radio 24", new DateTime(2026, 12, 3, 18, 30, 0), new DateTime(2026, 12, 3, 18, 25, 0)), "Tra 5 minuti su Radio 24");
        Eq(Shows.DescribeAlert("Radio 24", new DateTime(2026, 12, 3, 18, 30, 0), new DateTime(2026, 12, 3, 18, 30, 20)), "Ora su Radio 24");
        var rip = OnAir.SongFromRadioItaliaJson(@"{""program"":""Classifica"",""image"":""https://b/c.jpg""}", out string ricover);
        Eq(rip.Value.title, "Classifica");
        Eq(ricover, "https://b/c.jpg");
        OnAir.SongFromRadioItaliaJson(@"{""program"":""P"",""title"":""ESTATE"",""artist"":""Negramaro"",""image"":""https://b/artista.jpg""}", out string songcover);
        Eq(songcover, null);   // con il brano: la copertina la cerca RadioTray, non la foto dell'artista
        Check(OnAir.ServiceUrl("https://4c4b867c89244861ac216426883d1ad0.msvdn.net/radiodeejay/radiodeejay/play1.m3u8").Contains("deejay.it"));
        Check(OnAir.ServiceUrl("https://4c4b867c89244861ac216426883d1ad0.msvdn.net/radiocapital/radiocapital/master_ma.m3u8").Contains("capital.it"));
        Check(OnAir.ServiceUrl("https://x.msvdn.net/radiom2o/radiom2o/master_ma.m3u8").Contains("m2o.it"));
        Eq(OnAir.ServiceUrl("http://icecast.unitedradio.it/Radio105.mp3"), null);

        var s = OnAir.SongFromGediJson("{\"title\":\"Stop the Wedding! ASHE\",\"author\":\"Deejay Chiama Italia\",\"image\":\"https:\\/\\/www.deejay.it\\/c\\/ASHE_-_Stop_The_Wedding!__AI_1b.jpg\"}");
        Eq(s.Value.title, "Stop the Wedding!");
        Eq(s.Value.artist, "ASHE");
        s = OnAir.SongFromGediJson("{\"title\":\"Sere Nere TIZIANO FERRO\"}");
        Eq(s.Value.artist, "TIZIANO FERRO");
        s = OnAir.SongFromGediJson("{\"title\":\"VIVA LA VIDA\",\"image\":\"https://x/COLDPLAY_-_Viva_La_Vida__AI_x.jpg\"}");
        Eq(s.Value.title, "VIVA LA VIDA");
        Eq(s.Value.artist, "COLDPLAY");
        s = OnAir.SongFromGediJson("{\"title\":\"Deejay Chiama Italia\"}");
        Eq(s.Value.title, "Deejay Chiama Italia");
        Eq(s.Value.artist, "");
        Check(OnAir.SongFromGediJson("{\"title\":\"\"}") == null);
        Check(OnAir.SongFromGediJson("<html>") == null);
    }


    static void TestFavorites()
    {
        var day = new DateTime(2026, 11, 23, 9, 30, 0, DateTimeKind.Utc);
        var f = FavoriteTracks.Parse("[{\"title\":\"So What\",\"artist\":\"Miles Davis\",\"station\":\"Jazz24\",\"added\":\"2026-01-02T10:00:00Z\"}," +
                                     "{\"title\":\"\",\"artist\":\"Solo Artista\",\"station\":\"X\",\"added\":\"2026-01-03T10:00:00Z\"}," +
                                     "{\"title\":\"\",\"artist\":\"\"},{\"title\":\"Città\",\"artist\":\"Battiato\",\"station\":\"Rai Radio 1\",\"added\":\"bad\"}]", out string error);
        Check(f != null && error == null);
        Eq(f.Tracks.Count, 3);
        Eq(f.Tracks[1].Title, "Solo Artista");
        Eq(f.Tracks[1].Artist, "");
        Eq(f.Tracks[0].Added, new DateTime(2026, 1, 2, 10, 0, 0, DateTimeKind.Utc));
        Eq(f.Tracks[2].Added.Year, 1970);
        Eq(f.Tracks[0].DisplayText, "So What – Miles Davis");
        Eq(f.Tracks[0].SearchText, "Miles Davis So What");

        f.Add("so what", "MILES DAVIS", "Altra", day, out bool present);
        Check(present);
        Eq(f.Tracks.Count, 3);
        f.Add("Azzurro", "Adriano Celentano", "Radio 105", day, out present);
        Check(!present);
        Eq(f.Tracks.Count, 4);

        EqList(f.Matching("davis", null).Select(t => t.Title), new[] { "So What" });
        EqList(f.Matching("citta battiato", null).Select(t => t.Title), new[] { "Città" });   // accenti e ordine ignorati
        EqList(f.Matching("", "Radio 105").Select(t => t.Title), new[] { "Azzurro" });
        EqList(f.Stations(), new[] { "Jazz24", "Radio 105", "Rai Radio 1", "X" });

        // andata e ritorno nel formato del Mac
        string json = f.ToJson();
        Check(json.Contains("\"added\": \"2026-11-23T09:30:00Z\""));
        Check(!json.Contains("\\/"));
        var back = FavoriteTracks.Parse(json, out _);
        Eq(back.Tracks.Count, 4);
        Eq(back.Tracks[3].Station, "Radio 105");

        string csv = FavoriteTracks.Csv(new[] { new FavoriteTrack { Title = "A \"b\"", Artist = "C;D", Station = "S", Added = day } });
        Check(csv.StartsWith("﻿Titolo;Artista;Stazione;Aggiunto il\r\n"));
        Check(csv.Contains("\"A \"\"b\"\"\";\"C;D\";\"S\";"));

        Eq(FavoriteTracks.SearchUrl(new FavoriteTrack { Title = "Sere Nere", Artist = "Tiziano Ferro & Co/x" }, TrackSearchSite.YouTube),
           "https://www.youtube.com/results?search_query=Tiziano%20Ferro%20%26%20Co%2Fx%20Sere%20Nere");
        Check(FavoriteTracks.SearchUrl(new FavoriteTrack { Title = "Città" }, TrackSearchSite.Spotify).EndsWith("Citt%C3%A0"));

        // cronologia
        var h = new FavoriteTracks();
        Check(h.Record("A", "x", "S", day, 3));
        Check(!h.Record("A", "x", "S", day, 3));   // già l'ultimo
        Check(h.Record("B", "", "S", day, 3));
        Check(h.Record("C", "", "S", day, 3));
        Check(h.Record("A", "X", "T", day, 3));    // spostato in fondo
        EqList(h.Tracks.Select(t => t.Title), new[] { "B", "C", "A" });
        Check(h.Record("D", "", "S", day, 3));
        EqList(h.Tracks.Select(t => t.Title), new[] { "C", "A", "D" });
        Check(!h.Record("", "", "S", day, 3));

        Check(FavoriteTracks.Parse("{}", out error) == null && error != null);
        Eq(FavoriteTracks.Parse("", out _).Tracks.Count, 0);

        var other = FavoriteTracks.Parse("[{\"title\":\"So What\",\"artist\":\"Miles Davis\",\"added\":\"2025-01-01T00:00:00Z\"},{\"title\":\"Nuovo\",\"added\":\"2025-06-01T00:00:00Z\"}]", out _);
        Eq(back.Merge(other), 1);
        EqList(back.Tracks.Select(t => t.Title), new[] { "Città", "Nuovo", "So What", "Solo Artista", "Azzurro" });   // in ordine di data (Città senza data)
    }

    static void TestRadioBrowser()
    {
        string json = "[{\"name\":\"Radio 105\",\"url\":\"http://x/105.pls\",\"url_resolved\":\"http://icecast.unitedradio.it/Radio105.mp3\",\"countrycode\":\"it\",\"codec\":\"MP3\",\"bitrate\":128,\"tags\":\"pop,hits\",\"votes\":10,\"hls\":0}," +
                      "{\"name\":\"Radio 105\",\"url\":\"http://icecast.unitedradio.it/Radio105.mp3\",\"codec\":\"MP3\"}," +
                      "{\"name\":\"Ogg Radio\",\"url_resolved\":\"https://o/x.ogg\",\"codec\":\"OGG\",\"bitrate\":0}," +
                      "{\"name\":\"Deejay\",\"url_resolved\":\"https://a/b.m3u8\",\"codec\":\"UNKNOWN\",\"hls\":1}," +
                      "{\"name\":\"MMS\",\"url_resolved\":\"mms://x\"},{\"name\":\"\",\"url_resolved\":\"http://y\"}]";
        var list = RadioBrowser.StationsFromJson(json);
        Eq(list.Count, 3);
        Eq(list[0].Url, "http://icecast.unitedradio.it/Radio105.mp3");
        Eq(list[0].Country, "IT");
        Eq(list[0].Tags, "pop, hits");
        Eq(list[0].FormatDescription, "MP3 128 kbps");
        Eq(list[1].Name, "Deejay");
        Eq(list[1].FormatDescription, "HLS");
        Eq(list[2].Name, "Ogg Radio");   // non riproducibile: in fondo
        Check(!list[2].Playable);
        Check(RadioBrowser.StationsFromJson("<html>") == null);

        Eq(RadioBrowser.SearchUrl("de1.api.radio-browser.info", RadioBrowser.Mode.Name, "rock & roll", "IT"),
           "https://de1.api.radio-browser.info/json/stations/search?name=rock%20%26%20roll&hidebroken=true&order=clickcount&reverse=true&limit=100&countrycode=IT");
        Check(RadioBrowser.SearchUrl("x", RadioBrowser.Mode.Tag, "Jazz", null).Contains("tag=jazz&"));
        Check(!RadioBrowser.SearchUrl("x", RadioBrowser.Mode.Top, "", "").Contains("countrycode"));

        EqList(RadioBrowser.AlternativeNames("Radio Monte Carlo Hits"), new[] { "RMC Hits", "Monte Carlo Hits", "RMCH", "RMC Hits" }.Distinct().ToArray());
        Check(RadioBrowser.AlternativeNames("Radio Dimensione Suono").Contains("RDS"));
        Check(RadioBrowser.AlternativeNames("Radio Subasio").Contains("Subasio"));
        Check(RadioBrowser.AlternativeNames("Radio Freccia").Contains("Radiofreccia"));
        Check(RadioBrowser.AlternativeNames("Radiofreccia").Contains("Radio freccia"));
        Check(!RadioBrowser.AlternativeNames("Jazz").Any());
    }

    static void TestBackup()
    {
        string mac = "{\"app\":\"1.16.0\",\"format\":\"radiotray-mac-backup\",\"version\":1,\"created\":\"2026-11-20T08:00:00Z\"," +
                     "\"bookmarks\":[{\"group\":\"Jazz\",\"stations\":[{\"name\":\"Swiss Jazz\",\"url\":\"http://stream.srg-ssr.ch/m/rsj/mp3_128\",\"mirrors\":[\"http://m2/x\"]}]}]," +
                     "\"favorites\":[{\"title\":\"So What\",\"artist\":\"Miles Davis\",\"station\":\"Swiss Jazz\",\"added\":\"2026-11-01T10:00:00Z\"}]," +
                     "\"history\":[],\"settings\":{\"volume-level\":65,\"notifications\":false,\"swapped-title-artist-stations\":[\"Radio italiane\\nRadio 105\"]}}";
        var b = Backup.Parse(mac, out string error);
        Check(b != null, error);
        Eq(b.StationCount, 1);
        Eq(b.Favorites.Tracks.Count, 1);
        Eq(b.History.Tracks.Count, 0);
        Eq(b.SettingInt(Backup.KeyVolume), 65);
        Eq(b.SettingBool(Backup.KeyNotifications), false);
        EqList(b.SettingStrings(Backup.KeySwapped), new[] { "Radio italiane\nRadio 105" });
        Eq(b.AppVersion, "1.16.0");
        Eq(b.Created, new DateTime(2026, 11, 20, 8, 0, 0, DateTimeKind.Utc));

        var again = Backup.Parse(b.ToJson(), out error);
        Check(again != null, error);
        Eq(again.StationCount, 1);
        Eq(again.Favorites.Tracks[0].Artist, "Miles Davis");

        Check(Backup.Parse("{\"format\":\"altro\"}", out error) == null && error.Contains("non è un backup"));
        Check(Backup.Parse("{\"format\":\"radiotray-mac-backup\",\"version\":2}", out error) == null && error.Contains("più recente"));
        Check(Backup.Parse("{\"format\":\"radiotray-mac-backup\",\"favorites\":{}}", out error) == null && error.Contains("favorites"));
        Check(Backup.Parse("[1]", out _) == null);
    }

    static void TestBookmarksDocument()
    {
        string json = "[{\"group\":\"Jazz\",\"image\":\"x.png\",\"extra\":7,\"stations\":[{\"name\":\"A\",\"url\":\"http://a/\",\"mirrors\":[\"http://a2/\"]}]},{\"group\":\"root\",\"stations\":[]}]";
        var doc = BookmarksDocument.Parse(json, out string error);
        Check(doc != null, error);
        var jazz = doc.GroupNamed("Jazz");
        Eq(doc.AddStation(jazz, "Radio 105", "http://icecast.unitedradio.it/Radio105.mp3", out var r105), null);
        Check(doc.AddStation(jazz, "A", "http://b/", out _).Contains("già"));
        Check(doc.AddStation(jazz, "B", "ftp://b/", out _).Contains("http"));
        Check(doc.AddStation(jazz, " ", "http://b/", out _) != null);
        Eq(doc.AddGroup("Notizie", out var news), null);
        Eq(doc.Groups.Last().Name, "root");          // il gruppo root resta in fondo
        Eq(doc.Groups[1].Name, "Notizie");
        Check(doc.AddGroup("jazz", out _) == null);  // nomi diversi per maiuscole: ammessi come in Radiotray-NG
        Check(doc.AddGroup("Jazz", out _).Contains("già"));
        Check(doc.RenameGroup(doc.GroupNamed("root"), "X") != null);
        Eq(doc.RenameStation(r105, "105"), null);
        Eq(doc.MoveStation(r105, -1), null);
        EqList(jazz.Stations.Select(s => s.Name), new[] { "105", "A" });
        doc.SetNotifications(r105, false);
        Eq(doc.MoveStationToGroup(r105, news, out var moved), null);
        Eq(moved.Group.Name, "Notizie");
        Eq(doc.MoveGroup(news, -1), null);
        Eq(doc.Groups[0].Name, "Notizie");

        var b = Bookmarks.Parse(doc.ToJson(), out error);
        Check(b != null, error);
        Check(!b.StationNamed("105", "Notizie").Notifications);
        EqList(b.StationNamed("A", "Jazz").Mirrors, new[] { "http://a2/" });   // i campi sconosciuti restano
        Check(doc.ToJson().Contains("\"extra\": 7"));
        Check(doc.ToJson().Contains("\"image\": \"x.png\""));

        var extra = Bookmarks.Parse("[{\"group\":\"Jazz\",\"stations\":[{\"name\":\"A doppia\",\"url\":\"https://a\"},{\"name\":\"Nuova\",\"url\":\"http://n/\",\"mirrors\":[\"http://n2/\"]}]}," +
                                    "{\"group\":\"Rock\",\"stations\":[{\"name\":\"R\",\"url\":\"http://r/\"}]}]", out _);
        Eq(doc.Merge(extra), 2);   // "https://a" è già "http://a/"
        b = Bookmarks.Parse(doc.ToJson(), out _);
        EqList(b.StationNamed("Nuova", "Jazz").Mirrors, new[] { "http://n2/" });
        Check(b.GroupNamed("Rock") != null);
        Check(BookmarksDocument.Parse("[{", out error) == null && error != null);
        doc.RemoveGroup(doc.GroupNamed("Rock"));
        Check(doc.GroupNamed("Rock") == null);
    }


    static void TestArtwork()
    {
        Eq(Artwork.CoreTitle("Hello (Remastered 2011)"), "Hello");
        Eq(Artwork.CoreTitle("Song [Live] - Edit"), "Song");
        Eq(Artwork.CoreTitle("Blinding Lights feat. X"), "Blinding Lights");
        Eq(Artwork.CoreTitle("(Intro)"), "(Intro)");
        Eq(Artwork.Normalized("Città-Più 2!"), "cittapiu2");
        Eq(Artwork.CacheKey("Hello (Live)", "Adèle"), "adele|hello");
        Eq(Artwork.SearchUrl("Sere Nere (Live)", "Tiziano Ferro"),
           "https://itunes.apple.com/search?term=Tiziano%20Ferro%20Sere%20Nere&media=music&entity=song&limit=10&country=it");

        string json = "{\"results\":[" +
                      "{\"artistName\":\"Altro\",\"trackName\":\"Hello\",\"artworkUrl100\":\"https://x/wrong/100x100bb.jpg\"}," +
                      "{\"artistName\":\"Adele\",\"trackName\":\"Someone Like You\",\"artworkUrl100\":\"https://x/other/100x100bb.jpg\"}," +
                      "{\"artistName\":\"Adele\",\"trackName\":\"Hello (Live)\",\"artworkUrl100\":\"https://x/right/100x100bb.jpg\"}]}";
        Eq(Artwork.ArtworkUrlFromJson(json, "Hello", "Adele"), "https://x/right/600x600bb.jpg");
        Eq(Artwork.ArtworkUrlFromJson(json, "Rolling", "Adele"), "https://x/other/600x600bb.jpg");   // artista giusto, titolo diverso
        Eq(Artwork.ArtworkUrlFromJson(json, "Hello", "Lionel Richie"), null);                         // artista sbagliato: niente
        Eq(Artwork.ArtworkUrlFromJson("{\"results\":[{\"artistName\":\"Mina\",\"trackName\":\"Acqua e sale\",\"artworkUrl100\":\"https://x/m/100x100.jpg\"}]}",
                                      "Acqua e sale", "Mina & Celentano"), "https://x/m/600x600.jpg");
        Eq(Artwork.ArtworkUrlFromJson("<html>", "a", "b"), null);

        EqList(Artwork.FaviconsFromJson("[{\"favicon\":\"https://a/logo.png\"},{\"favicon\":\"https://a/logo.svg\"},{\"favicon\":\"https://www.facebook.com/x\"}," +
                                        "{\"favicon\":\"\"},{\"favicon\":\"https://a/logo.png\"},{\"favicon\":\" http://b/l.jpg \"}]"),
               new[] { "https://a/logo.png", "http://b/l.jpg" });
        Check(Artwork.LogoByUrlQuery("de1", "http://x/a b").EndsWith("byurl?url=http%3A%2F%2Fx%2Fa%20b"));

        // copertine ufficiali
        var tag = Id3Tag(("JSI3", new byte[] { 0, 0, 3 }.Concat(Encoding.UTF8.GetBytes("{\"type\":\"song\",\"traccia\":\"T\",\"artista\":\"A\",\"cover\":\"https://web.rds.it/c.jpg\"}")).ToArray()));
        Eq(Id3.StreamTitleAndCover(tag, 0, tag.Length, out string cover), "A - T");
        Eq(cover, "https://web.rds.it/c.jpg");
        var g = OnAir.SongFromGediJson("{\"title\":\"Sere Nere TIZIANO FERRO\",\"image\":\"https://www.deejay.it/c.jpg\"}", out string gc);
        Eq(g.Value.artist, "TIZIANO FERRO");
        Eq(gc, "https://www.deejay.it/c.jpg");
    }

    static void TestAlarm()
    {
        var monday = new DateTime(2026, 11, 23, 7, 30, 0);   // lunedì
        Eq(Alarm.DayBit(monday), 1);
        Eq(Alarm.DayBit(monday.AddDays(6)), 64);              // domenica
        Check(Alarm.ShouldFire(monday, 450, Alarm.Weekdays, null));
        Check(Alarm.ShouldFire(monday.AddMinutes(10), 450, Alarm.Weekdays, null));
        Check(!Alarm.ShouldFire(monday.AddMinutes(11), 450, Alarm.Weekdays, null));
        Check(!Alarm.ShouldFire(monday.AddMinutes(-1), 450, Alarm.Weekdays, null));
        Check(!Alarm.ShouldFire(monday, 450, Alarm.Weekdays, monday.AddMinutes(-1)));   // già suonata oggi
        Check(Alarm.ShouldFire(monday, 450, Alarm.Weekdays, monday.AddDays(-3)));
        Check(!Alarm.ShouldFire(monday.AddDays(5), 450, Alarm.Weekdays, null));          // sabato
        Eq(Alarm.NextFire(monday, 450, Alarm.Weekdays), monday.AddDays(1));               // già passata: domani
        Eq(Alarm.NextFire(monday.AddMinutes(-5), 450, Alarm.Weekdays), monday);
        Eq(Alarm.NextFire(monday.AddDays(4).AddHours(1), 450, Alarm.Weekdays), monday.AddDays(7));   // venerdì dopo l'ora → lunedì
        Eq(Alarm.NextFire(monday, 450, 0), null);
        Eq(Alarm.DescribeDays(Alarm.Weekdays), "Lu–Ve");
        Eq(Alarm.DescribeDays(Alarm.EveryDay), "Tutti i giorni");
        Eq(Alarm.DescribeDays(0x60), "Sa, Do");
        Eq(Alarm.DescribeDays(1 | 4 | 16), "Lu, Me, Ve");
        Eq(Alarm.DescribeMinutes(450), "07:30");
    }


    static void TestRadioDial()
    {
        Eq(RadioDial.StyleFor("radio"), "radio");
        Eq(RadioDial.StyleFor("radio-dark"), "radio-dark");
        Check(RadioDial.StyleFor("auto") == null && RadioDial.StyleFor(null) == null && RadioDial.StyleFor("radio-x") == null);
        Eq(MonthSkin.For("radio", new DateTime(2026, 12, 2)), null);
        foreach (bool dark in new[] { false, true })
        {
            var c = RadioDial.Colors(dark);
            Check(MonthSkin.Contrast(c["ink"], c["glass"]) >= 7, "radio: testo");
            Check(MonthSkin.Contrast(c["soft"], c["glass"]) >= 4.5, "radio: righe secondarie");
            Check(MonthSkin.Contrast(c["needle"], c["glass"]) >= 3, "radio: lancetta");
            Check(MonthSkin.Contrast(c["key"], c["knob2"]) >= 4.5, "radio: tasti");
            Check(MonthSkin.Contrast(c["badge"], c["wood2"]) >= 4.5, "radio: nome sul legno");
        }
        Eq(RadioDial.ShortName("Radio 105"), "Radio 105");
        Eq(RadioDial.ShortName("Radio Monte Carlo"), "Monte Carlo");
        Eq(RadioDial.ShortName("RDS 100% Grandi Successi"), "RDS 100%");
        Eq(RadioDial.ShortName("Supercalifragilistic"), "Supercalifrag…");
        Eq(RadioDial.ShortName(""), "");
        Eq(RadioDial.Range(5, 4, 13), (0, 5));
        Eq(RadioDial.Range(40, 20, 13), (14, 13));
        Eq(RadioDial.Range(40, 1, 13), (0, 13));
        Eq(RadioDial.Range(40, 39, 13), (27, 13));
        Eq(RadioDial.Range(40, -1, 13), (0, 13));
        Eq(RadioDial.Range(0, -1, 13), (0, 0));
        // la riga del programma: prima perde l'orario, poi i nomi, mai i minuti che mancano
        const string line = "con Carlo Genta e Pierluigi Pardo · 17:05–19:00 · mancano 2 min";
        Eq(RadioDial.FitLine(line, s => s.Length <= 80), line);
        Eq(RadioDial.FitLine(line, s => s.Length <= 55), "con Carlo Genta e Pierluigi Pardo · mancano 2 min");
        Eq(RadioDial.FitLine(line, s => s.Length <= 32), "con Carlo Genta… · mancano 2 min");
        Eq(RadioDial.FitLine(line, s => s.Length <= 14), "mancano 2 min");
        Eq(RadioDial.FitLine("Un artista dal nome molto lungo", s => s.Length <= 10), "Un artista dal nome molto lungo");
        Eq(RadioDial.FitLine(null, s => true), "");
        // la riga della stazione perde solo la qualità audio, e solo se non ci sta
        const string small = "FM 103.5 · A seguire alle 20:00: GR · Giornale Radio";
        Eq(RadioDial.FitStation(small + " · AAC 48 kbps", s => true), small + " · AAC 48 kbps");
        foreach (string q in new[] { " · AAC 48 kbps", " · AAC · 48 kbps", " · 48 kbps", " · HE-AAC · 48 kbps", " · AAC+ 48 kbps" })
            Eq(RadioDial.FitStation(small + q, s => false), small);
        Eq(RadioDial.FitStation(small, s => false), small);
        // un nome che tocca appena la lancetta si scosta di qualche punto, se c'è posto
        Eq(RadioDial.Nudge(100, 25, 128, 20), -2.0);
        Eq(RadioDial.Nudge(156, 27, 128, 20), 4.0);
        Eq(RadioDial.Nudge(156, 27, 128, 3), 0.0);
        Eq(RadioDial.Nudge(156, 60, 128, 99), 0.0);
        Eq(RadioDial.Nudge(128, 25, 128, 99), 0.0);
        Eq(RadioDial.Nudge(200, 25, 128, 99), 0.0);
    }

    static void TestMonthSkins()
    {
        Eq(MonthSkin.All.Length, 12);
        for (int i = 0; i < 12; i++)
        {
            var k = MonthSkin.All[i];
            Eq(k.Month, i + 1);
            // testi leggibili: almeno 4,5:1 (anche le righe secondarie e il testo dei pulsanti)
            Check(MonthSkin.Contrast(k.Text, k.Background) >= 4.5, $"{k.Name}: testo");
            Check(MonthSkin.Contrast(k.Muted, k.Background) >= 4.5, $"{k.Name}: righe secondarie");
            Check(MonthSkin.Contrast(k.AccentText, k.Accent) >= 4.5, $"{k.Name}: pulsante principale");
            Check(MonthSkin.Contrast(k.ButtonText, k.Button) >= 4.5, $"{k.Name}: pulsanti");
            Check(MonthSkin.Contrast(k.Star, k.Button) >= 3.0, $"{k.Name}: stella");
        }
        Eq(MonthSkin.For("auto", new DateTime(2026, 12, 2)).Name, "Dicembre");
        Eq(MonthSkin.For(null, new DateTime(2027, 1, 31)).Name, "Gennaio");
        Eq(MonthSkin.For("classic", new DateTime(2026, 12, 2)), null);
        Eq(MonthSkin.For("4", new DateTime(2026, 12, 2)).Name, "Aprile");
        Eq(MonthSkin.For("13", new DateTime(2026, 7, 2)).Name, "Luglio");   // valore sbagliato: quella del mese
        Check(MonthSkin.All[11].Dark && !MonthSkin.All[0].Dark);
        Eq(Math.Round(MonthSkin.Contrast("#000000", "#FFFFFF"), 1), 21.0);
    }


    static void TestStationTools()
    {
        var groups = new[] { "Radio italiane", "Rai", "Jazz e lounge", "Classica", "root" };
        Eq(RadioBrowser.SuggestGroup("Rai Radio 3", "public radio,culture", "IT", groups), "Rai");
        Eq(RadioBrowser.SuggestGroup("Radio Swiss Jazz", "jazz,smooth jazz", "CH", groups), "Jazz e lounge");
        Eq(RadioBrowser.SuggestGroup("Venice Classic Radio", "classical,opera", "IT", groups), "Classica");
        Eq(RadioBrowser.SuggestGroup("Radio Kiss Kiss", "pop,hits", "IT", groups), "Radio italiane");
        Check(RadioBrowser.SuggestGroup("BBC Radio 4", "news,talk", "GB", groups) == null);
        Eq(RadioBrowser.SuggestGroup("BBC Radio 4", "news,talk", "GB", new[] { "Notizie", "Musica" }), "Notizie");
        Eq(RadioBrowser.SuggestGroup("Radio 80", "80s,pop", "IT", new[] { "Anni 80", "Rock" }), "Anni 80");
        Check(RadioBrowser.SuggestGroup("Rock FM", "classic rock", "ES", new[] { "Classica" }) == null);
        Eq(RadioBrowser.SuggestGroup("Virgin Radio", "rock,classic rock", "IT", new[] { "Classica", "Rock" }), "Rock");
        Check(RadioBrowser.SuggestGroup("X", "", "", new[] { "root" }) == null);

        var found = new List<FoundStation> { new FoundStation { Bitrate = 64 }, new FoundStation { Bitrate = 128 }, new FoundStation { Bitrate = 0 } };
        Eq(RadioBrowser.WithMinimumBitrate(found, 128).Count, 2);
        Eq(RadioBrowser.WithMinimumBitrate(found, 0).Count, 3);

        var st = new[] { new KeyValuePair<string, string>("Radio 24", "https://a/r24.mp3"), new KeyValuePair<string, string>("Rai\nRadio 3", "http://b/3") };
        Eq(PlaylistParser.ToM3u(st), "#EXTM3U\r\n#EXTINF:-1,Radio 24\r\nhttps://a/r24.mp3\r\n#EXTINF:-1,Rai Radio 3\r\nhttp://b/3\r\n");
        string pls = PlaylistParser.ToPls(st);
        Check(pls.StartsWith("[playlist]\r\nFile1=https://a/r24.mp3\r\nTitle1=Radio 24\r\nLength1=-1\r\n"));
        Check(pls.EndsWith("NumberOfEntries=2\r\nVersion=2\r\n"));
        // si rileggono con il lettore di playlist
        Eq(string.Join(" ", PlaylistParser.UrlsFromData(Encoding.UTF8.GetBytes(pls), "audio/x-scpls", null, out _)), "https://a/r24.mp3 http://b/3");
        Eq(string.Join(" ", PlaylistParser.UrlsFromData(Encoding.UTF8.GetBytes(PlaylistParser.ToM3u(st)), "audio/x-mpegurl", null, out _)), "https://a/r24.mp3 http://b/3");
    }

    static void TestUpdateCheck()
    {
        string json = "{\"tag_name\":\"v1.19.0\",\"html_url\":\"https://github.com/paselsoft/radiotray-mac/releases/tag/v1.19.0\",\"draft\":false,\"prerelease\":false," +
                      "\"assets\":[{\"name\":\"RadioTray-1.19.0.dmg\",\"browser_download_url\":\"https://github.com/x/RadioTray-1.19.0.dmg\"}," +
                      "{\"name\":\"RadioTray-Windows-0.5.0.zip\",\"browser_download_url\":\"https://github.com/x/RadioTray-Windows-0.5.0.zip\"}]}";
        var r = UpdateCheck.Parse(json);
        Check(r != null);
        Eq(r.WindowsVersion, "0.5.0");
        Eq(r.Tag, "v1.19.0");
        Eq(r.DownloadUrl, "https://github.com/x/RadioTray-Windows-0.5.0.zip");
        Check(UpdateCheck.Parse(json.Replace("RadioTray-Windows-0.5.0.zip\",", "Altro.zip\",")) == null);   // niente .zip per Windows
        Check(UpdateCheck.Parse(json.Replace("\"prerelease\":false", "\"prerelease\":true")) == null);
        Check(UpdateCheck.Parse("<html>") == null);
        Check(UpdateCheck.Parse(json.Replace("https://github.com/x/RadioTray-Windows", "http://github.com/x/RadioTray-Windows")) == null);
        Eq(r.Size, 0L);
        Check(r.Sha256 == null);

        // dimensione e impronta del pacchetto
        byte[] pkg = System.Text.Encoding.ASCII.GetBytes("abc");
        string hex = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        Eq(UpdateCheck.Sha256Hex(pkg), hex);
        var r2 = UpdateCheck.Parse(json.Replace("\"name\":\"RadioTray-Windows-0.5.0.zip\"",
            "\"name\":\"RadioTray-Windows-0.5.0.zip\",\"size\":3,\"digest\":\"sha256:" + hex.ToUpperInvariant() + "\""));
        Eq(r2.Size, 3L);
        Eq(r2.Sha256, hex);
        Check(UpdateCheck.Verify(pkg, r2) == null);
        Check(UpdateCheck.Verify(System.Text.Encoding.ASCII.GetBytes("abd"), r2) != null);
        Check(UpdateCheck.Verify(System.Text.Encoding.ASCII.GetBytes("abcd"), r2) != null);
        Check(UpdateCheck.Verify(pkg, r) != null);           // senza impronta non si installa
        Check(UpdateCheck.Verify(new byte[0], r2) != null);
        Check(UpdateCheck.ParseDigest("sha1:abc") == null);
        Check(UpdateCheck.ParseDigest("sha256:xyz") == null);

        // file dello .zip → cartella del programma
        Eq(UpdateCheck.PackagePath("RadioTray/RadioTray.exe"), "RadioTray.exe");
        Eq(UpdateCheck.PackagePath("RadioTray\\NAudio.Core.dll"), "NAudio.Core.dll");
        Eq(UpdateCheck.PackagePath("RadioTray.exe"), "RadioTray.exe");
        Eq(UpdateCheck.PackagePath("RadioTray/sub/x.txt"), "sub/x.txt");
        Check(UpdateCheck.PackagePath("RadioTray/") == null);
        Check(UpdateCheck.PackagePath("RadioTray/../evil.exe") == null);
        Check(UpdateCheck.PackagePath("/etc/x") == null);
        Check(UpdateCheck.PackagePath("C:/x.exe") == null);

        Check(UpdateCheck.IsNewer("0.6.0", "0.5.0"));
        Check(UpdateCheck.IsNewer("0.10.0", "0.9.2"));
        Check(UpdateCheck.IsNewer("1.0", "0.9.9"));
        Check(!UpdateCheck.IsNewer("0.5.0", "0.5.0"));
        Check(!UpdateCheck.IsNewer("0.5.0", "0.5.0+e174d42"));
        Check(!UpdateCheck.IsNewer("0.4.2", "0.5.0"));
        Check(UpdateCheck.IsNewer("0.5.1", "0.5"));

        var now = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        Check(UpdateCheck.IsDue(null, now));
        Check(!UpdateCheck.IsDue(now.AddHours(-3), now));
        Check(UpdateCheck.IsDue(now.AddHours(-25), now));
        Check(UpdateCheck.IsDue(now.AddDays(2), now));   // orologio tornato indietro
    }


    static void TestShows()
    {
        var slots = Shows.SlotsFromString("12:15-13:00, 23:10-24:00");
        Eq(slots.Count, 2);
        Eq(slots[0].start, 735);
        Eq(slots[1].end, 1440);
        Check(Shows.SlotsFromString("12:15") == null);
        Check(Shows.SlotsFromString("25:00-26:00") == null);
        Check(Shows.SlotsFromString("") == null);
        Check(Shows.SlotsFromString("10:00-10:00") == null);
        Check(Shows.SlotsFromString("9.30–10.00") != null);

        // come i test del Mac: lunedì 16 novembre 2026 (in questi test lunedì = 16)
        DateTime At(int day, int h, int m) => new DateTime(2026, 11, day, h, m, 0);
        var list = new List<Show>
        {
            new Show { Name = "Melog", Host = "Gianluca Nicoletti", Group = "Radio italiane", Station = "Radio 24", Days = Alarm.Weekdays, Slots = "12:15-13:00, 23:10-01:00" },
        };
        Eq(Shows.OnAir(list, "Radio italiane", "Radio 24", At(16, 12, 30))?.Name, "Melog");
        Eq(Shows.OnAir(list, "Radio italiane", "Radio 24", At(16, 23, 15))?.Name, "Melog");
        Eq(Shows.OnAir(list, "Radio italiane", "Radio 24", At(17, 0, 30))?.Name, "Melog");      // dopo mezzanotte, martedì
        Check(Shows.OnAir(list, "Radio italiane", "Radio 24", At(16, 13, 0)) == null);
        Check(Shows.OnAir(list, "Radio italiane", "Radio 24", At(21, 12, 30)) == null);   // sabato
        Check(Shows.OnAir(list, "Radio italiane", "RMC", At(16, 12, 30)) == null);
        Eq(Shows.EndIfOnAir(list[0], At(16, 12, 30)), 780);
        Eq(list[0].Subtitle, "con Gianluca Nicoletti");
        Eq(new Show().Subtitle, "in onda adesso");
        Eq(Shows.Describe(list[0]), "Lu–Ve 12:15-13:00, 23:10-01:00");

        // formato del Mac (impostazione "shows") andata e ritorno
        var json = Json.Write(list.Select(Shows.ShowToJson).Cast<object>().ToList());
        var back = Shows.ShowsFromJson(Json.Parse(json));
        Eq(back.Count, 1);
        Eq(back[0].Host, "Gianluca Nicoletti");
        Eq(back[0].Days, Alarm.Weekdays);
        Eq(Shows.ShowsFromJson(Json.Parse("[{\"name\":\"X\",\"slots\":\"pippo\"},{\"name\":\"\",\"slots\":\"10:00-11:00\"}]")).Count, 0);

        // palinsesti già pronti: riconosciuti dall'indirizzo dello stream
        var radios = Shows.ParseBuiltIn("{\"radios\":[{\"name\":\"Radio 24\",\"match\":[\"radio24\",\"ilsole24ore-radio\",\"x\"]," +
                                        "\"shows\":[{\"name\":\"La Zanzara\",\"host\":\"Giuseppe Cruciani\",\"days\":31,\"slots\":\"18:30-21:00\"}]}]}");
        Eq(radios.Count, 1);
        Eq(radios[0].Match.Count, 2);   // "x" troppo corto: si scarta
        Eq(Shows.RadioForUrl(radios, "http://shoutcast.radio24.it:8000/listen.pls")?.Name, "Radio 24");
        Eq(Shows.RadioForUrl(radios, "https://ilsole24ore-radio.akamaized.net/hls/live/2035301/radio24/playlist.m3u8")?.Name, "Radio 24");
        Check(Shows.RadioForUrl(radios, "http://icecast.unitedradio.it/Radio105.mp3") == null);
        var z = Shows.OnAir(radios[0].Shows, At(16, 19, 0));
        Eq(z?.Name, "La Zanzara");
        Check(z.BuiltIn);
        Check(Shows.OnAir(radios[0].Shows, At(21, 19, 0)) == null);   // sabato
        Eq(Shows.ParseBuiltIn("<html>").Count, 0);
    }

    static void TestBundledSchedules(string path)
    {
        var radios = Shows.ParseBuiltIn(File.ReadAllText(path));
        Check(radios.Count >= 1, "palinsesti.json");
        Check(radios.Any(r => r.Name == "Radio 24"));
        foreach (var r in radios) foreach (var s in r.Shows) Check(Shows.SlotsFromString(s.Slots) != null, $"{r.Name}: {s.Name}");
        var r24 = radios.First(r => r.Name == "Radio 24");
        Check(r24.Shows.All(x => x.Publisher == "Radio 24" && x.Station == "Radio 24"));
        Eq(Artwork.PodcastName(r24.Shows.First(x => x.Name.StartsWith("GR"))), null);
        Eq(Artwork.PodcastName(r24.Shows.First(x => x.Name == "Melog (replica)")), "Melog");
        // 1.29: Radio Monte Carlo (solo la diretta principale; le web radio mandano i titoli)
        var rmc = Shows.RadioForUrl(radios, "http://icecast.unitedradio.it/RMC.mp3");
        Eq(rmc?.Name, "Radio Monte Carlo");
        Eq(Shows.RadioForUrl(radios, "https://icy.unitedradio.it/RMC.aac")?.Name, "Radio Monte Carlo");
        Eq(Shows.RadioForUrl(radios, "https://icy.unitedradio.it/rmcweb020"), null);
        Eq(Shows.RadioForUrl(radios, "http://edge.radiomontecarlo.net/rmcweb001"), null);
        Check(rmc.Shows.All(x => x.Cover != null && x.Cover.StartsWith("https://")));
        Eq(Shows.OnAir(rmc.Shows, new DateTime(2026, 11, 16, 8, 0, 0))?.Name, "Bonjour Bonjour");          // lunedì
        Eq(Shows.OnAir(rmc.Shows, new DateTime(2026, 11, 16, 0, 30, 0))?.Name, "Monte Carlo Nights Story"); // dalla domenica sera
        Eq(Shows.OnAir(rmc.Shows, new DateTime(2026, 11, 17, 0, 30, 0))?.Name, "Monte Carlo Nights");       // martedì notte
        Eq(Shows.OnAir(rmc.Shows, new DateTime(2026, 11, 20, 23, 0, 0))?.Name, "Monte Carlo Nights Story"); // venerdì sera
        Eq(Shows.OnAir(rmc.Shows, new DateTime(2026, 11, 21, 0, 30, 0))?.Name, "Buddha Bar Monte Carlo");   // sabato notte
        Eq(Shows.OnAir(rmc.Shows, new DateTime(2026, 11, 22, 20, 0, 0))?.Name, "Sunday Music");
        Eq(Shows.OnAir(rmc.Shows, new DateTime(2026, 11, 22, 20, 0, 0))?.Subtitle, "con Giorgia Venturini");
        for (var t = new DateTime(2026, 11, 16, 0, 0, 0); t < new DateTime(2026, 11, 23, 0, 0, 0); t = t.AddMinutes(30))
            Check(Shows.OnAir(rmc.Shows, t) != null, "RMC senza programma alle " + t.ToString("ddd HH:mm"));
        var r105 = Shows.RadioForUrl(radios, "http://icecast.unitedradio.it/Radio105.mp3");
        Eq(r105?.Name, "Radio 105");
        Eq(Shows.RadioForUrl(radios, "http://icy.unitedradio.it/105Hits.mp3"), null);
        Eq(Shows.OnAir(r105.Shows, new DateTime(2026, 11, 16, 8, 0, 0))?.Name, "Tutto Esaurito");
        Eq(Shows.OnAir(r105.Shows, new DateTime(2026, 11, 21, 15, 0, 0))?.Subtitle, "con Jake La Furia");
        for (var t = new DateTime(2026, 11, 16, 0, 0, 0); t < new DateTime(2026, 11, 23, 0, 0, 0); t = t.AddMinutes(30))
            Check(Shows.OnAir(r105.Shows, t) != null, "105 senza programma alle " + t.ToString("ddd HH:mm"));
        // 1.31: R101, Virgin Radio, RTL 102.5 (solo le dirette)
        Eq(Shows.RadioForUrl(radios, "http://icecast.unitedradio.it/r101")?.Name, "R101");
        Eq(Shows.RadioForUrl(radios, "http://icy.unitedradio.it/R101_558.aac"), null);   // R101 Christmas
        Check(TrackInfo.FromStreamTitle("R101 Enjoy the music").IsFillerForStation("R101"));
        Check(!TrackInfo.FromStreamTitle("Jingle Bell Rock~Bobby Helms~~1957~X~120~a~b~R101~1.0~4b9884e0-857e-41d2-82af-eb65a3188aba").IsFillerForStation("R101"));
        Eq(Shows.RadioForUrl(radios, "http://icy.unitedradio.it/R10180.aac"), null);
        Eq(Shows.RadioForUrl(radios, "http://icecast.unitedradio.it/Virgin.mp3")?.Name, "Virgin Radio");
        Eq(Shows.RadioForUrl(radios, "https://streamingv2.shoutcast.com/rtl-1025")?.Name, "RTL 102.5");
        Eq(Shows.RadioForUrl(radios, "https://streamingv2.shoutcast.com/rtl-1025_48.aac")?.Name, "RTL 102.5");
        Eq(Shows.RadioForUrl(radios, "https://streamingv2.shoutcast.com/rtl-1025-broandsis"), null);
        // 1.32: Radiofreccia, Deejay, Capital, Kiss Kiss, Subasio, RDS
        Eq(Shows.RadioForUrl(radios, "https://streamingv2.shoutcast.com/radiofreccia")?.Name, "Radiofreccia");
        Eq(Shows.RadioForUrl(radios, "https://4c4b867c89244861ac216426883d1ad0.msvdn.net/radiodeejay/radiodeejay/master_ma.m3u8")?.Name, "Radio Deejay");
        Eq(Shows.RadioForUrl(radios, "https://4c4b867c89244861ac216426883d1ad0.msvdn.net/radiocapital/radiocapital/master_ma.m3u8")?.Name, "Radio Capital");
        Eq(Shows.RadioForUrl(radios, "http://ice07.fluidstream.net:8080/KissKiss.mp3")?.Name, "Radio Kiss Kiss");
        Eq(Shows.RadioForUrl(radios, "http://icy.unitedradio.it/Subasio.mp3")?.Name, "Radio Subasio");
        Eq(Shows.RadioForUrl(radios, "https://stream.rds.radio/audio/rds.stream_aac/playlist.m3u8")?.Name, "RDS 100% Grandi Successi");
        Eq(Shows.RadioForUrl(radios, "https://stream.rds.radio/audio/rdsnext.stream_aac/playlist.m3u8"), null);   // RDS Next
        var m2o = Shows.RadioForUrl(radios, "https://4c4b867c89244861ac216426883d1ad0.msvdn.net/radiom2o/radiom2o/master_ma.m3u8");
        Eq(m2o?.Name, "Radio m2o");
        Eq(m2o.Shows.Count, 16);   // feriali e sabato dal sito
        // 1.33: frequenze FM
        var dj = radios.First(x => x.Name == "Radio Deejay");
        Eq(Shows.DescribeFm(Shows.FmFor(dj, "RM-città", out bool other1), true), "FM 90.3");
        Check(!other1);
        Eq(Shows.DescribeFm(Shows.FmFor(dj, "SI", out _), true), "FM 90.8 (anche 92, 96.5, 101.8)");
        var r105fm = radios.First(x => x.Name == "Radio 105");
        Eq(Shows.DescribeFm(Shows.FmFor(r105fm, "SI", out bool other2), false), "FM 105.7");   // solo la città: si usa quella
        Check(other2);
        Eq(Shows.DescribeFm(Shows.FmFor(radios.First(x => x.Name == "Radio 24"), "RM-città", out _), false), "FM 107.9");
        Eq(Shows.DescribeFm(Shows.FmFor(Shows.RadioForUrl(radios, "https://icestreaming.rai.it/2.mp3"), "SI-città", out _), false), "FM 92.5");
        Eq(Shows.RadioForUrl(radios, "https://icestreaming.rai.it/2.mp3").Shows.Count, 0);   // il programma Rai arriva dal servizio
        Eq(Shows.FmFor(dj, null, out _), null);
        foreach (var name in new[] { "R101", "Virgin Radio", "RTL 102.5", "Radiofreccia", "Radio Deejay", "Radio Capital", "Radio Kiss Kiss", "Radio Subasio", "RDS 100% Grandi Successi" })
        {
            var rr = radios.First(x => x.Name == name);
            for (var t = new DateTime(2026, 11, 16, 0, 0, 0); t < new DateTime(2026, 11, 23, 0, 0, 0); t = t.AddMinutes(30))
                Check(Shows.OnAir(rr.Shows, t) != null, name + " senza programma alle " + t.ToString("ddd HH:mm"));
        }
        Eq(Shows.OnAir(radios.First(x => x.Name == "RTL 102.5").Shows, new DateTime(2026, 11, 16, 10, 0, 0))?.Name, "La Famiglia Giù Al Nord");
        var ri = Shows.RadioForUrl(radios, "https://radioitaliasmi.akamaized.net/hls/live/2093120/RISMI/stream01/streamPlaylist.m3u8");
        Eq(ri?.Name, "Radio Italia");
        Eq(Shows.OnAir(ri.Shows, new DateTime(2026, 11, 16, 10, 0, 0))?.Name, "Paoletta");                       // lunedì
        Eq(Shows.OnAir(ri.Shows, new DateTime(2026, 11, 18, 14, 0, 0))?.Name, "Mauro Marino");                   // mercoledì
        Eq(Shows.OnAir(ri.Shows, new DateTime(2026, 11, 21, 17, 30, 0))?.Name, "Francesca Amendola");            // sabato
        Eq(Shows.OnAir(ri.Shows, new DateTime(2026, 11, 16, 22, 0, 0)), null);                                   // On Air: solo musica
        Check(ri.Shows.All(x => x.Cover != null));
        Console.WriteLine($"palinsesti.json: {radios.Count} radio, {radios.Sum(r => r.Shows.Count)} programmi");
    }

    static void TestShowCovers()
    {
        var show = new Show { Name = "24 Mattino – Le interviste", BuiltIn = true, Publisher = "Radio 24" };
        Eq(Artwork.PodcastName(show), "24 Mattino – Le interviste");
        Eq(Artwork.PodcastName(new Show { Name = "Melog (replica)", BuiltIn = true, Publisher = "Radio 24" }), "Melog");
        Eq(Artwork.PodcastName(new Show { Name = "GR", Podcast = "-", BuiltIn = true, Publisher = "Radio 24" }), null);
        Eq(Artwork.PodcastName(new Show { Name = "GR", Podcast = "Radio 24 – GR", BuiltIn = true, Publisher = "Radio 24" }), "Radio 24 – GR");
        Eq(Artwork.PodcastName(new Show { Name = "Melog", BuiltIn = true }), null);             // senza editore
        Eq(Artwork.PodcastName(new Show { Name = "Melog", Publisher = "Radio 24" }), null);    // palinsesto personale
        Check(Artwork.PodcastSearchUrl("Due di denari").Contains("term=Due%20di%20denari&media=podcast&entity=podcast"));
        Eq(Artwork.PodcastCacheKey("24 Mattino – Le interviste", "Radio 24"), "podcast|radio24|24mattinoleinterviste");
        string json = @"{""resultCount"":3,""results"":[
            {""collectionName"":""24 Mattino"",""artistName"":""Radio 24"",""artworkUrl600"":""https://x/a/600x600bb.jpg""},
            {""collectionName"":""24 Mattino - Le interviste"",""artistName"":""Radio 24"",""artworkUrl600"":""https://x/b/600x600bb.jpg""},
            {""collectionName"":""24 Mattino - Le interviste"",""artistName"":""Altro"",""artworkUrl600"":""https://x/c/600x600bb.jpg""}]}";
        Eq(Artwork.PodcastArtworkFromJson(json, "24 Mattino – Le interviste", "Radio 24"), "https://x/b/600x600bb.jpg");
        Eq(Artwork.PodcastArtworkFromJson(json, "24 Mattino", "Radio 24"), "https://x/a/600x600bb.jpg");
        Eq(Artwork.PodcastArtworkFromJson(json, "Mattino", "Radio 24"), null);                 // niente somiglianze
        Eq(Artwork.PodcastArtworkFromJson(json, "24 Mattino", "Radio 105"), null);
        Eq(Artwork.PodcastArtworkFromJson(@"{""results"":[{""collectionName"":""Melog"",""artistName"":""Radio 24"",""artworkUrl100"":""https://x/100x100bb.jpg""}]}",
                                          "Melog", "Radio 24"), "https://x/600x600bb.jpg");
        Eq(Artwork.PodcastArtworkFromJson("non json", "Melog", "Radio 24"), null);
        var parsed = Shows.ParseBuiltIn(@"{""radios"":[{""name"":""R"",""match"":[""radio-r""],""podcasts"":""Editore"",
            ""shows"":[{""name"":""A"",""days"":127,""slots"":""00:00-24:00"",""podcast"":""-""}]}]}");
        Eq(parsed[0].Shows[0].Publisher, "Editore");
        Eq(parsed[0].Shows[0].Podcast, "-");
        Eq(parsed[0].Shows[0].Station, "R");
    }

    // --- 1.27: sincronizzazione delle stazioni ---
    static List<object> Doc(string json) => (List<object>)Json.Parse(json.Replace('\'', '"'));

    static string Outline(List<object> doc) => string.Join(" | ", doc.OfType<Dictionary<string, object>>().Select(g =>
        g["group"] + ":" + string.Join(",", ((List<object>)g["stations"]).OfType<Dictionary<string, object>>()
            .Select(st => (string)st["name"] + (st.TryGetValue("url", out var u) && ((string)u).EndsWith("2") ? "*" : "")))));

    static void TestBookmarksSync()
    {
        var b = Doc("[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2a'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");

        // nessuna modifica: uguale
        Eq(Outline(BookmarksSync.Merge(b, b, b, true)), "Rai:R1,R2 | Jazz:J");
        // aggiunta qui e aggiunta altrove: restano tutte e due, ognuna al suo posto
        var l = Doc("[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R1b','url':'http://r/1b'},{'name':'R2','url':'http://r/2a'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
        var r = Doc("[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2a'},{'name':'R3','url':'http://r/3'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
        Eq(Outline(BookmarksSync.Merge(b, l, r, true)), "Rai:R1,R1b,R2,R3 | Jazz:J");
        // eliminata altrove, intatta qui: sparisce; eliminata qui: sparisce
        var rDel = Doc("[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
        Eq(Outline(BookmarksSync.Merge(b, b, rDel, true)), "Rai:R1 | Jazz:J");
        Eq(Outline(BookmarksSync.Merge(b, rDel, b, true)), "Rai:R1 | Jazz:J");
        // eliminata qui ma cambiata altrove: resta (con la modifica)
        var rMod = Doc("[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
        Eq(Outline(BookmarksSync.Merge(b, rDel, rMod, true)), "Rai:R1,R2* | Jazz:J");
        // cambiata solo altrove: arriva qui
        Eq(Outline(BookmarksSync.Merge(b, b, rMod, true)), "Rai:R1,R2* | Jazz:J");
        // cambiata in tutti e due i posti: vince il più recente
        var lMod = Doc("[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2b'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
        Eq(Outline(BookmarksSync.Merge(b, lMod, rMod, true)), "Rai:R1,R2 | Jazz:J");
        Eq(Outline(BookmarksSync.Merge(b, lMod, rMod, false)), "Rai:R1,R2* | Jazz:J");
        // gruppo eliminato qui; altrove ci hanno aggiunto una stazione: il gruppo resta con quella
        var lNoJazz = Doc("[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2a'}]}]");
        var rJazz = Doc("[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2a'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'},{'name':'K','url':'http://k'}]}]");
        Eq(Outline(BookmarksSync.Merge(b, lNoJazz, rJazz, true)), "Rai:R1,R2 | Jazz:K");
        Eq(Outline(BookmarksSync.Merge(b, lNoJazz, b, true)), "Rai:R1,R2");
        // gruppi riordinati qui, stazione aggiunta altrove: vale l'ordine di qui
        var lOrder = Doc("[{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]},{'group':'Rai','stations':[{'name':'R2','url':'http://r/2a'},{'name':'R1','url':'http://r/1'}]}]");
        Eq(Outline(BookmarksSync.Merge(b, lOrder, r, true)), "Jazz:J | Rai:R2,R3,R1");   // R3 dopo R2, come altrove
        // riordinati altrove: vale quell'ordine, con le aggiunte di qui
        Eq(Outline(BookmarksSync.Merge(b, l, lOrder, true)), "Jazz:J | Rai:R2,R1,R1b");
        // stazione spostata in un altro gruppo (qui): sparisce dal vecchio e compare nel nuovo
        var lMove = Doc("[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'},{'name':'R2','url':'http://r/2a'}]}]");
        Eq(Outline(BookmarksSync.Merge(b, lMove, b, true)), "Rai:R1 | Jazz:J,R2");
        // gruppo nuovo altrove
        var rNew = Doc("[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2a'}]},{'group':'Nuovo','stations':[{'name':'N','url':'http://n'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
        Eq(Outline(BookmarksSync.Merge(b, b, rNew, true)), "Rai:R1,R2 | Nuovo:N | Jazz:J");

        // prima sincronizzazione: unione senza doppioni di indirizzo
        var pc = Doc("[{'group':'Rai','stations':[{'name':'Rai Radio 1','url':'https://r/1'}]},{'group':'Ufficio','stations':[{'name':'U','url':'http://u'}]}]");
        Eq(Outline(BookmarksSync.Merge(null, pc, b, true)), "Rai:Rai Radio 1,R2 | Jazz:J | Ufficio:U");
        Eq(Outline(BookmarksSync.Merge(null, b, b, true)), "Rai:R1,R2 | Jazz:J");
        Eq(Outline(BookmarksSync.Merge(null, Doc("[]"), b, true)), "Rai:R1,R2 | Jazz:J");
        Eq(Outline(BookmarksSync.Merge(null, b, Doc("[]"), true)), "Rai:R1,R2 | Jazz:J");

        // loghi locali: non vanno su GitHub, restano qui; quelli web sì
        var withImg = Doc("[{'group':'Rai','image':'C:\\\\loghi\\\\rai.png','stations':[{'name':'R1','url':'http://r/1','image':'/Users/x/loghi/1.jpg'},{'name':'R2','url':'http://r/2a','image':'https://r/logo.png'}]},{'group':'Jazz','image':null,'stations':[{'name':'J','url':'http://j'}]}]");
        var shared = BookmarksSync.Shared(withImg);
        Check(!BookmarksSync.Canonical(shared).Contains("loghi"));
        Check(BookmarksSync.Canonical(shared).Contains("https://r/logo.png"));
        Check(BookmarksSync.SameList(withImg, b) == false);   // R2 ha un logo web
        Check(BookmarksSync.Canonical(BookmarksSync.Merge(b, withImg, b, true)).Contains("logo.png"));
        var back = BookmarksSync.WithLocalImages(BookmarksSync.Merge(b, withImg, rMod, true), withImg);
        Check(BookmarksSync.Canonical(back).Contains("/Users/x/loghi/1.jpg"));
        Check(BookmarksSync.Canonical(back).Contains("rai.png"));
        // canonico: l'ordine delle chiavi e la formattazione non contano
        Check(BookmarksSync.SameList(Doc("[{'stations':[{'url':'http://a','name':'A'}],'group':'G'}]"), Doc("[ {'group':'G', 'stations':[ {'name':'A', 'url':'http://a'} ] } ]")));
        Check(BookmarksSync.IsLocalImage("C:\\x.png") && !BookmarksSync.IsLocalImage("https://x/y.png") && !BookmarksSync.IsLocalImage(null));

        // riepilogo delle modifiche
        Eq(BookmarksSync.DescribeChanges(b, l), "1 stazione nuova");
        Eq(BookmarksSync.DescribeChanges(b, rDel), "1 eliminata");
        Eq(BookmarksSync.DescribeChanges(b, rMod), "1 modificata");
        Eq(BookmarksSync.DescribeChanges(b, lOrder), "elenco riordinato");
        Eq(BookmarksSync.DescribeChanges(b, b), null);
        Eq(BookmarksSync.DescribeChanges(Doc("[]"), b), "3 stazioni nuove");
        // Gist
        var gist = BookmarksSync.ParseGist("{\"id\":\"abc\",\"html_url\":\"https://gist.github.com/abc\",\"updated_at\":\"2026-12-05T10:00:00Z\",\"files\":{\"radiotray-bookmarks.json\":{\"content\":\"[]\",\"raw_url\":\"https://raw/x\",\"truncated\":false}}}");
        Eq(gist.Id, "abc");
        Eq(gist.Content, "[]");
        Check(!gist.Truncated);
        Eq(BookmarksSync.ParseTime(gist.UpdatedAt), (DateTime?)new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc));
        Eq(BookmarksSync.ParseGist("{\"id\":\"x\",\"files\":{\"altro.txt\":{}}}").Content, null);
        Eq(BookmarksSync.FindGistId("[{\"id\":\"1\",\"files\":{\"a.txt\":{}}},{\"id\":\"2\",\"files\":{\"radiotray-bookmarks.json\":{}}}]"), "2");
        Eq(BookmarksSync.FindGistId("[]"), null);
        var body = (Dictionary<string, object>)Json.Parse(BookmarksSync.GistBody("[1]", true));
        Eq(body["public"], (object)false);
        Eq((string)((Dictionary<string, object>)((Dictionary<string, object>)body["files"])["radiotray-bookmarks.json"])["content"], "[1]");
        Check(!BookmarksSync.GistBody("[1]", false).Contains("public"));
        Check(BookmarksSync.ApiError(401, "{}").Contains("non è valida"));
        Check(BookmarksSync.ApiError(403, "{\"message\":\"API rate limit exceeded\"}").Contains("aspettare"));
        Check(BookmarksSync.ApiError(500, "{\"message\":\"boom\"}").Contains("boom"));
    }

    // --- 1.28: SomaFM, Xiph e sito della stazione ---
    static void TestDirectories()
    {
        string soma = "{\"channels\":[{\"id\":\"groovesalad\",\"title\":\"Groove Salad\",\"description\":\"A nicely chilled plate of ambient beats.\",\"genre\":\"ambient|electronica\"," +
                      "\"playlists\":[{\"url\":\"https://api.somafm.com/groovesalad64.pls\",\"format\":\"aacp\",\"quality\":\"high\"}," +
                      "{\"url\":\"https://api.somafm.com/groovesalad130.pls\",\"format\":\"aac\",\"quality\":\"highest\"}," +
                      "{\"url\":\"https://api.somafm.com/groovesalad.pls\",\"format\":\"mp3\",\"quality\":\"highest\"}]}," +
                      "{\"id\":\"x\",\"title\":\"\"},{\"id\":\"lush\",\"title\":\"Lush\",\"genre\":\"electronica\",\"playlists\":[{\"url\":\"https://api.somafm.com/lush64.pls\",\"format\":\"aacp\",\"quality\":\"high\"}]}]}";
        var ch = StationDirectories.SomaFmFromJson(soma);
        Eq(ch.Count, 2);
        Eq(ch[0].Name, "SomaFM Groove Salad");
        Eq(ch[0].Url, "https://api.somafm.com/groovesalad.pls");
        Eq(ch[0].FormatDescription, "MP3 128 kbps");
        Eq(ch[0].Tags, "ambient, electronica");
        Eq(ch[0].Homepage, "https://somafm.com/groovesalad/");
        Eq(ch[1].FormatDescription, "AAC 64 kbps");
        Check(StationDirectories.SomaFmFromJson("[]") == null);
        Eq(StationDirectories.Search(ch, "", false).Count, 2);
        Eq(StationDirectories.Search(ch, "chilled", false).Count, 1);           // nella descrizione
        Eq(StationDirectories.Search(ch, "ELECTRONICA", true).Count, 2);
        Eq(StationDirectories.Search(ch, "groove salad", false).Count, 1);
        Eq(StationDirectories.Search(ch, "chilled", true).Count, 0);            // per genere: solo il genere

        string yp = "<directory><entry><server_name>Senza indirizzo</server_name><server_type>audio/aac</server_type><bitrate>96</bitrate><listen_url></listen_url><genre>Trance</genre></entry>" +
                    "<entry><server_name>Jazz &amp; Blues</server_name><server_type>audio/mpeg</server_type><bitrate>128</bitrate><listen_url>https://j.example/stream</listen_url><current_song>A - B</current_song><genre>Jazz Blues</genre></entry>" +
                    "<entry><server_name>Ogg Rock</server_name><server_type>application/ogg</server_type><bitrate>0</bitrate><listen_url>http://o.example:8000/rock.ogg</listen_url><genre>Rock</genre></entry>" +
                    "<entry><server_name>Doppia</server_name><server_type>audio/mpeg</server_type><listen_url>https://j.example/stream</listen_url></entry></directory>";
        var x = StationDirectories.XiphFromXml(yp);
        Eq(x.Count, 2);
        Eq(x[0].Name, "Jazz & Blues");
        Eq(x[0].FormatDescription, "MP3 128 kbps");
        Eq(x[1].Codec, "OGG");
        Check(!x[1].Playable);
        Eq(StationDirectories.Search(x, "jazz", true).Count, 1);
        Eq(StationDirectories.Search(x, "", false)[0].Name, "Jazz & Blues");   // prima quelle che si possono ascoltare
        Eq(StationDirectories.Search(x, "", false, 1).Count, 1);
        Check(StationDirectories.XiphFromXml("non è xml") == null);
        Eq(StationDirectories.CodecFromMime("audio/aacp"), "AAC");
        Eq(StationDirectories.CodecFromMime("audio/opus"), "OPUS");

        // sito della stazione
        Eq(Homepage.Clean("www.radio24.it"), "http://www.radio24.it");
        Eq(Homepage.Clean(" https://www.raiplaysound.it/radio1 "), "https://www.raiplaysound.it/radio1");
        Eq(Homepage.Clean("http://www.shoutcast.com"), null);
        Eq(Homepage.Clean("https://icecast.org/"), null);
        Eq(Homepage.Clean("N/A"), null);
        Eq(Homepage.Clean("http://localhost:8000"), null);
        Eq(Homepage.Clean("ftp://x.it"), null);
        Eq(Homepage.FromRadioBrowserJson("[{\"name\":\"Radio 24\",\"url\":\"http://a\",\"homepage\":\"\"},{\"name\":\"Radio 24\",\"url\":\"http://b\",\"homepage\":\"https://www.radio24.it/\"}]"), "https://www.radio24.it/");
        Eq(Homepage.FromRadioBrowserJson("[]"), null);
        Check(Homepage.SearchUrl("Radio 24").StartsWith("https://www.google.com/search?q=Radio%2024"));
        Check(RadioBrowser.ByUrlUrl("de1.api.radio-browser.info", "http://a/b?c=1").EndsWith("byurl?url=http%3A%2F%2Fa%2Fb%3Fc%3D1"));
        Eq(RadioBrowser.StationsFromJson("[{\"name\":\"A\",\"url\":\"http://a\",\"homepage\":\"www.a.it\"}]")[0].Homepage, "http://www.a.it");
        var bm = Bookmarks.Parse("[{\"group\":\"G\",\"stations\":[{\"name\":\"A\",\"url\":\"http://a\",\"homepage\":\"https://a.it\"},{\"name\":\"B\",\"url\":\"http://b\"}]}]", out _);
        Eq(bm.Groups[0].Stations[0].Homepage, "https://a.it");
        Eq(bm.Groups[0].Stations[1].Homepage, null);
    }

    static void TestXiphFile(string path)
    {
        var all = StationDirectories.XiphFromXml(File.ReadAllText(path));
        Console.WriteLine($"yp.xml: {all.Count} stazioni, jazz: {StationDirectories.Search(all, "jazz", true).Count}");
        Check(all.Count > 1000);
    }

    static int Main(string[] args)
    {
        TestJson();
        TestBookmarks();
        TestDirect();
        TestPLS();
        TestM3U();
        TestASXAndXSPF();
        TestDroppedPlaylists();
        TestPodcasts();
        TestRtlTitles();
        TestTracksSync();
        TestEpisodePlayback();
        TestShowTimes();
        TestPodcastLibrary();
        TestSeriesLibrary();
        TestTrackInfo();
        TestIcy();
        TestStationName();
        TestAudioFormat();
        TestNetMessages();
        TestHlsPlaylist();
        TestId3();
        TestTs();
        TestOnAir();
        TestFavorites();
        TestRadioBrowser();
        TestBackup();
        TestBookmarksDocument();
        TestArtwork();
        TestAlarm();
        TestMonthSkins();
        TestRadioDial();
        TestUpdateCheck();
        TestStationTools();
        TestShows();
        TestShowCovers();
        TestBookmarksSync();
        TestDirectories();
        foreach (var path in args)
        {
            if (path.EndsWith("palinsesti.json")) TestBundledSchedules(path);
            else if (path.EndsWith("yp.xml")) TestXiphFile(path);
            else TestBundled(path);
        }
        Console.WriteLine($"{checks} controlli, {failures} falliti");
        return failures == 0 ? 0 : 1;
    }
}
