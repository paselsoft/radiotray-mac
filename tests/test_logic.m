// Test della logica senza interfaccia: preferiti, playlist, titoli.
// Compilato ed eseguito da `make test` (anche sul runner macOS della CI).
#import <Foundation/Foundation.h>
#import "../src/RTBookmarks.h"
#import "../src/RTPlaylistParser.h"
#import "../src/RTTrackInfo.h"
#import "../src/RTIcyParser.h"
#import "../src/RTRadioBrowser.h"
#import "../src/RTBookmarksDocument.h"
#import "../src/RTLoginItem.h"
#import "../src/RTFavoriteTracks.h"
#import "../src/RTUpdateChecker.h"
#import "../src/RTArtwork.h"
#import "../src/RTAlarm.h"
#import "../src/RTBackup.h"
#import "../src/RTStationLogo.h"
#import "../src/RTStationChecker.h"
#import "../src/RTHttpsUpgrade.h"
#import "../src/RTScrobbler.h"
#import "../src/RTOnAir.h"
#import "../src/RTLyrics.h"
#import "../src/RTStats.h"
#import "../src/RTShows.h"
#import "../src/RTFFmpegOutput.h"
#import "../src/RTArtistWatcher.h"
#import "../src/RTRemote.h"
#import "../src/RTSkin.h"
#import "../src/RTRadioDial.h"
#import "../src/RTBookmarksSync.h"
#import "../src/RTPodcasts.h"
#import "../src/RTPodcastLibrary.h"
#import "../src/RTSeriesLibrary.h"

static int failures = 0;
static int checks = 0;

#define CHECK(cond) do { checks++; if (!(cond)) { failures++; fprintf(stderr, "FALLITO %s:%d: %s\n", __FILE__, __LINE__, #cond); } } while (0)
#define CHECK_EQ(a, b) do { checks++; id _a = (a), _b = (b); if (!((_a == nil && _b == nil) || [_a isEqual:_b])) { failures++; \
    fprintf(stderr, "FALLITO %s:%d: %s\n  ottenuto: %s\n  atteso:   %s\n", __FILE__, __LINE__, #a, [[_a description] UTF8String], [[_b description] UTF8String]); } } while (0)

static NSData *D(NSString *s) { return [s dataUsingEncoding:NSUTF8StringEncoding]; }

// tag ID3v2.4 con un frame di testo (codifica UTF-8)
static NSData *Id3Text(NSString *frameId, NSString *text)
{
    NSMutableData *body = [NSMutableData dataWithBytes:"\x03" length:1];
    [body appendData:D(text)];
    void (^syncsafe)(NSMutableData *, NSUInteger) = ^(NSMutableData *m, NSUInteger n) {
        uint8_t b[4] = { (uint8_t)((n >> 21) & 0x7F), (uint8_t)((n >> 14) & 0x7F), (uint8_t)((n >> 7) & 0x7F), (uint8_t)(n & 0x7F) };
        [m appendBytes:b length:4];
    };
    NSMutableData *frame = [NSMutableData dataWithData:D(frameId)];
    syncsafe(frame, body.length);
    [frame appendBytes:"\0\0" length:2];
    [frame appendData:body];
    NSMutableData *tag = [NSMutableData dataWithBytes:"ID3\x04\0\0" length:6];
    syncsafe(tag, frame.length);
    [tag appendData:frame];
    return tag;
}

static NSArray *Parse(NSString *text, NSString *ct, NSString **format)
{
    return [RTPlaylistParser urlsFromData:D(text) contentType:ct
                                  baseURL:[NSURL URLWithString:@"http://radio.example.com/liste/stazione.pls"]
                               formatName:format];
}

static void testStationTools(void)
{
    NSArray *groups = @[@"Radio italiane", @"Rai", @"Jazz e lounge", @"Classica", @"root"];
    CHECK_EQ([RTRadioBrowser suggestedGroupForName:@"Rai Radio 3" tags:@"public radio,culture" country:@"IT" groups:groups], @"Rai");
    CHECK_EQ([RTRadioBrowser suggestedGroupForName:@"Radio Swiss Jazz" tags:@"jazz,smooth jazz" country:@"CH" groups:groups], @"Jazz e lounge");
    CHECK_EQ([RTRadioBrowser suggestedGroupForName:@"Venice Classic Radio" tags:@"classical,opera" country:@"IT" groups:groups], @"Classica");
    CHECK_EQ([RTRadioBrowser suggestedGroupForName:@"Radio Kiss Kiss" tags:@"pop,hits" country:@"IT" groups:groups], @"Radio italiane");
    CHECK([RTRadioBrowser suggestedGroupForName:@"BBC Radio 4" tags:@"news,talk" country:@"GB" groups:groups] == nil);
    CHECK_EQ(([RTRadioBrowser suggestedGroupForName:@"BBC Radio 4" tags:@"news,talk" country:@"GB" groups:@[@"Notizie", @"Musica"]]), @"Notizie");
    CHECK_EQ(([RTRadioBrowser suggestedGroupForName:@"Radio 80" tags:@"80s,pop" country:@"IT" groups:@[@"Anni 80", @"Rock"]]), @"Anni 80");
    CHECK(([RTRadioBrowser suggestedGroupForName:@"Rock FM" tags:@"classic rock" country:@"ES" groups:@[@"Classica"]]) == nil);
    CHECK_EQ(([RTRadioBrowser suggestedGroupForName:@"Virgin Radio" tags:@"rock,classic rock" country:@"IT" groups:@[@"Classica", @"Rock"]]), @"Rock");

    RTFoundStation *a = [RTFoundStation new], *b = [RTFoundStation new], *c = [RTFoundStation new];
    a.bitrate = 64; b.bitrate = 128; c.bitrate = 0;
    CHECK(([RTRadioBrowser stations:@[a, b, c] withMinimumBitrate:128].count == 2));
    CHECK(([RTRadioBrowser stations:@[a, b, c] withMinimumBitrate:0].count == 3));

    NSArray *st = @[@{ @"name": @"Radio 24", @"url": @"https://a/r24.mp3" }, @{ @"name": @"Rai\nRadio 3", @"url": @"http://b/3" }];
    CHECK_EQ([RTPlaylistParser m3uForStations:st], @"#EXTM3U\r\n#EXTINF:-1,Radio 24\r\nhttps://a/r24.mp3\r\n#EXTINF:-1,Rai Radio 3\r\nhttp://b/3\r\n");
    NSString *pls = [RTPlaylistParser plsForStations:st];
    CHECK([pls hasPrefix:@"[playlist]\r\nFile1=https://a/r24.mp3\r\nTitle1=Radio 24\r\nLength1=-1\r\n"]);
    CHECK([pls hasSuffix:@"NumberOfEntries=2\r\nVersion=2\r\n"]);
    CHECK_EQ(([RTPlaylistParser urlsFromData:D(pls) contentType:@"audio/x-scpls" baseURL:nil formatName:NULL]), (@[@"https://a/r24.mp3", @"http://b/3"]));
    CHECK_EQ(([RTPlaylistParser urlsFromData:D([RTPlaylistParser m3uForStations:st]) contentType:@"audio/x-mpegurl" baseURL:nil formatName:NULL]),
             (@[@"https://a/r24.mp3", @"http://b/3"]));
}

static void testBookmarks(void)
{
    NSString *json = @"[ {\"group\":\"Jazz\",\"image\":\"/tmp/j.png\",\"stations\":["
                      "{\"name\":\"A\",\"url\":\"http://a/x.pls\"},"
                      "{\"name\":\"B\",\"url\":\"http://b/y\",\"notifications\":false,\"direct\":true},"
                      "{\"name\":\"A\",\"url\":\"http://doppia\"}]},"
                      "{\"group\":\"root\",\"stations\":[{\"name\":\"R\",\"url\":\" http://r \"}]},"
                      "{\"group\":\"Vuoto\"} ]";
    NSString *error = nil;
    RTBookmarks *b = [RTBookmarks bookmarksWithData:D(json) error:&error];
    CHECK(b != nil);
    CHECK(error == nil);
    CHECK(b.groups.count == 3);
    CHECK([b stationCount] == 3);   // il doppione "A" viene scartato
    CHECK_EQ([b groupNamed:@"Jazz"].image, @"/tmp/j.png");
    CHECK([b groupNamed:@"root"].isRoot);
    CHECK(![b groupNamed:@"Jazz"].isRoot);
    CHECK_EQ([b stationNamed:@"A" inGroup:@"Jazz"].url, @"http://a/x.pls");
    CHECK([b stationNamed:@"A" inGroup:@"Jazz"].notifications);
    CHECK(![b stationNamed:@"A" inGroup:@"Jazz"].direct);
    CHECK(![b stationNamed:@"B" inGroup:@"Jazz"].notifications);
    CHECK([b stationNamed:@"B" inGroup:@"Jazz"].direct);
    CHECK_EQ([b stationNamed:@"R" inGroup:@"root"].url, @"http://r");
    CHECK([b stationNamed:@"R" inGroup:@"Jazz"] == nil);
    CHECK([b groupNamed:@"Vuoto"].stations.count == 0);

    error = nil;
    CHECK([RTBookmarks bookmarksWithData:D(@"[ {\"group\":\"x\", ") error:&error] == nil);
    CHECK([error containsString:@"JSON"]);
    error = nil;
    CHECK([RTBookmarks bookmarksWithData:D(@"{\"group\":\"x\"}") error:&error] == nil);
    CHECK(error.length > 0);
    error = nil;
    CHECK([RTBookmarks bookmarksWithData:D(@"[{\"stations\":[]}]") error:&error] == nil);
    CHECK([error containsString:@"group"]);
    error = nil;
    CHECK([RTBookmarks bookmarksWithData:D(@"[{\"group\":\"a\",\"stations\":[{\"name\":\"x\"}]}]") error:&error] == nil);
    CHECK([error containsString:@"url"]);
    error = nil;
    CHECK([RTBookmarks bookmarksWithData:D(@"[{\"group\":\"a\"},{\"group\":\"a\"}]") error:&error] == nil);
    CHECK([error containsString:@"due volte"]);
    CHECK([RTBookmarks bookmarksWithData:D(@"[]") error:NULL].groups.count == 0);
}

static void testBundledBookmarks(NSString *path)
{
    NSString *error = nil;
    RTBookmarks *b = [RTBookmarks bookmarksWithContentsOfFile:path error:&error];
    CHECK(b != nil);
    if (!b) fprintf(stderr, "  %s\n", error.UTF8String);
    CHECK([b stationCount] > 0);
}

static void testDirect(void)
{
    CHECK([RTPlaylistParser urlLooksDirect:@"http://x/stream.mp3"]);
    CHECK([RTPlaylistParser urlLooksDirect:@"https://x/a/b.AAC?token=1"]);
    CHECK([RTPlaylistParser urlLooksDirect:@"https://x/live/master.m3u8"]);
    CHECK(![RTPlaylistParser urlLooksDirect:@"http://x/listen.pls"]);
    CHECK(![RTPlaylistParser urlLooksDirect:@"http://x/stream"]);
    CHECK(![RTPlaylistParser urlLooksDirect:@"http://x/radio.m3u"]);

    CHECK([RTPlaylistParser contentTypeIsAudio:@"audio/mpeg"]);
    CHECK([RTPlaylistParser contentTypeIsAudio:@"audio/aacp; charset=x"]);
    CHECK([RTPlaylistParser contentTypeIsAudio:@"application/ogg"]);
    CHECK(![RTPlaylistParser contentTypeIsAudio:@"audio/x-mpegurl"]);
    CHECK(![RTPlaylistParser contentTypeIsAudio:@"audio/x-scpls"]);
    CHECK(![RTPlaylistParser contentTypeIsAudio:@"text/html"]);
    CHECK(![RTPlaylistParser contentTypeIsAudio:nil]);

    CHECK([RTPlaylistParser isHLSContentType:@"application/vnd.apple.mpegurl" data:D(@"")]);
    CHECK([RTPlaylistParser isHLSContentType:@"audio/x-mpegurl" data:D(@"#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=1\nlow.m3u8\n")]);
    CHECK(![RTPlaylistParser isHLSContentType:@"audio/x-mpegurl" data:D(@"#EXTM3U\nhttp://a/b\n")]);
}

static void testPLS(void)
{
    NSString *format = nil;
    NSArray *u = Parse(@"[playlist]\r\nNumberOfEntries=3\r\nFile1=http://s1.example.com:8000/\r\nTitle1=Uno\r\n"
                       "File2= http://s2.example.com/live \r\nfile3=relativo/stream\r\nFile4=http://s1.example.com:8000/\r\nVersion=2\r\n",
                       @"audio/x-scpls", &format);
    CHECK_EQ(format, @"PLS");
    CHECK_EQ(u, (@[@"http://s1.example.com:8000/", @"http://s2.example.com/live",
                   @"http://radio.example.com/liste/relativo/stream"]));
    // riconosciuta dal contenuto anche con tipo generico
    u = Parse(@"[Playlist]\nFile1=http://a/b\n", @"text/plain", &format);
    CHECK_EQ(format, @"PLS");
    CHECK_EQ(u, @[@"http://a/b"]);
    u = Parse(@"[playlist]\nNumberOfEntries=0\n", @"audio/x-scpls", NULL);
    CHECK(u != nil && u.count == 0);
}

static void testM3U(void)
{
    NSString *format = nil;
    NSArray *u = Parse(@"#EXTM3U\n#EXTINF:-1,Radio\nhttp://a.example.com/stream\n\n#commento\nhttps://b.example.com/x.aac\n",
                       @"audio/x-mpegurl", &format);
    CHECK_EQ(format, @"M3U");
    CHECK_EQ(u, (@[@"http://a.example.com/stream", @"https://b.example.com/x.aac"]));
    // elenco di URL con text/plain
    u = Parse(@"http://a/1\nhttp://a/2\n", @"text/plain", &format);
    CHECK_EQ(u, (@[@"http://a/1", @"http://a/2"]));
    // pagina HTML: non è una playlist
    CHECK(Parse(@"<!DOCTYPE html><html><body>ciao</body></html>", @"text/html", NULL) == nil);
    // tipo audio sconosciuto senza testo valido
    CHECK(Parse(@"ID3\x03 qualcosa", @"application/octet-stream", NULL) == nil);
    // dati binari
    unsigned char bin[] = {0xFF, 0xFB, 0x90, 0x00, 0x00, 0x41};
    CHECK([RTPlaylistParser urlsFromData:[NSData dataWithBytes:bin length:sizeof bin] contentType:@"text/plain"
                                 baseURL:nil formatName:NULL] == nil);
    // tipo non testuale e non dichiarato
    CHECK(Parse(@"http://a/1\n", @"image/png", NULL) == nil);
}

static void testASX(void)
{
    NSString *format = nil;
    NSArray *u = Parse(@"<ASX version=\"3.0\"><Entry><REF HREF=\"http://a.example.com/s?x=1&amp;y=2\"/></Entry>"
                       "<entry><ref href='mms://b.example.com/s' /></entry></ASX>", @"video/x-ms-asf", &format);
    CHECK_EQ(format, @"ASX");
    CHECK_EQ(u, (@[@"http://a.example.com/s?x=1&y=2", @"mms://b.example.com/s"]));
}

static void testXSPF(void)
{
    NSString *format = nil;
    NSArray *u = Parse(@"<?xml version=\"1.0\"?><playlist version=\"1\" xmlns=\"http://xspf.org/ns/0/\"><trackList>"
                       "<track><location>http://a.example.com/1</location></track>"
                       "<track><location>\n  http://a.example.com/2\n</location></track></trackList></playlist>",
                       @"application/xspf+xml", &format);
    CHECK_EQ(format, @"XSPF");
    CHECK_EQ(u, (@[@"http://a.example.com/1", @"http://a.example.com/2"]));
}

static void testTrackInfo(void)
{
    RTTrackInfo *t = [RTTrackInfo infoWithStreamTitle:@"Miles Davis - So What" split:YES];
    CHECK_EQ(t.artist, @"Miles Davis");
    CHECK_EQ(t.title, @"So What");
    CHECK_EQ(t.clipboardText, @"So What\nMiles Davis");

    t = [RTTrackInfo infoWithStreamTitle:@"Miles Davis - So What" split:NO];
    CHECK_EQ(t.title, @"Miles Davis - So What");
    CHECK_EQ(t.artist, @"");

    t = [RTTrackInfo infoWithStreamTitle:@"  Notiziario  " split:YES];
    CHECK_EQ(t.title, @"Notiziario");
    CHECK_EQ(t.artist, @"");
    CHECK_EQ(t.clipboardText, @"Notiziario");

    t = [RTTrackInfo infoWithStreamTitle:@"Artista - Brano - Remix" split:YES];
    CHECK_EQ(t.artist, @"Artista");
    CHECK_EQ(t.title, @"Brano - Remix");

    t = [RTTrackInfo infoWithStreamTitle:@" - " split:YES];
    CHECK(t.isEmpty);
    t = [RTTrackInfo infoWithStreamTitle:@"-" split:YES];
    CHECK(t.isEmpty);
    t = [RTTrackInfo infoWithStreamTitle:nil split:YES];
    CHECK(t.isEmpty);

    t = [RTTrackInfo infoWithStreamTitle:@"Adele - title=\"Hello\" text=\"Hello\" song_spot=\"M\"" split:YES];
    CHECK_EQ(t.artist, @"Adele");
    CHECK_EQ(t.title, @"Hello");

    CHECK([[RTTrackInfo infoWithTitle:@"a" artist:@"b"] isEqualToInfo:[RTTrackInfo infoWithTitle:@" a " artist:@"b"]]);
    CHECK(![[RTTrackInfo infoWithTitle:@"a" artist:@"b"] isEqualToInfo:[RTTrackInfo infoWithTitle:@"a" artist:@"c"]]);

    CHECK_EQ(RTTruncate(@"abcdef", 10), @"abcdef");
    CHECK_EQ(RTTruncate(@"abcdefghij", 5), @"abcd…");
    CHECK(RTTruncate(@"Città più lunga di così", 8).length == 8);
}

/// Stream ICY finto: [audio metaint][len][meta]... ; titles = un titolo per blocco ("" = blocco vuoto)
static NSData *IcyStream(NSUInteger metaint, NSArray<NSString *> *titles, NSStringEncoding enc)
{
    NSMutableData *d = [NSMutableData data];
    for (NSString *t in titles) {
        NSMutableData *audio = [NSMutableData dataWithLength:metaint];
        memset(audio.mutableBytes, 0xAB, metaint);
        [d appendData:audio];
        if (t.length == 0) {
            unsigned char zero = 0;
            [d appendBytes:&zero length:1];
            continue;
        }
        NSMutableData *meta = [[[NSString stringWithFormat:@"StreamTitle='%@';StreamUrl='';", t] dataUsingEncoding:enc] mutableCopy];
        NSUInteger blocks = (meta.length + 15) / 16;
        meta.length = blocks * 16;
        unsigned char len = (unsigned char)blocks;
        [d appendBytes:&len length:1];
        [d appendData:meta];
    }
    return d;
}

static void testIcy(void)
{
    NSArray *titles = @[@"Miles Davis - So What", @"", @"Mina - L'importante è finire", @"Mina - L'importante è finire"];
    NSData *stream = IcyStream(100, titles, NSUTF8StringEncoding);

    // tutto in un colpo
    RTIcyParser *p = [[RTIcyParser alloc] initWithMetaInterval:100];
    CHECK_EQ([p feed:stream], (@[@"Miles Davis - So What", @"Mina - L'importante è finire", @"Mina - L'importante è finire"]));

    // a pezzetti di 7 byte (i blocchi di rete tagliano ovunque)
    p = [[RTIcyParser alloc] initWithMetaInterval:100];
    NSMutableArray *found = [NSMutableArray array];
    for (NSUInteger i = 0; i < stream.length; i += 7) {
        [found addObjectsFromArray:[p feed:[stream subdataWithRange:NSMakeRange(i, MIN((NSUInteger)7, stream.length - i))]]];
    }
    CHECK(found.count == 3);
    CHECK_EQ(found.firstObject, @"Miles Davis - So What");

    // un byte alla volta
    p = [[RTIcyParser alloc] initWithMetaInterval:100];
    [found removeAllObjects];
    const unsigned char *b = stream.bytes;
    for (NSUInteger i = 0; i < stream.length; i++) [found addObjectsFromArray:[p feed:[NSData dataWithBytes:b + i length:1]]];
    CHECK(found.count == 3);

    // Latin-1
    p = [[RTIcyParser alloc] initWithMetaInterval:50];
    CHECK_EQ([p feed:IcyStream(50, @[@"Battiato - Centro di gravità"], NSISOLatin1StringEncoding)], @[@"Battiato - Centro di gravità"]);

    CHECK_EQ([RTIcyParser streamTitleFromMetadata:D(@"StreamTitle='';")], @"");
    CHECK_EQ([RTIcyParser streamTitleFromMetadata:D(@"StreamUrl='x';")], nil);
    CHECK_EQ([RTIcyParser streamTitleFromMetadata:D(@"StreamTitle='Senza fine")], @"Senza fine");
    CHECK_EQ([RTIcyParser streamTitleFromMetadata:D(@"streamtitle=\"A - B\";")], @"A - B");
}

static void testAddStation(void)
{
    NSString *json = @"[ {\"group\":\"Jazz\",\"image\":\"x.png\",\"extra\":7,\"stations\":[{\"name\":\"A\",\"url\":\"http://a/\",\"notifications\":false}]} ]";
    NSString *error = nil;

    // gruppo esistente: la stazione va in fondo, gli altri campi restano
    NSData *out = [RTBookmarks dataByAddingStation:@"Radio 105" url:@"http://icecast.unitedradio.it/Radio105.mp3"
                                           toGroup:@"Jazz" inData:D(json) error:&error];
    CHECK(out != nil);
    NSString *text = [[NSString alloc] initWithData:out encoding:NSUTF8StringEncoding];
    CHECK([text containsString:@"http://icecast.unitedradio.it/Radio105.mp3"]);   // niente "\/"
    CHECK(![text containsString:@"\\/"]);
    RTBookmarks *b = [RTBookmarks bookmarksWithData:out error:NULL];
    CHECK(b.groups.count == 1);
    CHECK([b groupNamed:@"Jazz"].stations.count == 2);
    CHECK_EQ([b groupNamed:@"Jazz"].stations.lastObject.name, @"Radio 105");
    CHECK(![b stationNamed:@"A" inGroup:@"Jazz"].notifications);
    CHECK_EQ([b groupNamed:@"Jazz"].image, @"x.png");
    NSArray *raw = [NSJSONSerialization JSONObjectWithData:out options:0 error:NULL];
    CHECK_EQ(raw[0][@"extra"], @7);

    // gruppo nuovo e gruppo root
    out = [RTBookmarks dataByAddingStation:@"Nuova" url:@"https://n/x" toGroup:@"Notizie" inData:out error:&error];
    out = [RTBookmarks dataByAddingStation:@"Sciolta" url:@"https://s/x" toGroup:@"root" inData:out error:&error];
    b = [RTBookmarks bookmarksWithData:out error:NULL];
    CHECK(b.groups.count == 3);
    CHECK_EQ([b stationNamed:@"Nuova" inGroup:@"Notizie"].url, @"https://n/x");
    CHECK([b groupNamed:@"root"].isRoot);

    // nome già presente nel gruppo
    error = nil;
    CHECK([RTBookmarks dataByAddingStation:@"A" url:@"http://b/" toGroup:@"Jazz" inData:out error:&error] == nil);
    CHECK([error containsString:@"già"]);
    // file non valido: non si tocca
    error = nil;
    CHECK([RTBookmarks dataByAddingStation:@"X" url:@"http://x/" toGroup:@"G" inData:D(@"[ {") error:&error] == nil);
    CHECK(error.length > 0);
    // campi vuoti
    CHECK([RTBookmarks dataByAddingStation:@"  " url:@"http://x/" toGroup:@"G" inData:D(@"[]") error:NULL] == nil);
    // file vuoto valido
    b = [RTBookmarks bookmarksWithData:[RTBookmarks dataByAddingStation:@"X" url:@"http://x/" toGroup:@"G" inData:D(@"[]") error:NULL] error:NULL];
    CHECK([b stationCount] == 1);
}

static void testStationName(void)
{
    CHECK_EQ([RTIcyParser stationNameFromHeader:@" Radio 105 "], @"Radio 105");
    CHECK_EQ([RTIcyParser stationNameFromHeader:@"no name"], nil);
    CHECK_EQ([RTIcyParser stationNameFromHeader:@"Unspecified"], nil);
    CHECK_EQ([RTIcyParser stationNameFromHeader:@""], nil);
    CHECK_EQ([RTIcyParser stationNameFromHeader:nil], nil);
    // UTF-8 letto come Latin-1
    NSString *mangled = [[NSString alloc] initWithData:[@"Radio Città" dataUsingEncoding:NSUTF8StringEncoding]
                                              encoding:NSISOLatin1StringEncoding];
    CHECK_EQ([RTIcyParser stationNameFromHeader:mangled], @"Radio Città");
    // Latin-1 vero: resta com'è
    CHECK_EQ([RTIcyParser stationNameFromHeader:@"Radio Città"], @"Radio Città");
}

static void testRadioBrowser(void)
{
    NSString *json = @"["
        "{\"name\":\" Radio 24 \",\"url\":\"http://x/listen.pls\",\"url_resolved\":\"http://x/stream\",\"countrycode\":\"it\",\"codec\":\"mp3\",\"bitrate\":128,\"tags\":\"news,talk\",\"votes\":50,\"hls\":0},"
        "{\"name\":\"Radio Ogg\",\"url\":\"http://o/\",\"url_resolved\":\"\",\"countrycode\":\"IT\",\"codec\":\"OGG\",\"bitrate\":0},"
        "{\"name\":\"Radio HLS\",\"url\":\"https://h/master.m3u8\",\"codec\":\"UNKNOWN\",\"hls\":1},"
        "{\"name\":\" Radio 24 \",\"url\":\"http://x/listen.pls\",\"url_resolved\":\"http://x/stream\"},"
        "{\"name\":\"Senza URL\",\"url\":\"\"},"
        "{\"name\":\"Altro schema\",\"url\":\"mms://m/\"},"
        "42 ]";
    [RTFoundStation setFFmpegAvailable:NO];   // senza ffmpeg: Ogg in fondo, non riproducibile
    NSArray<RTFoundStation *> *list = [RTRadioBrowser stationsFromJSON:D(json)];
    CHECK(list.count == 3);
    CHECK_EQ(list[0].name, @"Radio 24");
    CHECK_EQ(list[0].url, @"http://x/stream");
    CHECK_EQ(list[0].country, @"IT");
    CHECK_EQ(list[0].formatDescription, @"MP3 128 kbps");
    CHECK_EQ(list[0].tags, @"news, talk");
    CHECK(list[0].playable);
    CHECK_EQ(list[1].name, @"Radio HLS");          // le riproducibili prima
    CHECK_EQ(list[1].formatDescription, @"HLS");
    CHECK_EQ(list[2].name, @"Radio Ogg");          // non riproducibile in fondo
    CHECK(!list[2].playable);
    CHECK_EQ(list[2].url, @"http://o/");
    [RTFoundStation setFFmpegAvailable:YES];   // con ffmpeg: anche Ogg si può ascoltare
    CHECK(list[2].playable);
    [RTFoundStation setFFmpegAvailable:NO];
    CHECK([RTRadioBrowser stationsFromJSON:D(@"{}")] == nil);
    CHECK([RTRadioBrowser stationsFromJSON:D(@"[]")].count == 0);
}

static void testItalianExtras(void)
{
    // titoli Mediaset
    RTTrackInfo *t = [RTTrackInfo infoWithStreamTitle:@"PINGUINI TATTICI NUCLEARI~NELLA BORSA DI ANNA~REPLAY~2026~IT5LS2600016~184~2026-11-15T15:39:05~2026-11-15T15:39:05~R101" split:YES];
    CHECK_EQ(t.artist, @"Pinguini Tattici Nucleari");
    CHECK_EQ(t.title, @"Nella Borsa Di Anna");
    t = [RTTrackInfo infoWithStreamTitle:@"U2~SILENCIO~CARNAVAL DE LUZ~2026~~144~a~b~Virgin Radio" split:YES];
    CHECK_EQ(t.artist, @"U2");
    CHECK_EQ(t.title, @"Silencio");
    t = [RTTrackInfo infoWithStreamTitle:@"Make Someone Happy~Dianne Reeves~~1999~USBN29900060~440~2026-12-05T22:21:29~2026-12-05T22:26:32~Radio Monte Carlo Jazz~303.52~d3d9ca4a-7a00-472d-ad3b-f3c7c3abb91f" split:YES];
    CHECK_EQ(t.title, @"Make Someone Happy");
    CHECK_EQ(t.artist, @"Dianne Reeves");
    CHECK([[RTStationLogo knownLogoForURL:@"http://edge.radiomontecarlo.net/rmcweb001"] hasPrefix:@"https://img-api.cloud.mediaset.net/"]);
    CHECK_EQ([RTStationLogo knownLogoForURL:@"https://icy.unitedradio.it/rmcweb020"], [RTStationLogo knownLogoForURL:@"http://edge.radiomontecarlo.net/RMCWEB020"]);
    CHECK([RTStationLogo knownLogoForURL:@"https://icy.unitedradio.it/rmcweb024"] == nil);
    CHECK([RTStationLogo knownLogoForURL:@"http://icecast.unitedradio.it/RMC.mp3"] == nil);
    CHECK([[RTStationLogo knownLogoForURL:@"https://icestreaming.rai.it/6.mp3"] containsString:@"isoradio"]);
    CHECK([[RTStationLogo knownLogoForURL:@"https://mediapolis.rai.it/relinker/relinkerServlet.htm?cont=173875"] containsString:@"isoradio"]);
    CHECK([RTStationLogo knownLogoForURL:@"https://mediapolis.rai.it/relinker/relinkerServlet.htm?cont=1738750"] == nil);
    t = [RTTrackInfo infoWithStreamTitle:@"U2~SILENCIO~X~2026" split:NO];
    CHECK_EQ(t.title, @"U2 - Silencio");
    // maiuscole solo se tutto il testo è maiuscolo
    t = [RTTrackInfo infoWithStreamTitle:@"THE CLASH - ROCK THE CASBAH" split:YES];
    CHECK_EQ(t.artist, @"The Clash");
    CHECK_EQ(t.title, @"Rock The Casbah");
    t = [RTTrackInfo infoWithStreamTitle:@"AC/DC - Back In Black" split:YES];
    CHECK_EQ(t.title, @"Back In Black");

    // nomi tecnici dei server
    CHECK_EQ([RTIcyParser stationNameFromHeader:@"FM_VRG_mp3_radiomediaset"], nil);
    CHECK_EQ([RTIcyParser stationNameFromHeader:@"RadioFreccia"], @"RadioFreccia");

    // unione con il file dell'utente
    NSString *mine = @"[{\"group\":\"Rai\",\"stations\":[{\"name\":\"Radio Uno\",\"url\":\"http://icestreaming.rai.it/1.mp3\"}]}]";
    NSString *list = @"[{\"group\":\"Radio italiane\",\"stations\":[{\"name\":\"RTL 102.5\",\"url\":\"https://a/rtl\"}]},"
                      "{\"group\":\"Rai\",\"stations\":[{\"name\":\"Rai Radio 1\",\"url\":\"https://icestreaming.rai.it/1.mp3\"},"
                      "{\"name\":\"Rai Radio 2\",\"url\":\"https://icestreaming.rai.it/2.mp3\"}]}]";
    NSUInteger added = 99;
    NSString *error = nil;
    NSData *out = [RTBookmarks dataByMergingStations:[RTBookmarks bookmarksWithData:D(list) error:NULL]
                                            intoData:D(mine) added:&added error:&error];
    CHECK(out != nil);
    CHECK(added == 2);   // Rai Radio 1 c'è già (stesso indirizzo, anche se http e nome diverso)
    RTBookmarks *b = [RTBookmarks bookmarksWithData:out error:NULL];
    CHECK([b stationCount] == 3);
    CHECK_EQ([b stationNamed:@"Radio Uno" inGroup:@"Rai"].url, @"http://icestreaming.rai.it/1.mp3");
    CHECK([b stationNamed:@"Rai Radio 2" inGroup:@"Rai"] != nil);
    CHECK([b stationNamed:@"RTL 102.5" inGroup:@"Radio italiane"] != nil);
    // seconda volta: niente da aggiungere
    [RTBookmarks dataByMergingStations:[RTBookmarks bookmarksWithData:D(list) error:NULL] intoData:out added:&added error:NULL];
    CHECK(added == 0);
}

static void testBundledList(NSString *path)
{
    NSString *error = nil;
    RTBookmarks *b = [RTBookmarks bookmarksWithContentsOfFile:path error:&error];
    CHECK(b != nil);
    if (!b) fprintf(stderr, "  %s\n", error.UTF8String);
    CHECK([b stationCount] >= 15);
}

static void testDocument(void)
{
    NSString *json = @"[{\"group\":\"Jazz\",\"image\":\"j.png\",\"stations\":["
                      "{\"name\":\"A\",\"url\":\"http://a/\",\"notifications\":false},"
                      "{\"name\":\"B\",\"url\":\"http://b/\"}]},"
                      "{\"group\":\"Rock\",\"stations\":[{\"name\":\"C\",\"url\":\"http://c/\"}]},"
                      "{\"group\":\"root\",\"stations\":[]}]";
    NSString *error = nil;
    RTBookmarksDocument *doc = [RTBookmarksDocument documentWithData:D(json) error:&error];
    CHECK(doc != nil);
    CHECK(doc.groups.count == 3);
    RTDocGroup *jazz = doc.groups[0], *rock = doc.groups[1], *root = doc.groups[2];
    RTDocStation *a = jazz.stations[0], *b = jazz.stations[1], *c = rock.stations[0];
    CHECK(root.isRoot);
    CHECK_EQ([RTBookmarksDocument displayNameForGroup:root], @"(senza gruppo)");

    // rinomina e indirizzo
    CHECK([doc renameStation:a to:@"  Alfa "] == nil);
    CHECK_EQ(a.name, @"Alfa");
    CHECK([doc renameStation:b to:@"alfa"] != nil);           // doppione (maiuscole ignorate)
    CHECK([doc renameStation:b to:@""] != nil);
    CHECK([doc setURL:@"ftp://x" forStation:b] != nil);
    CHECK([doc setURL:@"https://b2/" forStation:b] == nil);
    CHECK([doc renameGroup:jazz to:@"Rock"] != nil);
    CHECK([doc renameGroup:jazz to:@"root"] != nil);
    CHECK([doc renameGroup:root to:@"X"] != nil);
    CHECK([doc renameGroup:jazz to:@"Jazz e blues"] == nil);

    // spostamenti
    CHECK([doc moveStation:b toGroup:jazz atIndex:0] == nil);
    CHECK(jazz.stations[0] == b);
    CHECK([doc moveStation:a toGroup:rock atIndex:0] == nil);
    CHECK(rock.stations[0] == a && rock.stations[1] == c && a.group == rock);
    CHECK([doc moveGroup:root toIndex:0] == nil);
    CHECK(doc.groups[0] == root);
    CHECK([doc moveGroup:root toIndex:99] == nil);
    CHECK(doc.groups.lastObject == root);

    // aggiunta ed eliminazione
    RTDocGroup *news = nil;
    CHECK([doc addGroupNamed:@"Notizie" atIndex:1 group:&news] == nil);
    CHECK(doc.groups[1] == news);
    CHECK([doc addGroupNamed:@"notizie" atIndex:0 group:NULL] != nil);
    RTDocStation *r24 = nil;
    CHECK([doc addStationNamed:@"Radio 24" url:@"http://r24/listen.pls" toGroup:news atIndex:0 station:&r24] == nil);
    CHECK([doc addStationNamed:@"Radio 24" url:@"http://r24/" toGroup:news atIndex:0 station:NULL] != nil);
    CHECK([doc addStationNamed:@"X" url:@"non un url" toGroup:news atIndex:0 station:NULL] != nil);
    CHECK([doc moveStation:c toGroup:news atIndex:5] == nil);   // indice oltre la fine: in fondo
    CHECK(news.stations.lastObject == c);
    CHECK([doc removeStation:a] == nil);
    CHECK([doc removeStation:a] != nil);
    CHECK([doc removeGroup:rock] == nil);
    CHECK([doc rootGroup] == root);

    // salvataggio: campi sconosciuti conservati, il risultato è un file valido
    NSData *out = [doc dataRepresentation];
    NSString *text = [[NSString alloc] initWithData:out encoding:NSUTF8StringEncoding];
    CHECK(![text containsString:@"\\/"]);
    RTBookmarks *bm = [RTBookmarks bookmarksWithData:out error:&error];
    CHECK(bm != nil);
    CHECK_EQ([bm groupNamed:@"Jazz e blues"].image, @"j.png");
    CHECK_EQ([bm stationNamed:@"B" inGroup:@"Jazz e blues"].url, @"https://b2/");
    CHECK_EQ([bm stationNamed:@"Radio 24" inGroup:@"Notizie"].url, @"http://r24/listen.pls");
    CHECK([bm stationNamed:@"C" inGroup:@"Notizie"] != nil);
    CHECK([bm groupNamed:@"Rock"] == nil);
    NSArray *names = [bm.groups valueForKey:@"name"];
    CHECK_EQ(names, (@[@"Jazz e blues", @"Notizie", @"root"]));

    // "root" creato se manca
    RTBookmarksDocument *empty = [RTBookmarksDocument documentWithData:D(@"[]") error:NULL];
    CHECK([empty rootGroup].isRoot && empty.groups.count == 1);
    // file non valido: niente editor
    CHECK([RTBookmarksDocument documentWithData:D(@"[{") error:&error] == nil);
}

static void testLoginItem(void)
{
    NSDictionary *p = [RTLoginItem agentPlistForAppPath:@"/Applications/RadioTray.app"];
    CHECK_EQ(p[@"ProgramArguments"], (@[@"/usr/bin/open", @"-g", @"/Applications/RadioTray.app"]));
    CHECK_EQ(p[@"RunAtLoad"], @YES);
    CHECK([[RTLoginItem agentPath] hasSuffix:@"Library/LaunchAgents/io.github.paselsoft.radiotray-mac.plist"]);
    // dal disco scaricato non si attiva (e non si scrive niente)
    NSString *problem = [RTLoginItem setEnabled:YES appPath:@"/Volumes/RadioTray/RadioTray.app"];
    CHECK(problem.length > 0);
}

static void testFavorites(void)
{
    RTFavoriteTracks *f = [RTFavoriteTracks tracksWithData:nil error:NULL];
    CHECK(f.tracks.count == 0);
    NSDate *d1 = [NSDate dateWithTimeIntervalSince1970:1700000000];
    NSDate *d2 = [NSDate dateWithTimeIntervalSince1970:1800000000];
    BOOL already = YES;
    RTFavoriteTrack *a = [f addTitle:@" Fresh Moods " artist:@"Divent" station:@"SomaFM Groove Salad" date:d1 alreadyPresent:&already];
    CHECK(!already);
    CHECK_EQ(a.title, @"Fresh Moods");
    CHECK_EQ(a.displayText, @"Fresh Moods – Divent");
    CHECK_EQ(a.searchText, @"Divent Fresh Moods");
    [f addTitle:@"fresh moods" artist:@"DIVENT" station:@"Altra" date:d2 alreadyPresent:&already];
    CHECK(already);                       // stesso brano, maiuscole diverse
    CHECK(f.tracks.count == 1);
    [f addTitle:@"Questa insostenibile leggerezza dell'essere" artist:@"Antonello Venditti" station:@"Radio Monte Carlo"
           date:d2 alreadyPresent:NULL];
    [f addTitle:@"" artist:@"Solo Artista" station:@"Radio Città" date:d1 alreadyPresent:NULL];
    CHECK(f.tracks.count == 3);
    CHECK_EQ(f.tracks[2].title, @"Solo Artista");
    CHECK([f trackWithTitle:@"FRESH MOODS" artist:@"divent"] == a);

    // salvataggio e rilettura
    NSData *data = [f dataRepresentation];
    RTFavoriteTracks *g = [RTFavoriteTracks tracksWithData:data error:NULL];
    CHECK(g.tracks.count == 3);
    CHECK_EQ(g.tracks[1].artist, @"Antonello Venditti");
    CHECK(fabs([g.tracks[0].added timeIntervalSinceDate:d1]) < 1);
    CHECK([RTFavoriteTracks tracksWithData:D(@"{}") error:NULL] == nil);

    // stazioni, ricerca (maiuscole e accenti ignorati, più parole), filtro, ordinamento
    CHECK_EQ([g stations], (@[@"Radio Città", @"Radio Monte Carlo", @"SomaFM Groove Salad"]));
    NSArray *byDate = @[[NSSortDescriptor sortDescriptorWithKey:@"added" ascending:NO]];
    CHECK([g tracksMatching:@"" station:nil sortDescriptors:byDate].count == 3);
    CHECK_EQ([g tracksMatching:@"" station:nil sortDescriptors:byDate].firstObject.artist, @"Antonello Venditti");
    CHECK([g tracksMatching:@"citta" station:nil sortDescriptors:@[]].count == 1);
    CHECK([g tracksMatching:@"venditti leggerezza" station:nil sortDescriptors:@[]].count == 1);
    CHECK([g tracksMatching:@"venditti divent" station:nil sortDescriptors:@[]].count == 0);
    CHECK([g tracksMatching:nil station:@"SomaFM Groove Salad" sortDescriptors:@[]].count == 1);
    NSArray *byTitle = @[[NSSortDescriptor sortDescriptorWithKey:@"title" ascending:YES selector:@selector(localizedStandardCompare:)]];
    CHECK_EQ([g tracksMatching:nil station:nil sortDescriptors:byTitle].firstObject.title, @"Fresh Moods");

    // eliminazione
    [g removeTracks:@[g.tracks[0]]];
    CHECK(g.tracks.count == 2);

    // CSV: intestazione, virgolette raddoppiate, separatore ";"
    RTFavoriteTracks *h = [RTFavoriteTracks new];
    [h addTitle:@"Il \"mio\" brano" artist:@"A; B" station:@"S" date:d1 alreadyPresent:NULL];
    NSData *csvData = [RTFavoriteTracks csvForTracks:h.tracks];
    // BOM UTF-8 (EF BB BF) all'inizio del file: la lettura come testo lo toglie, quindi si controllano i byte
    const unsigned char *bom = csvData.bytes;
    CHECK(csvData.length > 3 && bom[0] == 0xEF && bom[1] == 0xBB && bom[2] == 0xBF);
    NSString *csv = [[NSString alloc] initWithData:[csvData subdataWithRange:NSMakeRange(3, csvData.length - 3)]
                                          encoding:NSUTF8StringEncoding];
    CHECK([csv hasPrefix:@"Titolo;Artista;Stazione;Aggiunto il\r\n"]);
    CHECK([csv containsString:@"\"Il \"\"mio\"\" brano\";\"A; B\";\"S\";"]);

    // ricerche sul web
    RTFavoriteTrack *t = h.tracks[0];
    t.title = @"Città";
    t.artist = @"Mina & Celentano";
    NSString *yt = [RTFavoriteTracks searchURLForTrack:t site:RTTrackSearchYouTube].absoluteString;
    CHECK([yt hasPrefix:@"https://www.youtube.com/results?search_query=Mina"]);
    CHECK([yt containsString:@"%26"]);   // la "&" non spezza la ricerca
    CHECK([[RTFavoriteTracks searchURLForTrack:t site:RTTrackSearchAppleMusic].absoluteString hasPrefix:@"https://music.apple.com/it/search?term="]);
    NSString *sp = [RTFavoriteTracks searchURLForTrack:t site:RTTrackSearchSpotify].absoluteString;
    CHECK([sp hasPrefix:@"https://open.spotify.com/search/Mina%20"]);
    CHECK([[RTFavoriteTracks searchURLForTrack:t site:RTTrackSearchYouTubeMusic].absoluteString
           hasPrefix:@"https://music.youtube.com/search?q=Mina%20%26%20Celentano%20Citt%C3%A0"]);
}

static void testHistoryAndUpdates(void)
{
    RTFavoriteTracks *h = [RTFavoriteTracks new];
    NSDate *d = [NSDate date];
    CHECK([h recordTitle:@"A" artist:@"X" station:@"S1" date:d limit:3]);
    CHECK(![h recordTitle:@"a" artist:@"x" station:@"S1" date:d limit:3]);   // uguale all'ultimo: niente
    CHECK([h recordTitle:@"B" artist:@"Y" station:@"S1" date:d limit:3]);
    CHECK([h recordTitle:@"A" artist:@"X" station:@"S2" date:d limit:3]);    // torna: spostato in fondo
    CHECK(h.tracks.count == 2);
    CHECK_EQ(h.tracks.lastObject.station, @"S2");
    [h recordTitle:@"C" artist:@"" station:@"S" date:d limit:3];
    [h recordTitle:@"D" artist:@"" station:@"S" date:d limit:3];
    CHECK(h.tracks.count == 3);                                              // limite
    CHECK_EQ(h.tracks.firstObject.title, @"A");
    CHECK(![h recordTitle:@"" artist:@"" station:@"S" date:d limit:3]);
    [h removeAllTracks];
    CHECK(h.tracks.count == 0);

    CHECK([RTUpdateChecker version:@"1.2.0" isNewerThan:@"1.1.0"]);
    CHECK([RTUpdateChecker version:@"v1.10.0" isNewerThan:@"1.9.2"]);
    CHECK([RTUpdateChecker version:@"1.1.1" isNewerThan:@"1.1"]);
    CHECK(![RTUpdateChecker version:@"1.1.0" isNewerThan:@"1.1.0"]);
    CHECK(![RTUpdateChecker version:@"1.0.9" isNewerThan:@"1.1.0"]);
    CHECK(![RTUpdateChecker version:@"1.1" isNewerThan:@"1.1.0"]);
    NSDictionary *r = [RTUpdateChecker releaseFromJSON:D(@"{\"tag_name\":\"v1.3.0\",\"html_url\":\"https://github.com/x/y/releases/tag/v1.3.0\",\"draft\":false,\"prerelease\":false}")];
    CHECK_EQ(r[@"version"], @"1.3.0");
    CHECK_EQ(r[@"url"], @"https://github.com/x/y/releases/tag/v1.3.0");
    CHECK([RTUpdateChecker releaseFromJSON:D(@"{\"tag_name\":\"v2\",\"html_url\":\"u\",\"prerelease\":true}")] == nil);
    CHECK([RTUpdateChecker releaseFromJSON:D(@"{\"message\":\"Not Found\"}")] == nil);
    CHECK([RTUpdateChecker releaseFromJSON:D(@"[]")] == nil);
    CHECK(r[@"dmg"] == nil);
    NSString *hex = @"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
    NSDictionary *r2 = [RTUpdateChecker releaseFromJSON:D(@"{\"tag_name\":\"v1.23.0\",\"html_url\":\"https://github.com/x\",\"assets\":["
        "{\"name\":\"RadioTray-Windows-0.10.0.zip\",\"browser_download_url\":\"https://github.com/w.zip\",\"digest\":\"sha256:00\"},"
        "{\"name\":\"RadioTray-1.23.0.dmg\",\"size\":3,\"browser_download_url\":\"https://github.com/m.dmg\","
        "\"digest\":\"sha256:BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD\"}]}")];
    CHECK_EQ(r2[@"dmg"], @"https://github.com/m.dmg");
    CHECK_EQ(r2[@"sha256"], hex);
    CHECK([r2[@"size"] longLongValue] == 3);
    NSDictionary *r3 = [RTUpdateChecker releaseFromJSON:D(@"{\"tag_name\":\"v1.23.0\",\"html_url\":\"u\",\"assets\":["
        "{\"name\":\"RadioTray-1.23.0.dmg\",\"browser_download_url\":\"https://github.com/m.dmg\"}]}")];
    CHECK(r3 != nil && r3[@"dmg"] == nil);   // senza impronta non si installa
    CHECK([RTUpdateChecker sha256FromDigest:@"sha1:abc"] == nil);
    CHECK([RTUpdateChecker sha256FromDigest:nil] == nil);
    NSString *tmp = [NSTemporaryDirectory() stringByAppendingPathComponent:@"rt-sha-test.txt"];
    [@"abc" writeToFile:tmp atomically:YES encoding:NSUTF8StringEncoding error:NULL];
    CHECK_EQ([RTUpdateChecker sha256OfFileAtPath:tmp], hex);
    [[NSFileManager defaultManager] removeItemAtPath:tmp error:NULL];
}

static NSDate *Day(NSInteger y, NSInteger m, NSInteger d, NSInteger h, NSInteger min, NSCalendar *cal)
{
    NSDateComponents *c = [NSDateComponents new];
    c.year = y; c.month = m; c.day = d; c.hour = h; c.minute = min;
    return [cal dateFromComponents:c];
}

static void testAlarmAndArtwork(void)
{
    NSCalendar *cal = [[NSCalendar alloc] initWithCalendarIdentifier:NSCalendarIdentifierGregorian];
    cal.timeZone = [NSTimeZone timeZoneWithName:@"Europe/Rome"];
    // lunedì 16 novembre 2026
    NSDate *mon0729 = Day(2026, 11, 16, 7, 29, cal), *mon0730 = Day(2026, 11, 16, 7, 30, cal);
    NSDate *mon0740 = Day(2026, 11, 16, 7, 40, cal), *mon0741 = Day(2026, 11, 16, 7, 41, cal);
    NSDate *sat0730 = Day(2026, 11, 21, 7, 30, cal);
    NSInteger t = 7 * 60 + 30;
    CHECK(![RTAlarm shouldFireAt:mon0729 minutes:t days:RTAlarmWeekdays lastFired:nil calendar:cal]);
    CHECK([RTAlarm shouldFireAt:mon0730 minutes:t days:RTAlarmWeekdays lastFired:nil calendar:cal]);
    CHECK([RTAlarm shouldFireAt:mon0740 minutes:t days:RTAlarmWeekdays lastFired:nil calendar:cal]);    // Mac appena sveglio
    CHECK(![RTAlarm shouldFireAt:mon0741 minutes:t days:RTAlarmWeekdays lastFired:nil calendar:cal]);   // troppo tardi
    CHECK(![RTAlarm shouldFireAt:mon0740 minutes:t days:RTAlarmWeekdays lastFired:mon0730 calendar:cal]); // già suonata oggi
    CHECK([RTAlarm shouldFireAt:mon0730 minutes:t days:RTAlarmWeekdays lastFired:Day(2026, 11, 13, 7, 30, cal) calendar:cal]);
    CHECK(![RTAlarm shouldFireAt:sat0730 minutes:t days:RTAlarmWeekdays lastFired:nil calendar:cal]);   // sabato escluso
    CHECK([RTAlarm shouldFireAt:sat0730 minutes:t days:RTAlarmSaturday | RTAlarmSunday lastFired:nil calendar:cal]);
    CHECK_EQ([RTAlarm nextFireAfter:mon0730 minutes:t days:RTAlarmWeekdays calendar:cal], Day(2026, 11, 17, 7, 30, cal));
    CHECK_EQ([RTAlarm nextFireAfter:mon0729 minutes:t days:RTAlarmWeekdays calendar:cal], mon0730);
    CHECK_EQ([RTAlarm nextFireAfter:Day(2026, 11, 20, 8, 0, cal) minutes:t days:RTAlarmWeekdays calendar:cal], Day(2026, 11, 23, 7, 30, cal));
    CHECK([RTAlarm nextFireAfter:mon0729 minutes:t days:0 calendar:cal] == nil);
    CHECK_EQ([RTAlarm describeDays:RTAlarmWeekdays], @"Lu–Ve");
    CHECK_EQ([RTAlarm describeDays:RTAlarmEveryDay], @"Tutti i giorni");
    CHECK_EQ([RTAlarm describeDays:RTAlarmMonday | RTAlarmWednesday | RTAlarmFriday], @"Lu, Me, Ve");
    CHECK_EQ([RTAlarm describeMinutes:7 * 60 + 5], @"07:05");

    CHECK_EQ([RTArtwork normalized:@"Città & Mina!"], @"cittamina");
    NSString *json = @"{\"results\":["
        "{\"artistName\":\"Altro\",\"trackName\":\"Fresh Moods\",\"artworkUrl100\":\"https://a/1/100x100bb.jpg\"},"
        "{\"artistName\":\"Divent\",\"trackName\":\"Altro brano\",\"artworkUrl100\":\"https://a/2/100x100bb.jpg\"},"
        "{\"artistName\":\"Divent\",\"trackName\":\"Fresh Moods (Radio Edit)\",\"artworkUrl100\":\"https://a/3/100x100bb.jpg\"}]}";
    CHECK_EQ([RTArtwork artworkURLFromJSON:D(json) title:@"Fresh Moods" artist:@"Divent"], @"https://a/3/600x600bb.jpg");
    // solo l'artista giusto, anche se il titolo non corrisponde
    CHECK_EQ([RTArtwork artworkURLFromJSON:D(json) title:@"Sconosciuto" artist:@"DIVENT"], @"https://a/2/600x600bb.jpg");
    // artista diverso: nessuna copertina (meglio niente che sbagliata)
    CHECK([RTArtwork artworkURLFromJSON:D(json) title:@"Fresh Moods" artist:@"Nessuno"] == nil);
    // "Mina & Celentano" accetta "Mina"
    NSString *mina = @"{\"results\":[{\"artistName\":\"Mina\",\"trackName\":\"Acqua e sale\",\"artworkUrl100\":\"https://m/100x100bb.jpg\"}]}";
    CHECK_EQ([RTArtwork artworkURLFromJSON:D(mina) title:@"Acqua e sale" artist:@"Mina & Celentano"], @"https://m/600x600bb.jpg");
    CHECK([RTArtwork artworkURLFromJSON:D(@"{}") title:@"a" artist:@"b"] == nil);
}

static void testBackup(void)
{
    RTBackupContents *c = [RTBackupContents new];
    c.bookmarks = D(@"[{\"group\":\"Jazz\",\"stations\":[{\"name\":\"A\",\"url\":\"http://a/x\"}]}]");
    RTFavoriteTracks *f = [RTFavoriteTracks new];
    [f addTitle:@"Brano" artist:@"Artista" station:@"A" date:[NSDate dateWithTimeIntervalSince1970:1800000000] alreadyPresent:NULL];
    c.favorites = [f dataRepresentation];
    c.history = nil;
    c.settings = [RTBackup exportableSettings:@{ @"volume-level": @70, @"notifications": @YES,
                                                 @"listening-seconds": @{ @"Jazz\nA": @3600 },
                                                 @"last-update-check": [NSDate date],          // data: esclusa
                                                 @"NSWindow Frame Stazioni": @"0 0 100 100",    // di sistema: esclusa
                                                 @"alarm-last-fired": @"x" }];
    CHECK(c.settings.count == 3);
    CHECK_EQ(c.settings[@"volume-level"], @70);
    c.appVersion = @"1.4.0";
    c.created = [NSDate dateWithTimeIntervalSince1970:1800000000];

    NSData *data = [RTBackup dataForContents:c];
    NSString *text = [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding];
    CHECK([text containsString:@"\"format\" : \"radiotray-mac-backup\""]);
    CHECK([text containsString:@"http://a/x"]);

    NSString *error = nil;
    RTBackupContents *back = [RTBackup contentsFromData:data error:&error];
    CHECK(back != nil);
    CHECK([[RTBookmarks bookmarksWithData:back.bookmarks error:NULL] stationCount] == 1);
    CHECK_EQ([RTFavoriteTracks tracksWithData:back.favorites error:NULL].tracks.firstObject.artist, @"Artista");
    CHECK(back.history == nil);
    CHECK_EQ(back.settings[@"listening-seconds"][@"Jazz\nA"], @3600);
    CHECK_EQ(back.appVersion, @"1.4.0");
    CHECK(fabs([back.created timeIntervalSince1970] - 1800000000) < 1);

    CHECK([RTBackup contentsFromData:D(@"{\"a\":1}") error:&error] == nil);
    CHECK([error containsString:@"non è un backup"]);
    CHECK([RTBackup contentsFromData:D(@"{\"format\":\"radiotray-mac-backup\",\"version\":9}") error:&error] == nil);
    CHECK([error containsString:@"più recente"]);
    CHECK([RTBackup contentsFromData:D(@"{\"format\":\"radiotray-mac-backup\",\"version\":1,\"bookmarks\":{}}") error:&error] == nil);

    // copie datate: si tengono le ultime 2
    NSString *dir = [NSTemporaryDirectory() stringByAppendingPathComponent:[NSUUID UUID].UUIDString];
    for (int day = 1; day <= 4; day++) {
        CHECK([RTBackup writeBackup:data toFolder:dir keep:2 date:[NSDate dateWithTimeIntervalSince1970:1800000000 + day * 86400]] == nil);
    }
    NSArray *files = [[[NSFileManager defaultManager] contentsOfDirectoryAtPath:dir error:NULL] sortedArrayUsingSelector:@selector(compare:)];
    CHECK(files.count == 3);   // RadioTray-backup.json + 2 copie datate
    CHECK([files containsObject:@"RadioTray-backup.json"]);
    [[NSFileManager defaultManager] removeItemAtPath:dir error:NULL];
}


static RTRemoteRequest *Req(NSString *text)
{
    BOOL invalid = NO;
    return [RTRemoteRequest requestFromData:D(text) invalid:&invalid];
}

static void testRemote(void)
{
    // codice di sicurezza
    NSString *t1 = [RTRemote generateToken], *t2 = [RTRemote generateToken];
    CHECK(t1.length == 12);
    CHECK(![t1 isEqualToString:t2]);
    CHECK([t1 rangeOfCharacterFromSet:[[NSCharacterSet characterSetWithCharactersInString:@"abcdefghijkmnpqrstuvwxyz23456789"] invertedSet]].location == NSNotFound);
    CHECK([RTRemote token:@"abc123def456" matches:@"abc123def456"]);
    CHECK(![RTRemote token:@"abc123def457" matches:@"abc123def456"]);
    CHECK(![RTRemote token:@"abc" matches:@"abc123def456"]);
    CHECK(![RTRemote token:@"" matches:@""]);
    CHECK(![RTRemote token:nil matches:@"abc"]);

    // solo la rete di casa
    for (NSString *a in @[@"192.168.1.20", @"10.0.0.5", @"172.16.3.4", @"172.31.255.1", @"169.254.10.1", @"127.0.0.1",
                          @"::1", @"fe80::1c2b:3aff:fe4d:5e6f", @"fe80::1%en0", @"fd12:3456::1", @"::ffff:192.168.0.10"]) {
        CHECK([RTRemote isLocalAddressString:a]);
    }
    for (NSString *a in @[@"8.8.8.8", @"172.32.0.1", @"172.15.0.1", @"192.169.0.1", @"2a00:1450:4002::200e", @"::ffff:8.8.8.8",
                          @"", @"pippo", @"300.1.1.1"]) {
        CHECK(![RTRemote isLocalAddressString:a]);
    }

    // lettura delle richieste
    BOOL invalid = NO;
    CHECK([RTRemoteRequest requestFromData:D(@"GET /t/x/ HTTP/1.1\r\nHost: imac") invalid:&invalid] == nil && !invalid);   // incompleta
    CHECK([RTRemoteRequest requestFromData:D(@"CIAO\r\n\r\n") invalid:&invalid] == nil && invalid);
    CHECK([RTRemoteRequest requestFromData:D(@"GET pippo HTTP/1.1\r\n\r\n") invalid:&invalid] == nil && invalid);
    CHECK([RTRemoteRequest requestFromData:D(@"POST /t/x/api/cmd HTTP/1.1\r\nContent-Length: 99999\r\n\r\n") invalid:&invalid] == nil && invalid);
    CHECK([RTRemoteRequest requestFromData:D(@"POST /t/x/api/cmd HTTP/1.1\r\nContent-Length: 5\r\n\r\nab") invalid:&invalid] == nil && !invalid);   // corpo a metà
    NSMutableData *big = [D(@"GET /") mutableCopy];
    big.length = 20000;
    CHECK([RTRemoteRequest requestFromData:big invalid:&invalid] == nil && invalid);
    RTRemoteRequest *r = Req(@"POST /t/abc123def456/api/cmd?do=play&group=Radio%20italiane&station=RTL%20102.5 HTTP/1.1\r\nContent-Length: 0\r\n\r\n");
    CHECK(r != nil);
    CHECK_EQ(r.method, @"POST");
    CHECK_EQ(r.path, @"/t/abc123def456/api/cmd");
    CHECK_EQ(r.query[@"group"], @"Radio italiane");
    CHECK_EQ(r.query[@"station"], @"RTL 102.5");

    // scelta della risposta
    NSString *tok = @"abc123def456";
    CHECK([RTRemote routeForRequest:r token:tok] == RTRemoteRouteCommand);
    CHECK([RTRemote routeForRequest:r token:@"altrocodice1"] == RTRemoteRouteForbidden);
    CHECK([RTRemote routeForRequest:Req(@"GET /t/abc123def456/ HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRoutePage);
    CHECK([RTRemote routeForRequest:Req(@"GET /t/abc123def456 HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteRedirect);
    CHECK([RTRemote routeForRequest:Req(@"GET /t/abc123def456/api/state HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteState);
    CHECK([RTRemote routeForRequest:Req(@"GET /t/abc123def456/api/stations HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteStations);
    CHECK([RTRemote routeForRequest:Req(@"GET /t/abc123def456/api/recent HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteRecent);
    CHECK([RTRemote routeForRequest:Req(@"GET /t/abc123def456/img/cover?v=1 HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteCover);
    CHECK([RTRemote routeForRequest:Req(@"GET /t/abc123def456/img/logo?group=a&station=b HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteLogo);
    CHECK([RTRemote routeForRequest:Req(@"GET /t/abc123def456/icon.png HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteIcon);
    CHECK([RTRemote routeForRequest:Req(@"GET /t/abc123def456/api/cmd?do=toggle HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteNotFound);   // i comandi solo con POST
    CHECK([RTRemote routeForRequest:Req(@"GET / HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteNotFound);
    CHECK([RTRemote routeForRequest:Req(@"GET /t/abc123def456/../../etc HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteNotFound);
    CHECK([RTRemote routeForRequest:Req(@"GET /t//api/state HTTP/1.1\r\n\r\n") token:tok] == RTRemoteRouteForbidden);
    CHECK_EQ([RTRemote addressForHost:@"iMac-di-Paolo.local" token:tok], @"http://iMac-di-Paolo.local:8765/t/abc123def456/");
    CHECK_EQ([RTRemote addressForHost:@"fe80::1" token:tok], @"http://[fe80::1]:8765/t/abc123def456/");

    // comandi
    NSDictionary *c = [RTRemote commandFromRequest:r];
    CHECK_EQ(c[@"action"], @"play");
    CHECK_EQ(c[@"station"], @"RTL 102.5");
    CHECK_EQ([RTRemote commandFromRequest:Req(@"POST /t/x/api/cmd?do=toggle HTTP/1.1\r\n\r\n")][@"action"], @"toggle");
    CHECK_EQ([RTRemote commandFromRequest:Req(@"POST /t/x/api/cmd?do=volume&value=150 HTTP/1.1\r\n\r\n")][@"value"], @"100");
    CHECK_EQ([RTRemote commandFromRequest:Req(@"POST /t/x/api/cmd?do=volume&value=-3 HTTP/1.1\r\n\r\n")][@"value"], @"0");
    CHECK([RTRemote commandFromRequest:Req(@"POST /t/x/api/cmd?do=volume&value=alto HTTP/1.1\r\n\r\n")] == nil);
    CHECK([RTRemote commandFromRequest:Req(@"POST /t/x/api/cmd?do=play&group=a HTTP/1.1\r\n\r\n")] == nil);
    CHECK([RTRemote commandFromRequest:Req(@"POST /t/x/api/cmd?do=rm HTTP/1.1\r\n\r\n")] == nil);
    CHECK([RTRemote commandFromRequest:Req(@"POST /t/x/api/cmd HTTP/1.1\r\n\r\n")] == nil);
    CHECK_EQ([RTRemote commandFromRequest:Req(@"POST /t/x/api/cmd?do=favorite-recent&title=Azzurro&artist=Celentano HTTP/1.1\r\n\r\n")][@"artist"], @"Celentano");
    CHECK([RTRemote commandFromRequest:Req(@"POST /t/x/api/cmd?do=favorite-recent HTTP/1.1\r\n\r\n")] == nil);

    // JSON delle stazioni e dei recenti
    RTBookmarks *b = [RTBookmarks bookmarksWithData:D(@"[{\"group\":\"Jazz\",\"stations\":[{\"name\":\"A\",\"url\":\"http://a\"},{\"name\":\"B\",\"url\":\"http://b\"}]},"
                                                       "{\"group\":\"root\",\"stations\":[{\"name\":\"R\",\"url\":\"http://r\"}]},{\"group\":\"Vuoto\"}]") error:NULL];
    NSDictionary *st = [RTRemote stationsJSONForBookmarks:b mostPlayed:@[@[@"Jazz", @"B"], @[@"Jazz", @"Sparita"]] currentGroup:@"Jazz" currentStation:@"B"];
    NSArray *groups = st[@"groups"];
    CHECK(groups.count == 3);   // Più ascoltate, Jazz, Stazioni (il gruppo vuoto no)
    CHECK_EQ(groups[0][@"name"], @"Più ascoltate");
    CHECK([groups[0][@"stations"] count] == 1);   // la stazione sparita dall'elenco non c'è
    CHECK_EQ(groups[1][@"name"], @"Jazz");
    CHECK_EQ(groups[1][@"stations"][1][@"current"], @YES);
    CHECK_EQ(groups[1][@"stations"][0][@"current"], @NO);
    CHECK_EQ(groups[2][@"name"], @"Stazioni");
    CHECK_EQ(groups[2][@"stations"][0][@"group"], @"root");
    CHECK([NSJSONSerialization isValidJSONObject:st]);
    CHECK([[RTRemote stationsJSONForBookmarks:b mostPlayed:@[] currentGroup:nil currentStation:nil][@"groups"] count] == 2);

    RTFavoriteTracks *h = [RTFavoriteTracks new], *fav = [RTFavoriteTracks new];
    for (int i = 0; i < 25; i++) {
        [h recordTitle:[NSString stringWithFormat:@"Brano %d", i] artist:@"Artista" station:@"A" date:[NSDate dateWithTimeIntervalSince1970:1800000000 + i * 60] limit:50];
    }
    [fav addTitle:@"Brano 24" artist:@"Artista" station:@"A" date:[NSDate date] alreadyPresent:NULL];
    NSArray *recent = [RTRemote recentJSONForHistory:h favorites:fav limit:20][@"tracks"];
    CHECK(recent.count == 20);
    CHECK_EQ(recent[0][@"title"], @"Brano 24");   // il più nuovo per primo
    CHECK_EQ(recent[0][@"favorite"], @YES);
    CHECK_EQ(recent[1][@"favorite"], @NO);
    CHECK([recent[0][@"time"] length] == 5);

    // risposte HTTP
    NSString *resp = [[NSString alloc] initWithData:[RTRemote JSONResponse:@{ @"a": @1 }] encoding:NSUTF8StringEncoding];
    CHECK([resp hasPrefix:@"HTTP/1.1 200 OK\r\n"]);
    CHECK([resp containsString:@"Content-Type: application/json; charset=utf-8\r\n"]);
    CHECK([resp containsString:@"Content-Length: 7\r\n"]);
    CHECK([resp containsString:@"Cache-Control: no-store\r\n"]);
    CHECK([resp containsString:@"Referrer-Policy: no-referrer\r\n"]);
    CHECK([resp hasSuffix:@"\r\n\r\n{\"a\":1}"]);
    resp = [[NSString alloc] initWithData:[RTRemote redirectTo:@"/t/x/"] encoding:NSUTF8StringEncoding];
    CHECK([resp hasPrefix:@"HTTP/1.1 301 "]);
    CHECK([resp containsString:@"Location: /t/x/\r\n"]);

    // il codice del telecomando non va nei backup
    CHECK(([RTBackup exportableSettings:@{ @"remote-token": @"abc", @"remote-control": @YES }][@"remote-token"] == nil));
    CHECK_EQ([RTBackup exportableSettings:@{ @"remote-control": @YES }][@"remote-control"], @YES);
    CHECK(([RTBackup exportableSettings:@{ @"sync-enabled": @YES, @"sync-gist-id": @"x" }].count == 0));
}

static void testPodcastLibrary(void)
{
    NSString *json = @"{\"podcasts\":[{\"id\":\"p1\",\"title\":\"Digitalia\",\"image\":\"https://d/i.jpg\",\"episodes\":["
        "{\"id\":\"e1\",\"title\":\"Vecchia\",\"date\":\"2026-11-30T10:00:00Z\",\"duration\":3600,\"url\":\"https://d/1.mp3\"},"
        "{\"id\":\"e2\",\"title\":\"Nuova\",\"date\":\"2026-12-07T10:00:00Z\",\"url\":\"https://d/2.mp3\",\"link\":\"https://d/2\"},"
        "{\"id\":\"\",\"title\":\"Senza id\",\"url\":\"https://d/3.mp3\"}]},{\"title\":\"Senza id\"},"
        "{\"id\":\"p2\",\"title\":\"EasyApple\",\"episodes\":[{\"id\":\"e5\",\"title\":\"Mezzo\",\"date\":\"2026-12-05T10:00:00Z\",\"url\":\"https://e/5.mp3\"}]}]}";
    NSArray *shows = [RTPodcastLibrary showsFromData:[json dataUsingEncoding:NSUTF8StringEncoding]];
    CHECK(shows.count == 2);
    NSArray *eps = shows[0][@"episodes"];
    CHECK(eps.count == 2);
    CHECK_EQ(eps[0][@"id"], @"e2");
    CHECK_EQ(eps[0][@"podcast"], @"Digitalia");
    CHECK_EQ(eps[0][@"podcastImage"], @"https://d/i.jpg");
    CHECK_EQ(eps[0][@"link"], @"https://d/2");
    CHECK([eps[1][@"duration"] doubleValue] == 3600);
    CHECK([RTPodcastLibrary showsFromData:[@"<html>" dataUsingEncoding:NSUTF8StringEncoding]] == nil);
    CHECK_EQ([RTPodcastLibrary episodeWithId:@"e5" in:shows][@"title"], @"Mezzo");

    RTPodcastState *st = [RTPodcastState new];
    NSDate *now = [NSDate dateWithTimeIntervalSince1970:1796731200];   // 2026-12-08 12:00 UTC
    NSArray *latest = [RTPodcastLibrary latestIn:shows state:st max:2];
    CHECK(latest.count == 2 && [latest[0][@"id"] isEqualToString:@"e2"] && [latest[1][@"id"] isEqualToString:@"e5"]);
    CHECK([RTPodcastLibrary isNew:eps[0] state:st now:now]);
    CHECK(![RTPodcastLibrary isNew:eps[1] state:st now:now]);
    [st setPosition:750 duration:0 of:@"e5" now:1000];
    CHECK([st positionOf:@"e5"] == 750);
    NSTimeZone *rome = [NSTimeZone timeZoneWithName:@"Europe/Rome"];
    NSDictionary *e5 = [RTPodcastLibrary episodeWithId:@"e5" in:shows];
    CHECK([[RTPodcastLibrary labelFor:e5 state:st now:now withPodcast:YES timeZone:rome] hasPrefix:@"EasyApple · "]);
    CHECK([[RTPodcastLibrary labelFor:e5 state:st now:now withPodcast:NO timeZone:rome] hasSuffix:@"(riprendi da 12:30)"]);
    [st setPosition:3 duration:0 of:@"e5" now:1100];
    CHECK([st positionOf:@"e5"] == 750);
    [st toggleQueue:@"e1" now:2000];
    [st toggleQueue:@"e2" now:2001];
    CHECK_EQ([st nextInQueueAfter:@"e1"], @"e2");
    CHECK_EQ([st nextInQueueAfter:@"zz"], @"e1");
    CHECK([st nextInQueueAfter:@"e2"] == nil);
    [st setPosition:3590 duration:3600 of:@"e1" now:3000];
    CHECK([st isDone:@"e1"] && ![st inQueue:@"e1"] && [st positionOf:@"e1"] == 0);
    CHECK([[RTPodcastLibrary labelFor:eps[1] state:st now:now withPodcast:NO timeZone:rome] hasPrefix:@"✓ "]);

    NSString *site = @"{\"pos\":{\"e9\":{\"s\":100,\"t\":5000,\"d\":1800}},\"done\":{\"e8\":4000},\"queue\":[\"e9\",\"e9\"],\"queueAt\":4500,"
                      "\"added\":[{\"key\":\"apple:1\",\"title\":\"AppStories\"}],\"addedAt\":42}";
    RTPodcastState *remote = [RTPodcastState stateFromData:[site dataUsingEncoding:NSUTF8StringEncoding]];
    CHECK([remote positionOf:@"e9"] == 100);
    CHECK_EQ(remote.queue, (@[@"e9"]));
    RTPodcastState *again = [RTPodcastState stateFromData:[remote dataRepresentation]];
    CHECK([again isSameAs:remote]);
    CHECK([[[NSString alloc] initWithData:[again dataRepresentation] encoding:NSUTF8StringEncoding] containsString:@"AppStories"]);
    CHECK([RTPodcastState stateFromData:[@"non json" dataUsingEncoding:NSUTF8StringEncoding]].positions.count == 0);

    RTPodcastState *local = [RTPodcastState new];
    [local setPosition:200 duration:1800 of:@"e9" now:6000];
    [local setPosition:50 duration:0 of:@"e8" now:4500];
    local.done[@"e7"] = @100;
    local.queue = [@[@"e7"] mutableCopy];
    local.queueAt = 1000;
    RTPodcastState *m = [RTPodcastState merge:local with:remote];
    CHECK([m positionOf:@"e9"] == 200);
    CHECK(![m isDone:@"e8"] && [m positionOf:@"e8"] == 50);
    CHECK([m isDone:@"e7"]);
    CHECK_EQ(m.queue, (@[@"e9"]));
    CHECK(m.addedAt == 42);
    NSString *addedJSON = @"{\"added\":[{\"key\":\"a1438\",\"source\":\"apple\",\"id\":1438,\"title\":\"AppStories\",\"image\":\"https://a/i.jpg\"},"
                           "{\"key\":\"s99\",\"source\":\"spreaker\",\"id\":99,\"title\":\"Spr\"},{\"key\":\"x\",\"source\":\"altro\",\"id\":1,\"title\":\"No\"}],\"addedAt\":5}";
    NSArray *addedShows = [RTPodcastLibrary addedShowsIn:[RTPodcastState stateFromData:[addedJSON dataUsingEncoding:NSUTF8StringEncoding]]];
    CHECK(addedShows.count == 2);
    CHECK_EQ(addedShows[0][@"remoteId"], @"1438");
    CHECK_EQ(addedShows[0][@"show"][@"id"], @"a1438");
    CHECK([[RTPodcastLibrary addedEpisodesURLForSource:@"apple" remoteId:@"1438"] containsString:@"lookup?id=1438&entity=podcastEpisode"]);
    CHECK_EQ([RTPodcastLibrary addedEpisodesURLForSource:@"spreaker" remoteId:@"99"], @"https://api.spreaker.com/v2/shows/99/episodes?limit=30");
    NSString *appleJSON = @"{\"results\":[{\"wrapperType\":\"track\",\"collectionId\":1438},"
        "{\"wrapperType\":\"podcastEpisode\",\"trackId\":7001,\"trackName\":\"Vecchia\",\"episodeUrl\":\"https://a/1.mp3\",\"releaseDate\":\"2026-11-30T10:00:00Z\",\"trackTimeMillis\":3600000},"
        "{\"wrapperType\":\"podcastEpisode\",\"trackId\":7002,\"trackName\":\"Nuova\",\"episodeUrl\":\"https://a/2.mp3\",\"releaseDate\":\"2026-12-07T10:00:00Z\",\"trackViewUrl\":\"https://p/2\"}]}";
    NSArray *apple = [RTPodcastLibrary episodesFromApple:[appleJSON dataUsingEncoding:NSUTF8StringEncoding] show:addedShows[0][@"show"]];
    CHECK(apple.count == 2);
    CHECK_EQ(apple[0][@"id"], @"a7002");
    CHECK_EQ(apple[0][@"podcast"], @"AppStories");
    CHECK_EQ(apple[0][@"link"], @"https://p/2");
    CHECK([apple[1][@"duration"] doubleValue] == 3600);
    NSString *sprJSON = @"{\"response\":{\"items\":[{\"episode_id\":55,\"title\":\"Uno\",\"playback_url\":\"https://s/55.mp3\","
        "\"published_at\":\"2026-12-01 08:30:00\",\"duration\":125000,\"image_url\":\"https://s/i.jpg\"}]}}";
    NSArray *spr = [RTPodcastLibrary episodesFromSpreaker:[sprJSON dataUsingEncoding:NSUTF8StringEncoding] show:addedShows[1][@"show"]];
    CHECK(spr.count == 1);
    CHECK_EQ(spr[0][@"id"], @"s55");
    CHECK_EQ(spr[0][@"date"], [NSDate dateWithTimeIntervalSince1970:1796113800]);
    CHECK([spr[0][@"duration"] doubleValue] == 125);
    CHECK([RTPodcastLibrary episodesFromApple:[@"<html>" dataUsingEncoding:NSUTF8StringEncoding] show:addedShows[0][@"show"]] == nil);

    RTPodcastState *older = [RTPodcastState new];
    [older setPosition:60 duration:0 of:@"e1" now:10];
    older.done[@"e1"] = @20;
    CHECK([[RTPodcastState merge:older with:[RTPodcastState new]] isDone:@"e1"]);
}

static void testSeriesLibrary(void)
{
    NSString *catalog = @"{\"titles\":{\"marefuori\":{\"kind\":\"serie\",\"title\":\"Mare fuori\",\"image\":\"/dl/img/m.jpg\",\"blocks\":["
        "{\"name\":\"Episodi\",\"sets\":[{\"path\":\"/programmi/marefuori/ContentSet-1.json\"},{\"path\":\"/programmi/marefuori/ContentSet-2.json\"}]},"
        "{\"name\":\"Extra\",\"sets\":[{\"path\":\"/programmi/marefuori/ContentSet-x.json\"}]}]},"
        "\"report\":{\"kind\":\"programmi\",\"title\":\"Report\",\"blocks\":[{\"name\":\"Inchieste\",\"sets\":[{\"path\":\"/programmi/report/ContentSet-i.json\"}]},"
        "{\"name\":\"Puntate\",\"sets\":[{\"path\":\"/programmi/report/ContentSet-p1.json\"},{\"path\":\"/programmi/report/ContentSet-p0.json\"}]}]},\"vuoto\":{\"title\":\"\"}}}";
    NSDictionary *titles = [RTSeriesLibrary titlesFromCatalog:[catalog dataUsingEncoding:NSUTF8StringEncoding]];
    CHECK(titles.count == 2);
    CHECK_EQ(titles[@"marefuori"][@"sets"], (@[@"/programmi/marefuori/ContentSet-1.json", @"/programmi/marefuori/ContentSet-2.json"]));
    CHECK_EQ(titles[@"report"][@"sets"], (@[@"/programmi/report/ContentSet-p1.json"]));
    CHECK([RTSeriesLibrary titlesFromCatalog:[@"<html>" dataUsingEncoding:NSUTF8StringEncoding]] == nil);
    NSString *set = @"{\"items\":[{\"id\":\"ContentItem-a1\",\"season\":\"6\",\"episode\":\"1\",\"episode_title\":\"La legge\",\"name\":\"Mare fuori - S6E1\","
        "\"duration_in_minutes\":\"69 min\",\"weblink\":\"/video/2026/02/Mare-fuori-a1.html\",\"images\":{\"landscape\":\"/dl/img/a1.jpg\"}},"
        "{\"id\":\"ContentItem-a2\",\"name\":\"Puntata del 6/12\",\"path_id\":\"/video/2026/12/Report-a2.json\"},{\"id\":\"ContentItem-a3\"}]}";
    NSArray *eps = [RTSeriesLibrary episodesFromSet:[set dataUsingEncoding:NSUTF8StringEncoding] titleId:@"marefuori"];
    CHECK(eps.count == 2);
    CHECK_EQ(eps[0][@"id"], @"a1");
    CHECK_EQ(eps[0][@"label"], @"S6 E1 · La legge");
    CHECK_EQ(eps[0][@"url"], @"https://www.raiplay.it/video/2026/02/Mare-fuori-a1.html");
    CHECK_EQ(eps[0][@"image"], @"https://www.raiplay.it/resizegd/400x-/dl/img/a1.jpg");
    CHECK_EQ(eps[1][@"url"], @"https://www.raiplay.it/video/2026/12/Report-a2.html");
    NSString *json = @"{\"follow\":{\"marefuori\":{\"on\":true,\"t\":10},\"report\":{\"on\":false,\"t\":5}},\"seen\":{\"a1\":{\"on\":true,\"t\":7}}}";
    RTSeriesState *st = [RTSeriesState stateFromData:[json dataUsingEncoding:NSUTF8StringEncoding]];
    CHECK([st isFollowing:@"marefuori"] && ![st isFollowing:@"report"]);
    CHECK_EQ([st followed], (@[@"marefuori"]));
    NSArray *list = @[@{ @"id": @"a1" }, @{ @"id": @"a2" }, @{ @"id": @"a3" }];
    CHECK_EQ([RTSeriesLibrary nextIn:list title:titles[@"marefuori"] state:st][@"id"], @"a2");
    [st setSeen:@"a3" on:YES now:20];
    CHECK_EQ([RTSeriesLibrary nextIn:list title:titles[@"marefuori"] state:st][@"id"], @"a2");
    CHECK_EQ([RTSeriesLibrary nextIn:list title:titles[@"report"] state:st][@"id"], @"a2");
    [st setSeen:@"a2" on:YES now:21];
    CHECK([RTSeriesLibrary nextIn:list title:titles[@"marefuori"] state:st] == nil);
    CHECK([[RTSeriesState stateFromData:[st dataRepresentation]] isSameAs:st]);
    CHECK([[[NSString alloc] initWithData:[st dataRepresentation] encoding:NSUTF8StringEncoding] containsString:@"\"on\":true"]);
    RTSeriesState *other = [RTSeriesState stateFromData:[@"{\"follow\":{\"marefuori\":{\"on\":false,\"t\":30}},\"seen\":{\"a1\":{\"on\":false,\"t\":1}}}" dataUsingEncoding:NSUTF8StringEncoding]];
    RTSeriesState *m = [RTSeriesState merge:st with:other];
    CHECK(![m isFollowing:@"marefuori"]);
    CHECK([m isSeen:@"a1"]);
    CHECK([[RTSeriesState merge:other with:st] isSameAs:m]);
}

static void testRadioDial(void)
{
    CHECK_EQ([RTRadioDial styleForSetting:@"radio"], @"radio");
    CHECK_EQ([RTRadioDial styleForSetting:@"radio-dark"], @"radio-dark");
    CHECK([RTRadioDial styleForSetting:@"auto"] == nil && [RTRadioDial styleForSetting:nil] == nil && [RTRadioDial styleForSetting:@"radio-x"] == nil);
    CHECK([RTSkin skinForSetting:@"radio" date:[NSDate date] calendar:[NSCalendar currentCalendar]] == nil);
    for (NSNumber *dark in @[@NO, @YES]) {
        NSDictionary<NSString *, NSString *> *c = [RTRadioDial colorsDark:dark.boolValue];
        CHECK([RTSkin contrastBetween:c[@"ink"] and:c[@"glass"]] >= 7);
        CHECK([RTSkin contrastBetween:c[@"soft"] and:c[@"glass"]] >= 4.5);
        CHECK([RTSkin contrastBetween:c[@"needle"] and:c[@"glass"]] >= 3);
        CHECK([RTSkin contrastBetween:c[@"key"] and:c[@"knob2"]] >= 4.5);
        CHECK([RTSkin contrastBetween:c[@"badge"] and:c[@"wood2"]] >= 4.5);
    }
    CHECK_EQ([RTRadioDial shortName:@"Radio 105"], @"Radio 105");
    CHECK_EQ([RTRadioDial shortName:@"Radio Monte Carlo"], @"Monte Carlo");
    CHECK_EQ([RTRadioDial shortName:@"RDS 100% Grandi Successi"], @"RDS 100%");
    CHECK_EQ([RTRadioDial shortName:@"Supercalifragilistic"], @"Supercalifrag…");
    CHECK_EQ([RTRadioDial shortName:@""], @"");
    CHECK(NSEqualRanges([RTRadioDial rangeForCount:5 current:4 visible:13], NSMakeRange(0, 5)));
    CHECK(NSEqualRanges([RTRadioDial rangeForCount:40 current:20 visible:13], NSMakeRange(14, 13)));
    CHECK(NSEqualRanges([RTRadioDial rangeForCount:40 current:1 visible:13], NSMakeRange(0, 13)));
    CHECK(NSEqualRanges([RTRadioDial rangeForCount:40 current:39 visible:13], NSMakeRange(27, 13)));
    CHECK(NSEqualRanges([RTRadioDial rangeForCount:40 current:NSNotFound visible:13], NSMakeRange(0, 13)));
    CHECK(NSEqualRanges([RTRadioDial rangeForCount:0 current:NSNotFound visible:13], NSMakeRange(0, 0)));
    // la riga del programma: prima perde l'orario, poi i nomi, mai i minuti che mancano
    NSString *showLine = @"con Carlo Genta e Pierluigi Pardo · 17:05–19:00 · mancano 2 min";
    CHECK_EQ([RTRadioDial fitLine:showLine fits:^BOOL(NSString *s) { return s.length <= 80; }], showLine);
    CHECK_EQ([RTRadioDial fitLine:showLine fits:^BOOL(NSString *s) { return s.length <= 55; }], @"con Carlo Genta e Pierluigi Pardo · mancano 2 min");
    CHECK_EQ([RTRadioDial fitLine:showLine fits:^BOOL(NSString *s) { return s.length <= 32; }], @"con Carlo Genta… · mancano 2 min");
    CHECK_EQ([RTRadioDial fitLine:showLine fits:^BOOL(NSString *s) { return s.length <= 14; }], @"mancano 2 min");
    // la riga della stazione perde solo la qualità audio, e solo se non ci sta
    NSString *smallLine = @"FM 103.5 · A seguire alle 20:00: GR · Giornale Radio";
    for (NSString *q in @[@" · AAC 48 kbps", @" · AAC · 48 kbps", @" · 48 kbps", @" · HE-AAC · 48 kbps", @" · AAC+ 48 kbps"]) {
        NSString *full = [smallLine stringByAppendingString:q];
        CHECK_EQ([RTRadioDial fitStation:full fits:^BOOL(NSString *s) { return YES; }], full);
        CHECK_EQ([RTRadioDial fitStation:full fits:^BOOL(NSString *s) { return NO; }], smallLine);
    }
    // un nome che tocca appena la lancetta si scosta di qualche punto, se c'è posto
    CHECK([RTRadioDial nudgeForCenter:100 half:25 needle:128 room:20] == -2);
    CHECK([RTRadioDial nudgeForCenter:156 half:27 needle:128 room:20] == 4);
    CHECK([RTRadioDial nudgeForCenter:156 half:27 needle:128 room:3] == 0);
    CHECK([RTRadioDial nudgeForCenter:156 half:60 needle:128 room:99] == 0);
    CHECK([RTRadioDial nudgeForCenter:128 half:25 needle:128 room:99] == 0);
    CHECK_EQ([RTRadioDial fitLine:@"Un artista dal nome molto lungo" fits:^BOOL(NSString *s) { return s.length <= 10; }], @"Un artista dal nome molto lungo");
}

static void testSkins(void)
{
    NSArray<RTSkin *> *all = [RTSkin allSkins];
    CHECK(all.count == 12);
    for (RTSkin *k in all) {
        // testi sempre leggibili: almeno 4,5:1
        CHECK([RTSkin contrastBetween:k.text and:k.background] >= 4.5);
        CHECK([RTSkin contrastBetween:k.muted and:k.background] >= 4.5);
        CHECK([RTSkin contrastBetween:k.accentText and:k.accent] >= 4.5);
        CHECK([RTSkin contrastBetween:k.buttonText and:k.button] >= 4.5);
    }
    CHECK_EQ(all[0].name, @"Gennaio");
    CHECK(all[11].dark && !all[0].dark);
    NSCalendar *cal = [NSCalendar calendarWithIdentifier:NSCalendarIdentifierGregorian];
    cal.timeZone = [NSTimeZone timeZoneForSecondsFromGMT:0];
    NSDate *dec = [NSDate dateWithTimeIntervalSince1970:1796200000];   // 2026-12-02
    CHECK_EQ([RTSkin skinForSetting:@"auto" date:dec calendar:cal].name, @"Dicembre");
    CHECK_EQ([RTSkin skinForSetting:nil date:dec calendar:cal].name, @"Dicembre");
    CHECK([RTSkin skinForSetting:@"classic" date:dec calendar:cal] == nil);
    CHECK_EQ([RTSkin skinForSetting:@"4" date:dec calendar:cal].name, @"Aprile");
    CHECK_EQ([RTSkin skinForSetting:@"13" date:dec calendar:cal].name, @"Dicembre");
    CHECK([RTSkin contrastBetween:@"#000000" and:@"#FFFFFF"] > 20.9);
    // stessi colori della versione Windows
    CHECK_EQ(all[6].accent, @"#C24A28");
}

// --- 1.27: sincronizzazione delle stazioni (stessi casi di windows/RadioTray.Tests) ---
static NSArray *syncDoc(NSString *json)
{
    NSData *d = [[json stringByReplacingOccurrencesOfString:@"'" withString:@"\""] dataUsingEncoding:NSUTF8StringEncoding];
    return [NSJSONSerialization JSONObjectWithData:d options:0 error:NULL];
}

static NSString *syncOutline(NSArray *doc)
{
    NSMutableArray *groups = [NSMutableArray array];
    for (NSDictionary *g in doc) {
        NSMutableArray *names = [NSMutableArray array];
        for (NSDictionary *s in g[@"stations"])
            [names addObject:[s[@"name"] stringByAppendingString:[s[@"url"] hasSuffix:@"2"] ? @"*" : @""]];
        [groups addObject:[NSString stringWithFormat:@"%@:%@", g[@"group"], [names componentsJoinedByString:@","]]];
    }
    return [groups componentsJoinedByString:@" | "];
}

static void testBookmarksSync(void)
{
    NSArray *b = syncDoc(@"[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2a'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:b remote:b localWins:YES]), @"Rai:R1,R2 | Jazz:J");
    NSArray *l = syncDoc(@"[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R1b','url':'http://r/1b'},{'name':'R2','url':'http://r/2a'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
    NSArray *r = syncDoc(@"[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2a'},{'name':'R3','url':'http://r/3'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:l remote:r localWins:YES]), @"Rai:R1,R1b,R2,R3 | Jazz:J");
    NSArray *rDel = syncDoc(@"[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:b remote:rDel localWins:YES]), @"Rai:R1 | Jazz:J");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:rDel remote:b localWins:YES]), @"Rai:R1 | Jazz:J");
    NSArray *rMod = syncDoc(@"[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:rDel remote:rMod localWins:YES]), @"Rai:R1,R2* | Jazz:J");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:b remote:rMod localWins:YES]), @"Rai:R1,R2* | Jazz:J");
    NSArray *lMod = syncDoc(@"[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2b'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:lMod remote:rMod localWins:YES]), @"Rai:R1,R2 | Jazz:J");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:lMod remote:rMod localWins:NO]), @"Rai:R1,R2* | Jazz:J");
    NSArray *lNoJazz = syncDoc(@"[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2a'}]}]");
    NSArray *rJazz = syncDoc(@"[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2a'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'},{'name':'K','url':'http://k'}]}]");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:lNoJazz remote:rJazz localWins:YES]), @"Rai:R1,R2 | Jazz:K");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:lNoJazz remote:b localWins:YES]), @"Rai:R1,R2");
    NSArray *lOrder = syncDoc(@"[{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]},{'group':'Rai','stations':[{'name':'R2','url':'http://r/2a'},{'name':'R1','url':'http://r/1'}]}]");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:lOrder remote:r localWins:YES]), @"Jazz:J | Rai:R2,R3,R1");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:l remote:lOrder localWins:YES]), @"Jazz:J | Rai:R2,R1,R1b");
    NSArray *lMove = syncDoc(@"[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'},{'name':'R2','url':'http://r/2a'}]}]");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:lMove remote:b localWins:YES]), @"Rai:R1 | Jazz:J,R2");
    NSArray *rNew = syncDoc(@"[{'group':'Rai','stations':[{'name':'R1','url':'http://r/1'},{'name':'R2','url':'http://r/2a'}]},{'group':'Nuovo','stations':[{'name':'N','url':'http://n'}]},{'group':'Jazz','stations':[{'name':'J','url':'http://j'}]}]");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:b local:b remote:rNew localWins:YES]), @"Rai:R1,R2 | Nuovo:N | Jazz:J");
    // prima sincronizzazione
    NSArray *pc = syncDoc(@"[{'group':'Rai','stations':[{'name':'Rai Radio 1','url':'https://r/1'}]},{'group':'Ufficio','stations':[{'name':'U','url':'http://u'}]}]");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:nil local:pc remote:b localWins:YES]), @"Rai:Rai Radio 1,R2 | Jazz:J | Ufficio:U");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:nil local:@[] remote:b localWins:YES]), @"Rai:R1,R2 | Jazz:J");
    CHECK_EQ(syncOutline([RTBookmarksSync mergeBase:nil local:b remote:@[] localWins:YES]), @"Rai:R1,R2 | Jazz:J");
    // loghi locali
    NSArray *withImg = syncDoc(@"[{'group':'Rai','image':'/Users/x/loghi/rai.png','stations':[{'name':'R1','url':'http://r/1','image':'/Users/x/loghi/1.jpg'},{'name':'R2','url':'http://r/2a','image':'https://r/logo.png'}]},{'group':'Jazz','image':null,'stations':[{'name':'J','url':'http://j'}]}]");
    NSString *shared = [RTBookmarksSync canonical:[RTBookmarksSync sharedList:withImg]];
    CHECK(![shared containsString:@"loghi"]);
    CHECK([shared containsString:@"logo.png"]);
    NSArray *back = [RTBookmarksSync list:[RTBookmarksSync mergeBase:b local:withImg remote:rMod localWins:YES] withLocalImagesFrom:withImg];
    CHECK([[RTBookmarksSync canonical:back] containsString:@"1.jpg"]);
    CHECK([[RTBookmarksSync canonical:back] containsString:@"rai.png"]);
    CHECK([RTBookmarksSync sameList:syncDoc(@"[{'stations':[{'url':'http://a','name':'A'}],'group':'G'}]") as:syncDoc(@"[{'group':'G','stations':[{'name':'A','url':'http://a'}]}]")]);
    CHECK([RTBookmarksSync isLocalImage:@"/x.png"] && ![RTBookmarksSync isLocalImage:@"https://x/y.png"] && ![RTBookmarksSync isLocalImage:nil]);
    // riepilogo
    CHECK_EQ([RTBookmarksSync describeChangesFrom:b to:l], @"1 stazione nuova");
    CHECK_EQ([RTBookmarksSync describeChangesFrom:b to:rDel], @"1 eliminata");
    CHECK_EQ([RTBookmarksSync describeChangesFrom:b to:rMod], @"1 modificata");
    CHECK_EQ([RTBookmarksSync describeChangesFrom:b to:lOrder], @"elenco riordinato");
    CHECK([RTBookmarksSync describeChangesFrom:b to:b] == nil);
    // Gist
    NSDictionary *gist = [RTBookmarksSync gistFromJSON:[@"{\"id\":\"abc\",\"html_url\":\"https://gist.github.com/abc\",\"updated_at\":\"2026-12-05T10:00:00Z\",\"files\":{\"radiotray-bookmarks.json\":{\"content\":\"[]\",\"raw_url\":\"https://raw/x\",\"truncated\":false}}}" dataUsingEncoding:NSUTF8StringEncoding]];
    CHECK_EQ(gist[@"id"], @"abc");
    CHECK_EQ(gist[@"content"], @"[]");
    CHECK(![gist[@"truncated"] boolValue]);
    CHECK_EQ(@([[RTBookmarksSync dateFromISO:gist[@"updated_at"]] timeIntervalSince1970]), @1796464800);
    CHECK([RTBookmarksSync gistFromJSON:[@"{\"id\":\"x\",\"files\":{\"a.txt\":{}}}" dataUsingEncoding:NSUTF8StringEncoding]][@"content"] == nil);
    CHECK_EQ([RTBookmarksSync gistIdInList:[@"[{\"id\":\"1\",\"files\":{\"a.txt\":{}}},{\"id\":\"2\",\"files\":{\"radiotray-bookmarks.json\":{}}}]" dataUsingEncoding:NSUTF8StringEncoding]], @"2");
    // 1.36.0: brani preferiti nel secondo file del Gist (anche un Gist creato dal sito, con solo i brani)
    CHECK_EQ([RTBookmarksSync gistIdInList:[@"[{\"id\":\"2\",\"files\":{\"radiotray-brani.json\":{}}},{\"id\":\"3\",\"files\":{\"radiotray-bookmarks.json\":{}}}]" dataUsingEncoding:NSUTF8StringEncoding]], @"3");
    CHECK_EQ([RTBookmarksSync gistIdInList:[@"[{\"id\":\"2\",\"files\":{\"radiotray-brani.json\":{}}}]" dataUsingEncoding:NSUTF8StringEncoding]], @"2");
    {
        NSDictionary *g = [RTBookmarksSync gistFromJSON:[@"{\"id\":\"abc\",\"files\":{\"radiotray-brani.json\":{\"content\":\"[]\",\"raw_url\":\"https://r/b\"}}}" dataUsingEncoding:NSUTF8StringEncoding]];
        CHECK(g[@"content"] == nil);
        CHECK_EQ(g[@"tracks_content"], @"[]");
        NSDictionary *tb = [NSJSONSerialization JSONObjectWithData:[RTBookmarksSync gistBody:nil tracks:@"[1]" create:NO] options:0 error:NULL];
        CHECK(tb[@"files"][@"radiotray-brani.json"] != nil && tb[@"files"][@"radiotray-bookmarks.json"] == nil);
        RTFavoriteTracks *(^L)(NSString *) = ^RTFavoriteTracks *(NSString *json) { return [RTFavoriteTracks tracksWithData:[json dataUsingEncoding:NSUTF8StringEncoding] error:NULL]; };
        RTFavoriteTracks *base = L(@"[{\"title\":\"A\",\"artist\":\"X\"},{\"title\":\"B\",\"artist\":\"Y\"}]");
        RTFavoriteTracks *local = L(@"[{\"title\":\"A\",\"artist\":\"X\"},{\"title\":\"C\",\"artist\":\"Z\",\"station\":\"RDS\"}]");
        RTFavoriteTracks *remote = L(@"[{\"title\":\"a\",\"artist\":\"x\"},{\"title\":\"B\",\"artist\":\"Y\"},{\"title\":\"D\",\"artist\":\"W\"}]");
        RTFavoriteTracks *m = [RTFavoriteTracks syncMergeBase:base local:local remote:remote];
        CHECK_EQ([m.tracks valueForKey:@"title"], (@[@"A", @"C", @"D"]));
        CHECK_EQ(m.tracks[1].station, @"RDS");
        m = [RTFavoriteTracks syncMergeBase:nil local:local remote:remote];
        CHECK_EQ([m.tracks valueForKey:@"title"], (@[@"A", @"C", @"B", @"D"]));
        m = [RTFavoriteTracks syncMergeBase:base local:base remote:L(@"[{\"title\":\"B\",\"artist\":\"Y\"}]")];
        CHECK_EQ([m.tracks valueForKey:@"title"], (@[@"B"]));
        CHECK([m sameTracksAs:L(@"[{\"title\":\"b\",\"artist\":\"y\"}]")]);
        CHECK(![m sameTracksAs:base]);
    }
    NSDictionary *body = [NSJSONSerialization JSONObjectWithData:[RTBookmarksSync gistBody:@"[1]" create:YES] options:0 error:NULL];
    CHECK_EQ(body[@"public"], @NO);
    CHECK_EQ(body[@"files"][RTSyncGistFileName][@"content"], @"[1]");
    CHECK([[RTBookmarksSync apiErrorForStatus:401 body:nil] containsString:@"non è valida"]);
    CHECK([[RTBookmarksSync apiErrorForStatus:403 body:[@"{\"message\":\"API rate limit exceeded\"}" dataUsingEncoding:NSUTF8StringEncoding]] containsString:@"aspettare"]);
}

// --- 1.28: SomaFM, Xiph e sito della stazione (stessi casi di windows/RadioTray.Tests) ---
static NSData *utf8(NSString *s) { return [s dataUsingEncoding:NSUTF8StringEncoding]; }

static void testDirectories(void)
{
    [RTFoundStation setFFmpegAvailable:NO];
    NSString *soma = @"{\"channels\":[{\"id\":\"groovesalad\",\"title\":\"Groove Salad\",\"description\":\"A nicely chilled plate of ambient beats.\",\"genre\":\"ambient|electronica\","
                      "\"playlists\":[{\"url\":\"https://api.somafm.com/groovesalad64.pls\",\"format\":\"aacp\",\"quality\":\"high\"},"
                      "{\"url\":\"https://api.somafm.com/groovesalad130.pls\",\"format\":\"aac\",\"quality\":\"highest\"},"
                      "{\"url\":\"https://api.somafm.com/groovesalad.pls\",\"format\":\"mp3\",\"quality\":\"highest\"}]},"
                      "{\"id\":\"x\",\"title\":\"\"},{\"id\":\"lush\",\"title\":\"Lush\",\"genre\":\"electronica\",\"playlists\":[{\"url\":\"https://api.somafm.com/lush64.pls\",\"format\":\"aacp\",\"quality\":\"high\"}]}]}";
    NSArray<RTFoundStation *> *ch = [RTRadioBrowser somaFMFromJSON:utf8(soma)];
    CHECK(ch.count == 2);
    CHECK_EQ(ch[0].name, @"SomaFM Groove Salad");
    CHECK_EQ(ch[0].url, @"https://api.somafm.com/groovesalad.pls");
    CHECK_EQ(ch[0].formatDescription, @"MP3 128 kbps");
    CHECK_EQ(ch[0].tags, @"ambient, electronica");
    CHECK_EQ(ch[0].homepage, @"https://somafm.com/groovesalad/");
    CHECK_EQ(ch[1].formatDescription, @"AAC 64 kbps");
    CHECK([RTRadioBrowser somaFMFromJSON:utf8(@"[]")] == nil);
    CHECK([RTRadioBrowser search:ch text:@"" byGenre:NO limit:NSUIntegerMax].count == 2);
    CHECK([RTRadioBrowser search:ch text:@"chilled" byGenre:NO limit:NSUIntegerMax].count == 1);
    CHECK([RTRadioBrowser search:ch text:@"ELECTRONICA" byGenre:YES limit:NSUIntegerMax].count == 2);
    CHECK([RTRadioBrowser search:ch text:@"groove salad" byGenre:NO limit:NSUIntegerMax].count == 1);
    CHECK([RTRadioBrowser search:ch text:@"chilled" byGenre:YES limit:NSUIntegerMax].count == 0);

    NSString *yp = @"<directory><entry><server_name>Senza indirizzo</server_name><server_type>audio/aac</server_type><bitrate>96</bitrate><listen_url></listen_url><genre>Trance</genre></entry>"
                    "<entry><server_name>Jazz &amp; Blues</server_name><server_type>audio/mpeg</server_type><bitrate>128</bitrate><listen_url>https://j.example/stream</listen_url><current_song>A - B</current_song><genre>Jazz Blues</genre></entry>"
                    "<entry><server_name>Ogg Rock</server_name><server_type>application/ogg</server_type><bitrate>0</bitrate><listen_url>http://o.example:8000/rock.ogg</listen_url><genre>Rock</genre></entry>"
                    "<entry><server_name>Doppia</server_name><server_type>audio/mpeg</server_type><listen_url>https://j.example/stream</listen_url></entry></directory>";
    NSArray<RTFoundStation *> *x = [RTRadioBrowser xiphFromXML:utf8(yp)];
    CHECK(x.count == 2);
    CHECK_EQ(x[0].name, @"Jazz & Blues");
    CHECK_EQ(x[0].formatDescription, @"MP3 128 kbps");
    CHECK_EQ(x[1].codec, @"OGG");
    CHECK(!x[1].playable);
    CHECK([RTRadioBrowser search:x text:@"jazz" byGenre:YES limit:NSUIntegerMax].count == 1);
    CHECK_EQ([RTRadioBrowser search:x text:@"" byGenre:NO limit:NSUIntegerMax][0].name, @"Jazz & Blues");
    CHECK([RTRadioBrowser search:x text:@"" byGenre:NO limit:1].count == 1);
    CHECK([RTRadioBrowser xiphFromXML:utf8(@"non è xml")] == nil);
    CHECK_EQ([RTRadioBrowser codecFromMime:@"audio/aacp"], @"AAC");
    CHECK_EQ([RTRadioBrowser codecFromMime:@"audio/opus"], @"OPUS");
    [RTFoundStation setFFmpegAvailable:NO];

    CHECK_EQ([RTRadioBrowser cleanHomepage:@"www.radio24.it"], @"http://www.radio24.it");
    CHECK_EQ([RTRadioBrowser cleanHomepage:@" https://www.raiplaysound.it/radio1 "], @"https://www.raiplaysound.it/radio1");
    CHECK([RTRadioBrowser cleanHomepage:@"http://www.shoutcast.com"] == nil);
    CHECK([RTRadioBrowser cleanHomepage:@"https://icecast.org/"] == nil);
    CHECK([RTRadioBrowser cleanHomepage:@"N/A"] == nil);
    CHECK([RTRadioBrowser cleanHomepage:@"http://localhost:8000"] == nil);
    CHECK([RTRadioBrowser cleanHomepage:@"ftp://x.it"] == nil);
    CHECK_EQ([RTRadioBrowser homepageFromJSON:utf8(@"[{\"name\":\"Radio 24\",\"url\":\"http://a\",\"homepage\":\"\"},{\"name\":\"Radio 24\",\"url\":\"http://b\",\"homepage\":\"https://www.radio24.it/\"}]")], @"https://www.radio24.it/");
    CHECK([RTRadioBrowser homepageFromJSON:utf8(@"[]")] == nil);
    CHECK([[RTRadioBrowser homepageSearchURLForStation:@"Radio 24"] hasPrefix:@"https://www.google.com/search?q=Radio%2024"]);
    CHECK_EQ([RTRadioBrowser stationsFromJSON:utf8(@"[{\"name\":\"A\",\"url\":\"http://a\",\"homepage\":\"www.a.it\"}]")][0].homepage, @"http://www.a.it");
    RTBookmarks *bm = [RTBookmarks bookmarksWithData:utf8(@"[{\"group\":\"G\",\"stations\":[{\"name\":\"A\",\"url\":\"http://a\",\"homepage\":\"https://a.it\"},{\"name\":\"B\",\"url\":\"http://b\"}]}]") error:NULL];
    CHECK_EQ(bm.groups[0].stations[0].homepage, @"https://a.it");
    CHECK(bm.groups[0].stations[1].homepage == nil);
}

int main(int argc, const char *argv[])
{
    @autoreleasepool {
        testBookmarks();
        if (argc > 1) testBundledBookmarks([NSString stringWithUTF8String:argv[1]]);
        testDirect();
        testPLS();
        testM3U();
        testStationTools();
        testASX();
        testXSPF();
        testTrackInfo();
        testIcy();
        testAddStation();
        testStationName();
        testRadioBrowser();
        testItalianExtras();
        testDocument();
        testLoginItem();
        testFavorites();
        testBookmarksSync();
        testDirectories();
        testHistoryAndUpdates();
        testAlarmAndArtwork();
        testBackup();
        testRemote();
        testSkins();
        testRadioDial();
        testPodcastLibrary();
        testSeriesLibrary();
        // 1.4.1: formato "Titolo * Artista * codice" e scambio
        {
            RTTrackInfo *t = [RTTrackInfo infoWithStreamTitle:@"Tusa * Karol G, Nicki Minaj * 11712" split:YES];
            CHECK_EQ(t.title, @"Tusa");
            CHECK_EQ(t.artist, @"Karol G, Nicki Minaj");
            t = [RTTrackInfo infoWithStreamTitle:@"Round And Round - Spandau Ballet" split:YES];
            CHECK_EQ(t.artist, @"Round And Round");
            CHECK_EQ(t.swapped.title, @"Round And Round");
            CHECK_EQ(t.swapped.artist, @"Spandau Ballet");
            CHECK([[RTTrackInfo infoWithTitle:@"Solo" artist:nil].swapped.title isEqualToString:@"Solo"]);
            CHECK_EQ([RTTrackInfo infoWithStreamTitle:@"Tusa * Karol G" split:NO].title, @"Karol G - Tusa");
            // 1.4.2: il nome della stazione non è un brano
            CHECK([[RTTrackInfo infoWithStreamTitle:@"Radio 105" split:YES] isFillerForStation:@"Radio 105 Network"]);
            CHECK([[RTTrackInfo infoWithStreamTitle:@"RadioFreccia" split:YES] isFillerForStation:@"Radiofreccia"]);
            CHECK([[RTTrackInfo infoWithStreamTitle:@"Radio Kiss Kiss - Play everywhere!" split:YES] isFillerForStation:@"Radio Kiss Kiss"]);
            CHECK([[RTTrackInfo infoWithStreamTitle:@"-~RADIO SUBASIO - Suoni Emozioni e Sogni~~~~~x~y~United Music Radio Subasio" split:YES]
                   isFillerForStation:@"Radio Subasio"]);
            CHECK(![[RTTrackInfo infoWithStreamTitle:@"Queen - Radio Ga Ga" split:YES] isFillerForStation:@"Radio Monte Carlo"]);
            CHECK(![[RTTrackInfo infoWithStreamTitle:@"Sting - Fields Of Gold" split:YES] isFillerForStation:@"Radio 105 Network"]);
            // logo dall'archivio
            CHECK_EQ([RTStationLogo bestFaviconFromJSON:D(@"[{\"favicon\":\"https://x/logo.svg\"},{\"favicon\":\"\"},"
                      "{\"favicon\":\"https://www.facebook.com/a/b\"},{\"favicon\":\"https://www.radioitalia.it/images/logo.png\"}]")],
                     @"https://www.radioitalia.it/images/logo.png");
            CHECK([RTStationLogo bestFaviconFromJSON:D(@"[]")] == nil);
            // logo grande di TuneIn quando quello dell'archivio è una favicon (Smooth Jazz Global)
            CHECK_EQ([RTStationLogo homepageHostFromJSON:D(@"[{\"homepage\":\"\"},{\"homepage\":\"https://www.smoothjazz.com/\"}]")], @"smoothjazz.com");
            CHECK([RTStationLogo homepageHostFromJSON:D(@"[]")] == nil);
            CHECK([[RTStationLogo tuneInSearchURL:@"Smooth Jazz Global"].absoluteString containsString:@"query=Smooth%20Jazz%20Global"]);
            NSData *tunein = D(@"{\"body\":[{\"item\":\"station\",\"text\":\"Funkmania Smooth Jazz\",\"image\":\"http://cdn-profiles.tunein.com/p1/images/logoq.png?t=4\"},"
                               "{\"item\":\"show\",\"text\":\"SmoothJazz.com Global show\",\"image\":\"http://cdn-profiles.tunein.com/p2/images/logoq.png\"},"
                               "{\"item\":\"station\",\"text\":\"SmoothJazz.com Global\",\"image\":\"http://cdn-profiles.tunein.com/s16735/images/logoq.png?t=162377\"}]}");
            CHECK_EQ([RTStationLogo tuneInLogoFromJSON:tunein name:@"Smooth Jazz Global" host:nil], @"https://cdn-profiles.tunein.com/s16735/images/logog.png");
            CHECK_EQ([RTStationLogo tuneInLogoFromJSON:tunein name:@"Altro nome" host:@"smoothjazz.com"], @"https://cdn-profiles.tunein.com/s16735/images/logog.png");
            CHECK([RTStationLogo tuneInLogoFromJSON:tunein name:@"Radio Pippo" host:@"pippo.it"] == nil);
            CHECK([RTStationLogo tuneInLogoFromJSON:D(@"[]") name:@"x" host:nil] == nil);
            CHECK([RTStationLogo pixelSizeOfImageData:D(@"<html>no</html>")] == 0);
            {   // PNG 1×1
                NSData *png = [[NSData alloc] initWithBase64EncodedString:@"iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==" options:0];
                CHECK([RTStationLogo pixelSizeOfImageData:png] == 1);
            }
        }
        // 1.5.0: copertine ufficiali di RDS (JSON nei metadati HLS, preceduto da byte binari)
        {
            NSMutableData *priv = [NSMutableData dataWithBytes:"RDS\0\x01" length:5];
            [priv appendData:D(@"{\"type\":\"song\",\"titolo\":\"Flowers\",\"artista\":\"Miley Cyrus\","
                               "\"cover\":\"https://web.rds.it/m/l56169?radio_id=1\"}")];
            NSDictionary *song = [RTTrackInfo stationSongFromData:priv];
            CHECK_EQ(song[@"title"], @"Flowers");
            CHECK_EQ(song[@"artist"], @"Miley Cyrus");
            CHECK_EQ(song[@"cover"], @"https://web.rds.it/m/l56169?radio_id=1");
            CHECK([RTTrackInfo stationSongFromData:D(@"{\"type\":\"spot\",\"titolo\":\"Pubblicità\"}")] == nil);
            CHECK([RTTrackInfo stationSongFromData:D(@"Sting - Fields Of Gold")] == nil);
            CHECK([RTTrackInfo stationSongFromData:nil] == nil);
            // verifica delle stazioni
            CHECK([RTStationChecker isAudioResponseStatus:200 contentType:@"audio/mpeg"]);
            CHECK([RTStationChecker isAudioResponseStatus:200 contentType:@"application/vnd.apple.mpegurl"]);
            CHECK([RTStationChecker isAudioResponseStatus:200 contentType:nil]);
            CHECK(![RTStationChecker isAudioResponseStatus:200 contentType:@"text/html; charset=utf-8"]);
            CHECK(![RTStationChecker isAudioResponseStatus:404 contentType:@"audio/mpeg"]);
        }
        // 1.6.0: importazione di playlist scaricate
        {
            NSString *problem = nil;
            NSArray *st = [RTPlaylistParser stationsFromPlaylistData:D(@"[playlist]\nNumberOfEntries=3\n"
                "File1=http://a.example/stream\nTitle1=(#1 - 12/500) Radio Paradise\n"
                "File2=http://b.example/stream\nTitle2=(#2 - 3/500) Radio Paradise\n"
                "File3=http://c.example/stream\nVersion=2\n") fileName:@"radioparadise.pls" problem:&problem];
            CHECK(st.count == 1);
            CHECK_EQ(st.firstObject[@"name"], @"Radio Paradise");
            CHECK_EQ(st.firstObject[@"url"], @"http://a.example/stream");
            st = [RTPlaylistParser stationsFromPlaylistData:D(@"#EXTM3U\n#EXTINF:-1,Radio Uno\nhttp://x/1\n"
                "#EXTINF:-1,Radio Due\nhttps://x/2\n") fileName:@"lista.m3u" problem:NULL];
            CHECK(st.count == 2);
            CHECK_EQ(st[1][@"name"], @"Radio Due");
            CHECK_EQ(st[1][@"url"], @"https://x/2");
            st = [RTPlaylistParser stationsFromPlaylistData:D(@"http://y/live.mp3\r\nhttp://y/backup.mp3\r\n")
                                                   fileName:@"radio_italia-anni_60.m3u" problem:NULL];
            CHECK(st.count == 1);
            CHECK_EQ(st.firstObject[@"name"], @"radio italia anni 60");
            CHECK_EQ(st.firstObject[@"url"], @"http://y/live.mp3");
            problem = nil;
            CHECK([RTPlaylistParser stationsFromPlaylistData:D(@"#EXTM3U\n#EXT-X-VERSION:3\nseg1.ts\n") fileName:@"a.m3u8" problem:&problem] == nil);
            CHECK([problem containsString:@"HLS"]);
            CHECK([RTPlaylistParser stationsFromPlaylistData:D(@"[playlist]\nNumberOfEntries=0\n") fileName:@"x.pls" problem:&problem] == nil);
        }
        // 1.35.0: riascolta l'ultima puntata
        {
            NSData *json = D(@"{\"results\":[{\"collectionName\":\"La Zanzara 1966\",\"artistName\":\"Altri\",\"feedUrl\":\"https://a/1.xml\"},"
                              "{\"collectionName\":\"La zanzara\",\"artistName\":\"Radio 24\",\"feedUrl\":\"https://backr24.ilsole24ore.com/podcast/lazanzara.xml\"}]}");
            CHECK_EQ([RTPodcasts feedURLFromJSON:json name:@"La Zanzara" publisher:@"Radio 24"], @"https://backr24.ilsole24ore.com/podcast/lazanzara.xml");
            CHECK([RTPodcasts feedURLFromJSON:json name:@"La Zanzara" publisher:@"Radio 105"] == nil);
            CHECK([RTPodcasts feedURLFromJSON:D(@"<html>") name:@"X" publisher:@"Radio 24"] == nil);
            NSString *feed = @"<?xml version=\"1.0\" encoding=\"UTF-8\"?><rss xmlns:itunes=\"http://www.itunes.com/dtds/podcast-1.0.dtd\" version=\"2.0\"><channel>"
                "<title><![CDATA[La Zanzara]]></title><itunes:image href=\"https://x/podcast.jpg\"/>"
                "<item><title><![CDATA[La Zanzara del 3 dicembre 2026]]></title><itunes:title>Altro</itunes:title>"
                "<pubDate>Thu, 03 Dec 2026 20:45:00 GMT</pubDate><itunes:image href=\"https://x/3.jpg\"/>"
                "<enclosure length=\"1000\" type=\"audio/mpeg\" url=\"https://p/261203-lazanzara.mp3?a=1&amp;b=2\"/></item>"
                "<item><title>La zanzara\n  del 4 dicembre 2026</title><pubDate>Fri, 4 Dec 2026 21:45:00 +0100</pubDate>"
                "<enclosure type=\"audio/mpeg\" url=\"https://p/261204-lazanzara.mp3\"/></item>"
                "<item><title>Senza audio</title><pubDate>Sat, 05 Dec 2026 10:00:00 GMT</pubDate></item>"
                "<item><title>Video</title><pubDate>Sat, 05 Dec 2026 10:00:00 GMT</pubDate><enclosure type=\"video/mp4\" url=\"https://p/v.mp4\"/></item>"
                "<item><title>Vecchia</title><pubDate>Mon, 30 Nov 2026 20:45:00 GMT</pubDate><enclosure url=\"https://p/old.mp3\"/></item>"
                "</channel></rss>";
            NSArray *eps = [RTPodcasts episodesFromRSS:D(feed) max:RTMaxEpisodes];
            CHECK(eps.count == 3);
            CHECK_EQ(eps[0][@"title"], @"La zanzara del 4 dicembre 2026");
            CHECK_EQ(eps[0][@"url"], @"https://p/261204-lazanzara.mp3");
            CHECK(eps[0][@"image"] == nil);
            CHECK_EQ(eps[1][@"title"], @"La Zanzara del 3 dicembre 2026");
            CHECK_EQ(eps[1][@"url"], @"https://p/261203-lazanzara.mp3?a=1&b=2");
            CHECK_EQ(eps[1][@"image"], @"https://x/3.jpg");
            CHECK_EQ(eps[2][@"url"], @"https://p/old.mp3");
            CHECK([RTPodcasts episodesFromRSS:D(feed) max:1].count == 1);
            // lettura di riserva (stesso risultato sul feed di prova)
            NSArray *loose = [RTPodcasts episodesFromLooseRSS:feed max:RTMaxEpisodes];
            CHECK(loose.count == 3);
            CHECK_EQ(loose[0][@"url"], @"https://p/261204-lazanzara.mp3");
            CHECK_EQ(loose[1][@"url"], @"https://p/261203-lazanzara.mp3?a=1&b=2");
            CHECK_EQ(loose[1][@"title"], @"La Zanzara del 3 dicembre 2026");
            CHECK_EQ(loose[1][@"image"], @"https://x/3.jpg");
            CHECK_EQ(loose[0][@"title"], @"La zanzara del 4 dicembre 2026");
            CHECK([RTPodcasts episodesFromRSS:D(@"<html><body>no</body></html>") max:5] == nil);
            CHECK([RTPodcasts episodesFromRSS:D(@"non è xml") max:5] == nil);
            CHECK([RTPodcasts episodesFromRSS:D(@"<rss><channel></channel></rss>") max:5].count == 0);
            NSTimeZone *utc = [NSTimeZone timeZoneForSecondsFromGMT:0];
            CHECK([[RTPodcasts dateFromRFC822:@"Fri, 04 Dec 2026 20:45:00 GMT"] timeIntervalSince1970] == 1796417100);
            CHECK([eps[0][@"date"] timeIntervalSince1970] == 1796417100);
            CHECK([[RTPodcasts dateFromRFC822:@"Mon, 6 Jul 2026 08:00 +0200"] timeIntervalSince1970] == 1783317600);
            CHECK([RTPodcasts dateFromRFC822:@"ieri"] == nil);
            CHECK([RTPodcasts dateFromRFC822:@"Fri, 31 Feb 2026 20:45:00 GMT"] == nil);
            NSDictionary *labelled = @{ @"title": @"La zanzara", @"date": [NSDate dateWithTimeIntervalSince1970:1796385600] };
            CHECK_EQ([RTPodcasts labelForEpisode:labelled timeZone:utc], @"ven 4 dic · La zanzara");
            CHECK_EQ([RTPodcasts labelForEpisode:@{ @"title": @"Senza data" } timeZone:utc], @"Senza data");
            CHECK_EQ([RTPodcasts shortDate:[NSDate dateWithTimeIntervalSince1970:1796385600] timeZone:utc], @"4 dic");
            // 1.37.0: orario del programma in onda, puntate dal sito
            {
                NSCalendar *cal = [[NSCalendar alloc] initWithCalendarIdentifier:NSCalendarIdentifierGregorian];
                cal.timeZone = [NSTimeZone timeZoneForSecondsFromGMT:0];
                NSDate *at2105 = [NSDate dateWithTimeIntervalSince1970:1796677500];   // lunedì 7/12/2026 21:05 UTC
                NSDictionary *notte = @{ @"name": @"Effetto notte", @"days": @31, @"slots": @"21:00-22:00" };
                NSDictionary *mattina = @{ @"name": @"X", @"days": @31, @"slots": @"06:00-07:00" };
                CHECK_EQ([RTShows describeTimesForShow:notte date:at2105 calendar:cal], @"21:00–22:00 · mancano 55 min");
                CHECK([RTShows describeTimesForShow:mattina date:at2105 calendar:cal] == nil);
                NSArray *site = [RTPodcasts episodesFromSiteJSON:D(@"{\"radios\":{\"Radio 24\":{\"Smart Car\":[{\"title\":\"Automotive\","
                    "\"date\":\"2026-12-03T09:00:00+00:00\",\"url\":\"https://podcast-radio24.ilsole24ore.com/a.mp3\",\"image\":null}]}}}") radio:@"Radio 24" show:@"Smart Car"];
                CHECK(site.count == 1);
                CHECK_EQ(site[0][@"title"], @"Automotive");
                CHECK([site[0][@"date"] timeIntervalSince1970] == 1796288400);
                CHECK([RTPodcasts episodesFromSiteJSON:D(@"<html>") radio:@"Radio 24" show:@"Smart Car"] == nil);
            }
            // 1.37.0: puntate Rai, durata, tempo
            CHECK([RTPodcasts durationFromString:@"01:03:41"] == 3821);
            CHECK([RTPodcasts durationFromString:@"63:41"] == 3821);
            CHECK([RTPodcasts durationFromString:@"boh"] == 0);
            CHECK_EQ([RTPodcasts clock:3909], @"1:05:09");
            CHECK_EQ([RTPodcasts clock:754], @"12:34");
            NSArray *rai = [RTPodcasts episodesFromRaiProgramJSON:D(@"{\"block\":{\"cards\":["
                "{\"title\":\"Caterpillar del 03/12/2026\",\"create_date\":\"03-12-2026\",\"image\":\"/dl/img/c.jpg\","
                "\"audio\":{\"url\":\"https://mediapolisvod.rai.it/relinker/relinkerServlet.htm?cont=B\",\"duration\":\"01:03:41\"}},"
                "{\"episode_title\":\"Caterpillar del 04/12/2026\",\"create_date\":\"04-12-2026\",\"audio\":{\"url\":\"https://mediapolisvod.rai.it/r?cont=A\",\"poster\":\"/dl/img/p.jpg\"}},"
                "{\"title\":\"Senza audio\"}]}}") max:RTMaxEpisodes];
            CHECK(rai.count == 2);
            CHECK_EQ(rai[0][@"title"], @"Caterpillar del 04/12/2026");
            CHECK_EQ(rai[0][@"image"], @"https://www.raiplaysound.it/dl/img/p.jpg");
            CHECK([rai[1][@"duration"] doubleValue] == 3821);
            CHECK([RTPodcasts episodesFromRaiProgramJSON:D(@"{\"title\":\"x\"}") max:5] == nil);
            NSDictionary *raiNow = [RTOnAir programInfoFromRaiJSON:D(@"{\"events\":[{\"title\":\"Caterpillar\",\"start_date\":\"2026-12-07T18:45:00+0000\","
                "\"end_date\":\"2026-12-07T20:00:00+0000\",\"program\":{\"path_id\":\"/programmi/radio2caterpillar.json\"}}]}")
                                                             atDate:[NSDate dateWithTimeIntervalSince1970:1796670000]];
            CHECK_EQ(raiNow[@"path"], @"/programmi/radio2caterpillar.json");
        }
        // 1.35.0: trascina e ascolta
        {
            CHECK_EQ([RTPlaylistParser linkFromText:@"https://icecast.unitedradio.it/r101"], @"https://icecast.unitedradio.it/r101");
            CHECK_EQ([RTPlaylistParser linkFromText:@"  <http://a.example.com/live.pls>  "], @"http://a.example.com/live.pls");
            CHECK_EQ([RTPlaylistParser linkFromText:@"Radio X\r\nhttp://x.example/stream.mp3 (128k)"], @"http://x.example/stream.mp3");
            CHECK([RTPlaylistParser linkFromText:@"ciao"] == nil);
            CHECK([RTPlaylistParser linkFromText:@"file:///Users/a/a.pls"] == nil);
            CHECK([RTPlaylistParser linkFromText:nil] == nil);
            CHECK([RTPlaylistParser isPlaylistFileName:@"/Users/a/Radio.PLS"]);
            CHECK([RTPlaylistParser isPlaylistFileName:@"b.m3u"]);
            CHECK(![RTPlaylistParser isPlaylistFileName:@"c.mp3"]);
        }
        // 1.7.0: nomi alternativi per la ricerca
        {
            NSArray *alt = [RTRadioBrowser alternativeNamesFor:@"Radio Monte Carlo Hits"];
            CHECK_EQ(alt.firstObject, @"RMC Hits");
            CHECK([alt containsObject:@"Monte Carlo Hits"]);
            CHECK_EQ([RTRadioBrowser alternativeNamesFor:@"radio deejay"].firstObject, @"Deejay");
            CHECK_EQ([RTRadioBrowser alternativeNamesFor:@"Radio Dimensione Suono"].firstObject, @"RDS");
            CHECK([[RTRadioBrowser alternativeNamesFor:@"Radio Freccia"] containsObject:@"Radiofreccia"]);
            CHECK([[RTRadioBrowser alternativeNamesFor:@"Radiofreccia"] containsObject:@"Radio freccia"]);
            CHECK_EQ([RTRadioBrowser alternativeNamesFor:@"Radio Subasio"].firstObject, @"Subasio");
            CHECK([[RTRadioBrowser alternativeNamesFor:@"RMC"] count] == 0);
            CHECK(![[RTRadioBrowser alternativeNamesFor:@"Radio Montecarlo"] containsObject:@"Radio Montecarlo"]);
        }
        // 1.9.0: server di riserva, ascolti segnalati all'archivio
        {
            NSArray *st = [RTPlaylistParser stationsFromPlaylistData:D(@"[playlist]\nFile1=http://a/s\nTitle1=Radio X\n"
                "File2=http://b/s\nTitle2=Radio X\nFile3=http://c/s\n") fileName:@"x.pls" problem:NULL];
            CHECK(st.count == 1);
            CHECK([st.firstObject[@"mirrors"] isEqualToArray:(@[@"http://b/s", @"http://c/s"])]);
            RTBookmarks *b = [RTBookmarks bookmarksWithData:D(@"[{\"group\":\"g\",\"stations\":[{\"name\":\"X\",\"url\":\"http://a/s\","
                "\"mirrors\":[\"http://b/s\",\"ftp://no\",\"http://a/s\",3]}]}]") error:NULL];
            CHECK([[b stationNamed:@"X" inGroup:@"g"].mirrors isEqualToArray:(@[@"http://b/s"])]);
            RTBookmarksDocument *doc = [RTBookmarksDocument documentWithData:D(@"[{\"group\":\"g\",\"stations\":[{\"name\":\"X\",\"url\":\"http://a/s\"}]}]") error:NULL];
            RTDocStation *x = doc.groups.firstObject.stations.firstObject;
            [doc setMirrors:@[@"http://b/s", @"http://b/s", @"http://a/s", @"nonvalido"] forStation:x];
            NSString *json = [[NSString alloc] initWithData:[doc dataRepresentation] encoding:NSUTF8StringEncoding];
            CHECK([json containsString:@"\"mirrors\""]);
            RTBookmarks *again = [RTBookmarks bookmarksWithData:[doc dataRepresentation] error:NULL];
            CHECK([[again stationNamed:@"X" inGroup:@"g"].mirrors isEqualToArray:(@[@"http://b/s"])]);
            [doc setURL:@"http://nuovo/s" forStation:x];
            json = [[NSString alloc] initWithData:[doc dataRepresentation] encoding:NSUTF8StringEncoding];
            CHECK(![json containsString:@"mirrors"]);
            CHECK_EQ([RTRadioBrowser stationUUIDFromJSON:D(@"[{\"name\":\"a\",\"stationuuid\":\"9617a958-0601-11e8-ae97-52543be04c81\"}]")],
                     @"9617a958-0601-11e8-ae97-52543be04c81");
            CHECK([RTRadioBrowser stationUUIDFromJSON:D(@"[]")] == nil);
            CHECK([RTRadioBrowser stationUUIDFromJSON:nil] == nil);
        }
        // 1.10.0: https quando la radio lo offre
        {
            CHECK_EQ([RTHttpsUpgrade httpsCandidateForURL:@"http://icecast.unitedradio.it/Virgin.mp3"], @"https://icecast.unitedradio.it/Virgin.mp3");
            CHECK_EQ([RTHttpsUpgrade httpsCandidateForURL:@"http://edge.radiomontecarlo.net:80/RMC.mp3?x=1"], @"https://edge.radiomontecarlo.net/RMC.mp3?x=1");
            CHECK([RTHttpsUpgrade httpsCandidateForURL:@"http://ice07.fluidstream.net:8080/KissKiss.mp3"] == nil);
            CHECK([RTHttpsUpgrade httpsCandidateForURL:@"https://stream.radioparadise.com/aac-128"] == nil);
            CHECK([RTHttpsUpgrade httpsCandidateForURL:@"http://185.33.21.112/stream"] == nil);
            CHECK([RTHttpsUpgrade httpsCandidateForURL:@"non è un indirizzo"] == nil);
            CHECK(![RTHttpsUpgrade acceptHTTPSAudio:YES httpsTitles:NO httpTitles:YES]);   // Radio Monte Carlo
            CHECK([RTHttpsUpgrade acceptHTTPSAudio:YES httpsTitles:YES httpTitles:YES]);
            CHECK([RTHttpsUpgrade acceptHTTPSAudio:YES httpsTitles:NO httpTitles:NO]);
            CHECK(![RTHttpsUpgrade acceptHTTPSAudio:NO httpsTitles:YES httpTitles:YES]);
            NSArray *same = [[RTHttpsUpgrade shared] upgradedURLs:@[@"http://mai.provato.example/s", @"https://a/b"]];
            CHECK([same isEqualToArray:(@[@"http://mai.provato.example/s", @"https://a/b"])]);
        }
        // 1.11.0: ListenBrainz
        {
            NSDictionary *p = [RTScrobbler payloadWithType:@"single"
                                                   listens:@[@{ @"title": @"Fields Of Gold", @"artist": @"Sting", @"station": @"RMC",
                                                                @"listened_at": @1763300000 }] version:@"1.11.0"];
            CHECK_EQ(p[@"listen_type"], @"single");
            NSDictionary *item = [p[@"payload"] firstObject];
            CHECK([item[@"listened_at"] isEqual:@1763300000]);
            CHECK_EQ(item[@"track_metadata"][@"artist_name"], @"Sting");
            CHECK_EQ(item[@"track_metadata"][@"track_name"], @"Fields Of Gold");
            CHECK_EQ(item[@"track_metadata"][@"additional_info"][@"music_service_name"], @"RMC");
            CHECK_EQ(item[@"track_metadata"][@"additional_info"][@"submission_client_version"], @"1.11.0");
            NSDictionary *now = [RTScrobbler payloadWithType:@"playing_now" listens:@[@{ @"title": @"a", @"artist": @"b", @"listened_at": @1 }] version:@"x"];
            CHECK([[now[@"payload"] firstObject] objectForKey:@"listened_at"] == nil);
            CHECK([NSJSONSerialization isValidJSONObject:p]);
            CHECK([RTScrobbler minimumListen] >= 30);
        }
        // 1.12.0: titoli dai siti delle radio, testi delle canzoni
        {
            CHECK_EQ([RTOnAir sourceForURLs:@[@"https://4c4b867c89244861ac216426883d1ad0.msvdn.net/radiodeejay/radiodeejay/master_ma.m3u8"]],
                     @"gedi:https://www.deejay.it");
            CHECK_EQ([RTOnAir sourceForURLs:@[@"https://x.msvdn.net/radiocapital/radiocapital/master_ma2.m3u8"]], @"gedi:https://www.capital.it");
            CHECK_EQ([RTOnAir sourceForURLs:@[@"https://icestreaming.rai.it/2.mp3"]], @"rai:rai-radio-2");
            // 1.21: Radio Italia
            CHECK_EQ([RTOnAir sourceForURLs:@[@"https://radioitaliasmi.akamaized.net/hls/live/2093120/RISMI/master.m3u8"]], @"ri:");
            NSDictionary *ri = [RTOnAir songFromRadioItaliaJSON:D(@"{\"program\":\"Paoletta\",\"title\":\"ESTATE\",\"artist\":\"Negramaro\"}")];
            CHECK_EQ(ri[@"title"], @"Estate");
            CHECK_EQ(ri[@"artist"], @"Negramaro");
            NSDictionary *rprog = [RTOnAir songFromRadioItaliaJSON:D(@"{\"program\":\"Radio Italia News\",\"title\":\"\",\"artist\":\"\"}")];
            CHECK_EQ(rprog[@"title"], @"Radio Italia News");
            CHECK([[RTOnAir songFromRadioItaliaJSON:D(@"{\"program\":\"Classifica\",\"image\":\"https://b/c.jpg\"}")][@"cover"] isEqualToString:@"https://b/c.jpg"]);
            CHECK(rprog[@"artist"] == nil);
            CHECK([RTOnAir songFromRadioItaliaJSON:D(@"{\"title\":\"\"}")] == nil);
            CHECK_EQ([RTOnAir sentence:@"MADE IN ITALY"], @"Made in italy");
            CHECK_EQ([RTOnAir sentence:@"'O SOLE MIO"], @"'O sole mio");
            CHECK_EQ([RTOnAir sentence:@"Sere nere"], @"Sere nere");
            CHECK_EQ([RTOnAir sourceForURLs:@[@"https://mediapolis.rai.it/relinker/relinkerServlet.htm?cont=162841"]], @"rai:rai-radio-3");
            // 1.36.0: RTL 102.5 e Radiofreccia dallo stream HLS del lettore ufficiale
            CHECK_EQ([RTOnAir rtlPlaylistForURL:@"https://streamingv2.shoutcast.com/rtl-1025"],
                     @"https://dd782ed59e2a4e86aabf6fc508674b59.msvdn.net/live/S97044836/WjpMtPyNjHwj/playlist_audio.m3u8");
            CHECK([[RTOnAir rtlPlaylistForURL:@"http://streamingv2.shoutcast.com/RadioFreccia/"] containsString:@"S3160845"]);
            CHECK([RTOnAir rtlPlaylistForURL:@"https://streamingv2.shoutcast.com/rtl-1025_48.aac"] != nil);
            CHECK([RTOnAir rtlPlaylistForURL:@"https://streamingv2.shoutcast.com/rtl-1025-bestof"] == nil);
            CHECK([RTOnAir rtlPlaylistForURL:@"https://icy.unitedradio.it/RMC.aac"] == nil);
            CHECK([[RTOnAir sourceForURLs:@[@"https://streamingv2.shoutcast.com/rtl-1025"]] hasPrefix:@"rtl:https://"]);
            {
                NSString *music = @"{\"songInfo\":{\"show\":{\"prg_title\":\"Miseria e nobiltà\"},\"present\":{\"class\":\"Music\",\"mus_art_name\":\"Avicii\","
                                   "\"mus_sng_title\":\"Hey Brother\",\"mus_sng_itunescoverbig\":\"https://cloud.rtl.it/a.jpg\"},\"future\":null}}";
                NSMutableData *seg = [NSMutableData dataWithData:Id3Text(@"PRIV", @"com.apple.streaming.transportStreamTimestamp")];
                [seg appendData:Id3Text(@"TEXT", music)];
                [seg appendBytes:"\xFF\xF1\x4C" length:3];
                NSDictionary *rtl = [RTOnAir songFromRTLSegment:seg];
                CHECK_EQ(rtl[@"title"], @"Hey Brother");
                CHECK_EQ(rtl[@"artist"], @"Avicii");
                CHECK_EQ(rtl[@"cover"], @"https://cloud.rtl.it/a.jpg");
                NSDictionary *talk = [RTOnAir songFromRTLSegment:Id3Text(@"TEXT", @"{\"songInfo\":{\"show\":{\"prg_title\":\"Miseria e nobiltà\"},\"present\":{\"class\":\"Commercial\"}}}")];
                CHECK_EQ(talk[@"title"], @"Miseria e nobiltà");
                CHECK_EQ(talk[@"artist"], @"");
                CHECK([RTOnAir songFromRTLSegment:Id3Text(@"TIT2", @"qualcosa")] == nil);
                CHECK([RTOnAir songFromRTLSegment:nil] == nil);
                CHECK_EQ([RTTrackInfo stationSongFromData:D(music)][@"artist"], @"Avicii");
            }
            CHECK([RTOnAir sourceForURLs:@[@"http://icecast.unitedradio.it/Virgin.mp3"]] == nil);
            NSDictionary *song = [RTOnAir songFromGediJSON:D(@"{\"title\":\"Affinché nessuno ci cancelli SARAH TOSCANO\",\"author\":\"Say Waaad?\","
                                                            "\"image\":\"https://www.deejay.it/api/pub/covers_sorted/x.jpg\"}")];
            CHECK_EQ(song[@"title"], @"Affinché nessuno ci cancelli");
            CHECK_EQ(song[@"artist"], @"SARAH TOSCANO");
            CHECK_EQ(song[@"cover"], @"https://www.deejay.it/api/pub/covers_sorted/x.jpg");
            song = [RTOnAir songFromGediJSON:D(@"{\"title\":\"Collide (Radio edit) GLOCKENBACH, CALUM SCOTT\"}")];
            CHECK_EQ(song[@"title"], @"Collide (Radio edit)");
            CHECK_EQ(song[@"artist"], @"GLOCKENBACH, CALUM SCOTT");
            song = [RTOnAir songFromGediJSON:D(@"{\"title\":\"Deejay chiama Italia\"}")];
            CHECK(song[@"artist"] == nil);
            CHECK_EQ(song[@"title"], @"Deejay chiama Italia");
            song = [RTOnAir songFromGediJSON:D(@"{\"title\":\"SOLDI\",\"image\":\"https://x/c/MAHMOOD_-_Soldi__AI_44.jpg___th_400_400.jpg\"}")];
            CHECK_EQ(song[@"artist"], @"MAHMOOD");
            NSData *pal = D(@"{\"events\":[{\"title\":\"GR 1\",\"start_date\":\"2025-11-16T00:00:00+0000\",\"end_date\":\"2025-11-16T00:05:00+0000\"},"
                            "{\"title\":\"Radio anch'io\",\"start_date\":\"2025-11-16T00:05:00+0000\",\"end_date\":\"2025-11-16T01:00:00+0000\"}]}");
            CHECK_EQ([RTOnAir programFromRaiJSON:pal atDate:[NSDate dateWithTimeIntervalSince1970:1763251500]], @"Radio anch'io");   // 00:05 UTC
            CHECK_EQ([RTOnAir programFromRaiJSON:pal atDate:[NSDate dateWithTimeIntervalSince1970:1763251260]], @"GR 1");           // 00:01 UTC
            CHECK([RTOnAir programFromRaiJSON:pal atDate:[NSDate dateWithTimeIntervalSince1970:1763300000]] == nil);
            NSData *pal2 = D(@"{\"events\":[{\"title\":\"Wikiradio\",\"image\":\"/dl/img/b.jpg\",\"images\":{\"square\":\"/dl/img/a-2048x2048.jpg\"},"
                             "\"start_date\":\"2025-11-16T00:00:00+0000\",\"end_date\":\"2025-11-16T01:00:00+0000\"}]}");
            NSDictionary *pinfo = [RTOnAir programInfoFromRaiJSON:pal2 atDate:[NSDate dateWithTimeIntervalSince1970:1763251500]];
            CHECK_EQ(pinfo[@"title"], @"Wikiradio");
            CHECK_EQ(pinfo[@"cover"], @"https://www.raiplaysound.it/resizegd/600x-/dl/img/a-2048x2048.jpg");
            CHECK([RTOnAir programInfoFromRaiJSON:pal atDate:[NSDate dateWithTimeIntervalSince1970:1763251500]][@"cover"] == nil);
            CHECK_EQ([RTLyrics lyricsFromJSON:D(@"{\"plainLyrics\":\"Riga uno\\nRiga due\"}")], @"Riga uno\nRiga due");
            CHECK_EQ([RTLyrics lyricsFromJSON:D(@"[{\"plainLyrics\":\"\"},{\"syncedLyrics\":\"[00:01.20] Ciao\\n[00:03.00] mondo\"}]")], @"Ciao\nmondo");
            CHECK_EQ([RTLyrics lyricsFromJSON:D(@"{\"instrumental\":true}")], @"");
            CHECK([RTLyrics lyricsFromJSON:D(@"{\"code\":404}")] == nil);
        }
        // 1.14.0: statistiche, "Avvisami quando passa…"
        {
            NSArray *top = [RTStats top:@{ @"a": @5, @"b": @20, @"c": @5, @"d": @0 } limit:2];
            CHECK(top.count == 2);
            CHECK_EQ(top[0][0], @"b");
            CHECK_EQ(top[1][0], @"a");
            CHECK_EQ([RTStats describeSeconds:45 * 60], @"45 min");
            CHECK_EQ([RTStats describeSeconds:3 * 3600 + 20 * 60], @"3 h 20 min");
            CHECK_EQ([RTStats describeSeconds:12 * 3600], @"12 h");
            CHECK_EQ([RTStats artistKey:@"  Beyoncé  Knowles "], @"beyonce knowles");
            CHECK([RTStats barFor:10 max:10 width:14].length == 14);
            CHECK([RTStats barFor:0 max:10 width:14].length == 0);
            NSArray *watch = @[@"Vasco Rossi", @"Mina"];
            CHECK_EQ([RTArtistWatcher artistIn:@"VASCO ROSSI~ALBACHIARA~~1979" matching:watch], @"Vasco Rossi");
            CHECK_EQ([RTArtistWatcher artistIn:@"Mina - Grande grande grande" matching:watch], @"Mina");
            CHECK([RTArtistWatcher artistIn:@"Minaccia - Qualcuno" matching:watch] == nil);
            CHECK([RTArtistWatcher artistIn:@"Sting - Fields Of Gold" matching:watch] == nil);
            CHECK_EQ([RTArtistWatcher artistIn:@"Beyonce - Halo" matching:@[@"Beyoncé"]], @"Beyoncé");
        }
        // 1.15.0: palinsesto
        {
            CHECK_EQ([RTOnAir scheduleURLForStationURL:@"http://shoutcast.radio24.it:8000/" name:@"Radio 24"].absoluteString,
                     @"https://www.radio24.ilsole24ore.com/palinsesto");
            CHECK_EQ([RTOnAir scheduleURLForStationURL:@"http://edge.radiomontecarlo.net/RMC.mp3" name:@"x"].absoluteString,
                     @"https://www.radiomontecarlo.net/palinsesto/");
            CHECK([RTOnAir scheduleURLForStationURL:@"https://icy.unitedradio.it/rmcweb001" name:@"RMC Hits"] == nil);   // web radio
            CHECK_EQ([RTOnAir scheduleURLForStationURL:@"https://icestreaming.rai.it/2.mp3" name:nil].absoluteString,
                     @"https://www.raiplaysound.it/radio2/palinsesto");
            CHECK_EQ([RTOnAir scheduleURLForStationURL:@"https://altro.example/x" name:@" Radio 24 "].absoluteString,
                     @"https://www.radio24.ilsole24ore.com/palinsesto");
            CHECK([RTOnAir scheduleURLForStationURL:@"https://stream.radioparadise.com/aac-128" name:@"Radio Paradise"] == nil);
            // palinsesto personale
            NSArray *slots = [RTShows slotsFromString:@"12:15-13:00, 23:10-24:00"];
            CHECK(slots.count == 2);
            CHECK([slots[0] isEqualToArray:(@[@735, @780])]);
            CHECK([slots[1] isEqualToArray:(@[@1390, @1440])]);
            CHECK([RTShows slotsFromString:@"12:15"] == nil);
            CHECK([RTShows slotsFromString:@"25:00-26:00"] == nil);
            CHECK([RTShows slotsFromString:@""] == nil);
            NSCalendar *cal = [[NSCalendar alloc] initWithCalendarIdentifier:NSCalendarIdentifierGregorian];
            cal.timeZone = [NSTimeZone timeZoneWithName:@"Europe/Rome"];
            NSDate *(^at)(NSInteger, NSInteger, NSInteger) = ^NSDate *(NSInteger day, NSInteger h, NSInteger m) {
                NSDateComponents *c = [NSDateComponents new];
                c.year = 2026; c.month = 11; c.day = day; c.hour = h; c.minute = m;   // 16/11/2026 lunedì, 21 sabato
                return [cal dateFromComponents:c];
            };
            NSArray *shows = @[@{ @"name": @"Melog", @"group": @"Radio italiane", @"station": @"Radio 24",
                                  @"days": @(0x1F), @"slots": @"12:15-13:00, 23:10-24:00" },
                               @{ @"name": @"Notte", @"group": @"Radio italiane", @"station": @"Radio 24",
                                  @"days": @(1u << 4), @"slots": @"23:30-01:00" }];
            CHECK_EQ([RTShows showOnAir:shows group:@"Radio italiane" station:@"Radio 24" date:at(16, 12, 30) calendar:cal][@"name"], @"Melog");
            CHECK_EQ([RTShows showOnAir:shows group:@"Radio italiane" station:@"Radio 24" date:at(16, 23, 15) calendar:cal][@"name"], @"Melog");
            CHECK([RTShows showOnAir:shows group:@"Radio italiane" station:@"Radio 24" date:at(16, 13, 0) calendar:cal] == nil);
            CHECK([RTShows showOnAir:shows group:@"Radio italiane" station:@"Radio 24" date:at(21, 12, 30) calendar:cal] == nil);   // sabato
            CHECK([RTShows showOnAir:shows group:@"Radio italiane" station:@"RMC" date:at(16, 12, 30) calendar:cal] == nil);
            // palinsesti già pronti (palinsesti.json), riconosciuti dall'indirizzo dello stream
            NSData *sched = D(@"{\"radios\":[{\"name\":\"Radio 24\",\"match\":[\"radio24\",\"ilsole24ore-radio\"],"
                              "\"shows\":[{\"name\":\"La Zanzara\",\"host\":\"Giuseppe Cruciani\",\"days\":31,\"slots\":\"18:30-21:00\"}]}]}");
            NSArray *built = [RTShows builtInShowsForURL:@"http://shoutcast.radio24.it:8000/listen.pls" schedules:sched];
            CHECK(built.count == 1);
            CHECK_EQ(built[0][@"builtIn"], @YES);
            CHECK_EQ([RTShows showOnAir:built date:at(16, 19, 0) calendar:cal][@"name"], @"La Zanzara");
            CHECK([RTShows showOnAir:built date:at(21, 19, 0) calendar:cal] == nil);   // sabato
            CHECK([RTShows builtInShowsForURL:@"https://ilsole24ore-radio.akamaized.net/hls/live/2035301/radio24/playlist.m3u8" schedules:sched].count == 1);
            CHECK([RTShows builtInShowsForURL:@"http://icecast.unitedradio.it/Radio105.mp3" schedules:sched] == nil);
            CHECK([RTShows builtInShowsForURL:@"http://x/radio24" schedules:nil] == nil);
            // 1.29: Radio Monte Carlo dal vero palinsesti.json (solo la diretta principale)
            NSData *real = [NSData dataWithContentsOfFile:@"resources/palinsesti.json"];
            NSArray *rmc = [RTShows builtInShowsForURL:@"http://icecast.unitedradio.it/RMC.mp3" schedules:real];
            CHECK(rmc.count >= 20);
            CHECK([RTShows builtInShowsForURL:@"https://icy.unitedradio.it/rmcweb020" schedules:real] == nil);
            CHECK([rmc[0][@"cover"] hasPrefix:@"https://"]);
            CHECK_EQ([RTShows showOnAir:rmc date:at(16, 8, 0) calendar:cal][@"name"], @"Bonjour Bonjour");
            CHECK_EQ([RTShows showOnAir:rmc date:at(16, 0, 30) calendar:cal][@"name"], @"Monte Carlo Nights Story");
            CHECK_EQ([RTShows showOnAir:rmc date:at(17, 0, 30) calendar:cal][@"name"], @"Monte Carlo Nights");
            CHECK_EQ([RTShows showOnAir:rmc date:at(20, 23, 0) calendar:cal][@"name"], @"Monte Carlo Nights Story");
            CHECK_EQ([RTShows showOnAir:rmc date:at(21, 0, 30) calendar:cal][@"name"], @"Buddha Bar Monte Carlo");
            CHECK_EQ([RTShows showOnAir:rmc date:at(22, 20, 0) calendar:cal][@"host"], @"Giorgia Venturini");
            // 1.30: Radio 105 (solo la diretta principale)
            NSArray *r105 = [RTShows builtInShowsForURL:@"http://icecast.unitedradio.it/Radio105.mp3" schedules:real];
            CHECK_EQ([RTShows showOnAir:r105 date:at(16, 8, 0) calendar:cal][@"name"], @"Tutto Esaurito");
            CHECK_EQ([RTShows showOnAir:r105 date:at(21, 15, 0) calendar:cal][@"name"], @"Jake Hit Up!");
            CHECK([RTShows builtInShowsForURL:@"http://icy.unitedradio.it/105Hits.mp3" schedules:real] == nil);
            CHECK([RTShows builtInShowsForURL:@"https://streamingv2.shoutcast.com/rtl-1025" schedules:real].count > 0);
            CHECK([RTShows builtInShowsForURL:@"https://streamingv2.shoutcast.com/rtl-1025-broandsis" schedules:real] == nil);
            CHECK([RTShows builtInShowsForURL:@"http://icecast.unitedradio.it/r101" schedules:real].count > 0);
            CHECK([RTShows builtInShowsForURL:@"http://icy.unitedradio.it/R101_558.aac" schedules:real] == nil);
            // 1.33: frequenze FM
            NSString *djURL = @"https://4c4b867c89244861ac216426883d1ad0.msvdn.net/radiodeejay/radiodeejay/master_ma.m3u8";
            CHECK_EQ([RTShows describeFm:[RTShows fmForURL:djURL schedules:real place:@"RM-città" other:NULL] withOthers:YES], @"FM 90.3");
            CHECK_EQ([RTShows describeFm:[RTShows fmForURL:djURL schedules:real place:@"SI" other:NULL] withOthers:YES], @"FM 90.8 (anche 92, 96.5, 101.8)");
            BOOL fmOther = NO;
            CHECK_EQ([RTShows describeFm:[RTShows fmForURL:@"http://icecast.unitedradio.it/Radio105.mp3" schedules:real place:@"SI" other:&fmOther] withOthers:NO], @"FM 105.7");
            CHECK(fmOther);
            NSData *appFm = D(@"{\"radios\":[{\"name\":\"A\",\"updated\":\"2026-12\",\"match\":[\"aaaa\"],\"fm\":{\"SI\":[\"90.8\"]}}]}");
            NSData *netNoFm = D(@"{\"radios\":[{\"name\":\"A\",\"updated\":\"2026-12\",\"match\":[\"aaaa\"]}]}");
            CHECK_EQ([RTShows describeFm:[RTShows fmForURL:@"http://x/aaaa" schedules:[RTShows mergeSchedules:appFm downloaded:netNoFm] place:@"SI" other:NULL] withOthers:NO], @"FM 90.8");
            CHECK([RTShows fmForURL:djURL schedules:real place:nil other:NULL] == nil);
            CHECK([[RTTrackInfo infoWithStreamTitle:@"R101 Enjoy the music" split:YES] isFillerForStation:@"R101"]);
            NSData *appS = D(@"{\"radios\":[{\"name\":\"A\",\"updated\":\"2026-12\",\"match\":[\"aaaa\"]},{\"name\":\"B\",\"updated\":\"2026-12\",\"match\":[\"bbbb\"]}]}");
            NSData *netS = D(@"{\"radios\":[{\"name\":\"A\",\"updated\":\"2026-11\",\"match\":[\"vecchio\"]},{\"name\":\"B\",\"updated\":\"2027-01\",\"match\":[\"nuovo\"]},{\"name\":\"C\",\"updated\":\"2027-01\",\"match\":[\"cccc\"]}]}");
            NSString *mergedS = [[NSString alloc] initWithData:[RTShows mergeSchedules:appS downloaded:netS] encoding:NSUTF8StringEncoding];
            CHECK([mergedS containsString:@"aaaa"] && ![mergedS containsString:@"vecchio"]);
            CHECK([mergedS containsString:@"nuovo"] && ![mergedS containsString:@"bbbb"]);
            CHECK([mergedS containsString:@"cccc"]);
            CHECK([RTShows mergeSchedules:appS downloaded:nil] == appS);
            // 1.20.1: copertina del programma dal suo podcast (editore "podcasts" della radio)
            NSData *sched2 = D(@"{\"radios\":[{\"name\":\"Radio 24\",\"match\":[\"radio24\"],\"podcasts\":\"Radio 24\","
                               "\"shows\":[{\"name\":\"Melog (replica)\",\"days\":127,\"slots\":\"00:00-24:00\"},"
                               "{\"name\":\"GR\",\"podcast\":\"-\",\"days\":127,\"slots\":\"00:00-24:00\"}]}]}");
            NSArray *built2 = [RTShows builtInShowsForURL:@"http://shoutcast.radio24.it:8000/listen.pls" schedules:sched2];
            CHECK_EQ(built2[0][@"publisher"], @"Radio 24");
            CHECK_EQ([RTArtwork podcastNameForShow:built2[0]], @"Melog");
            CHECK([RTArtwork podcastNameForShow:built2[1]] == nil);
            CHECK([RTArtwork podcastNameForShow:built[0]] == nil);   // senza editore
            CHECK([RTArtwork podcastNameForShow:(@{ @"name": @"Melog", @"publisher": @"Radio 24" })] == nil);   // personale
            CHECK_EQ([RTArtwork podcastNameForShow:(@{ @"name": @"GR", @"podcast": @"Radio 24 – GR", @"publisher": @"Radio 24", @"builtIn": @YES })], @"Radio 24 – GR");
            NSData *pod = D(@"{\"results\":[{\"collectionName\":\"24 Mattino\",\"artistName\":\"Radio 24\",\"artworkUrl600\":\"https://x/a.jpg\"},"
                            "{\"collectionName\":\"24 Mattino - Le interviste\",\"artistName\":\"Radio 24\",\"artworkUrl600\":\"https://x/b.jpg\"},"
                            "{\"collectionName\":\"Melog\",\"artistName\":\"Radio 24\",\"artworkUrl100\":\"https://x/100x100bb.jpg\"}]}");
            CHECK_EQ([RTArtwork podcastArtworkURLFromJSON:pod name:@"24 Mattino – Le interviste" publisher:@"Radio 24"], @"https://x/b.jpg");
            CHECK_EQ([RTArtwork podcastArtworkURLFromJSON:pod name:@"24 Mattino" publisher:@"Radio 24"], @"https://x/a.jpg");
            CHECK_EQ([RTArtwork podcastArtworkURLFromJSON:pod name:@"Melog" publisher:@"Radio 24"], @"https://x/600x600bb.jpg");
            CHECK([RTArtwork podcastArtworkURLFromJSON:pod name:@"Mattino" publisher:@"Radio 24"] == nil);
            CHECK([RTArtwork podcastArtworkURLFromJSON:pod name:@"24 Mattino" publisher:@"Radio 105"] == nil);
            CHECK([RTArtwork podcastArtworkURLFromJSON:nil name:@"Melog" publisher:@"Radio 24"] == nil);
            CHECK_EQ([RTShows showOnAir:shows group:@"Radio italiane" station:@"Radio 24" date:at(21, 0, 30) calendar:cal][@"name"], @"Notte");  // venerdì notte
            // 1.25: a seguire
            NSDictionary *nx = [RTShows nextShow:shows date:at(16, 13, 0) calendar:cal];
            CHECK_EQ(nx[@"show"][@"name"], @"Melog");
            CHECK_EQ(nx[@"start"], at(16, 23, 10));
            CHECK_EQ(([RTShows describeNext:@"Melog" start:nx[@"start"] now:at(16, 13, 0) calendar:cal]), @"A seguire alle 23:10: Melog");
            nx = [RTShows nextShow:shows date:at(16, 23, 50) calendar:cal];
            CHECK_EQ(nx[@"start"], at(17, 12, 15));
            CHECK_EQ(([RTShows describeNext:@"Melog" start:nx[@"start"] now:at(16, 23, 50) calendar:cal]), @"Domani alle 12:15: Melog");
            CHECK([RTShows nextShow:shows date:at(21, 10, 0) calendar:cal] == nil);   // sabato: niente nelle 24 ore
            NSData *palNext = D(@"{\"events\":[{\"title\":\"GR 1\",\"start_date\":\"2025-11-16T00:00:00+0000\",\"end_date\":\"2025-11-16T00:05:00+0000\"},"
                                "{\"title\":\"Radio anch'io\",\"start_date\":\"2025-11-16T00:05:00+0000\",\"end_date\":\"2025-11-16T01:00:00+0000\"}]}");
            NSDictionary *pnext = [RTOnAir programInfoFromRaiJSON:palNext atDate:[NSDate dateWithTimeIntervalSince1970:1763251260]];
            CHECK_EQ(pnext[@"next"], @"Radio anch'io");
            CHECK_EQ(pnext[@"nextStart"], @"1763251500");
            CHECK([RTOnAir programInfoFromRaiJSON:palNext atDate:[NSDate dateWithTimeIntervalSince1970:1763251500]][@"next"] == nil);
            // 1.26: programmi seguiti
            NSDictionary *zanzara = built[0];   // La Zanzara, Radio 24, lun-ven 18:30-21:00
            CHECK_EQ([RTShows followKeyForShow:zanzara], @"\tRadio 24\tLa Zanzara");
            CHECK_EQ([RTShows followKeyForShow:shows[0]], @"Radio italiane\tRadio 24\tMelog");
            CHECK_EQ([RTShows followLabelForKey:@"\tRadio 24\tLa Zanzara"], @"La Zanzara (Radio 24)");
            NSArray *todayList = [RTShows todayShows:(@[zanzara, shows[0]]) date:at(16, 9, 0) calendar:cal];
            CHECK(todayList.count == 3);
            CHECK_EQ(todayList[0][@"minute"], @735);
            CHECK_EQ(todayList[1][@"show"][@"name"], @"La Zanzara");
            CHECK([RTShows todayShows:(@[zanzara]) date:at(21, 9, 0) calendar:cal].count == 0);   // sabato
            NSArray *follow = @[[RTShows followKeyForShow:zanzara]];
            NSArray *both = @[zanzara, shows[0]];
            CHECK([RTShows dueAlerts:both followed:follow date:at(16, 18, 20) leadMinutes:5 calendar:cal].count == 0);
            NSArray *dueList = [RTShows dueAlerts:both followed:follow date:at(16, 18, 25) leadMinutes:5 calendar:cal];
            CHECK(dueList.count == 1);
            CHECK_EQ(dueList[0][@"start"], at(16, 18, 30));
            CHECK([RTShows dueAlerts:both followed:follow date:at(16, 18, 30) leadMinutes:0 calendar:cal].count == 1);
            CHECK([RTShows dueAlerts:both followed:follow date:at(16, 18, 32) leadMinutes:0 calendar:cal].count == 0);
            CHECK_EQ(([RTShows describeAlertForStation:@"Radio 24" start:at(16, 18, 30) now:at(16, 18, 25)]), @"Tra 5 minuti su Radio 24");
            CHECK_EQ(([RTShows describeAlertForStation:@"Radio 24" start:at(16, 18, 30) now:at(16, 18, 30)]), @"Ora su Radio 24");
            CHECK([RTShows allBuiltInShows:sched].count == 1);
            CHECK_EQ([RTShows allBuiltInShows:sched][0][@"station"], @"Radio 24");
        }
        // 1.16.0: motore ffmpeg per Ogg, Opus e FLAC
        {
            CHECK([RTFFmpegOutput needsFFmpegForURL:@"http://stream.radioparadise.com/mellow-flac" contentType:nil]);
            CHECK([RTFFmpegOutput needsFFmpegForURL:@"http://x/stream" contentType:@"application/ogg"]);
            CHECK([RTFFmpegOutput needsFFmpegForURL:@"http://x/stream" contentType:@"audio/ogg; codecs=opus"]);
            CHECK([RTFFmpegOutput needsFFmpegForURL:@"https://x/live.opus" contentType:nil]);
            CHECK([RTFFmpegOutput needsFFmpegForURL:@"https://x/a.FLAC" contentType:nil]);
            CHECK(![RTFFmpegOutput needsFFmpegForURL:@"https://smoothjazz.cdnstream1.com/2585_320.mp3" contentType:@"audio/mpeg"]);
            CHECK(![RTFFmpegOutput needsFFmpegForURL:@"https://stream.radioparadise.com/aac-128" contentType:@"audio/aac"]);
            NSArray *args = [RTFFmpegOutput argumentsForURL:@"http://stream.radioparadise.com/mellow-flac"];
            CHECK([args containsObject:@"-nostats"]);
            CHECK([args containsObject:@"-nostdin"]);
            CHECK([args containsObject:@"-reconnect_streamed"]);
            CHECK_EQ(args.lastObject, @"pipe:1");
            CHECK([args containsObject:@"pcm_f32le"]);
            CHECK(![[RTFFmpegOutput argumentsForURL:@"rtmp://x/y"] containsObject:@"-reconnect"]);
            CHECK_EQ([RTFFmpegOutput displayNameForCodec:@"aac (HE-AAC)"], @"HE-AAC");
            // Radio Paradise: brano in onda dal suo servizio pubblico
            CHECK_EQ([RTOnAir sourceForURLs:@[@"http://stream.radioparadise.com/mellow-flac"]], @"rp:1");
            CHECK_EQ([RTOnAir sourceForURLs:@[@"https://stream.radioparadise.com/aac-320"]], @"rp:0");
            CHECK_EQ([RTOnAir sourceForURLs:@[@"https://stream.radioparadise.com/rock-flac"]], @"rp:2");
            NSDictionary *rp = [RTOnAir songFromRadioParadiseJSON:D(@"{\"time\":54,\"artist\":\"Roo Panes\",\"title\":\"Nightjar and the Nightingale\","
                                "\"cover\":\"https:\\/\\/img.radioparadise.com\\/covers\\/l\\/19918.jpg\"}")];
            CHECK_EQ(rp[@"artist"], @"Roo Panes");
            CHECK_EQ(rp[@"title"], @"Nightjar and the Nightingale");
            CHECK_EQ(rp[@"cover"], @"https://img.radioparadise.com/covers/l/19918.jpg");
            CHECK([RTOnAir songFromRadioParadiseJSON:D(@"{\"time\":3}")] == nil);

            RTFFmpegOutput *o = [RTFFmpegOutput new];
            NSArray *lines = @[@"Input #0, ogg, from 'http://stream.radioparadise.com/mellow-flac':",
                               @"  Duration: N/A, start: 0.000000, bitrate: N/A",
                               @"  Stream #0:0: Audio: flac, 44100 Hz, stereo, s16",
                               @"    Metadata:",
                               @"      ARTIST          : Norah Jones",
                               @"      TITLE           : Don't Know Why",
                               @"      ALBUM           : Come Away With Me",
                               @"Output #0, f32le, to 'pipe:1':",
                               @"  Stream #0:0: Audio: pcm_f32le, 44100 Hz, stereo, flt, 2822 kb/s"];
            BOOL changed = NO;
            for (NSString *l in lines) changed |= [o consumeLine:l];
            CHECK(changed);
            CHECK_EQ(o.codec, @"FLAC");
            CHECK_EQ([o takeTitle], @"Norah Jones - Don't Know Why");
            CHECK([o takeTitle] == nil);
            // nuovo brano di uno stream Ogg concatenato
            [o consumeLine:@"  Metadata:"];
            [o consumeLine:@"    title           : Moon River"];
            [o consumeLine:@"    artist          : Audrey Hepburn"];
            [o flushMetadata];
            CHECK_EQ([o takeTitle], @"Audrey Hepburn - Moon River");
            // stream MP3 con ICY: StreamTitle e nome della stazione
            RTFFmpegOutput *icy = [RTFFmpegOutput new];
            for (NSString *l in @[@"Input #0, mp3, from 'http://x/stream':", @"  Metadata:", @"    icy-name        : Smooth Jazz",
                                  @"    StreamTitle     : Sade - Smooth Operator", @"  Duration: N/A, start: 0.000000, bitrate: 320 kb/s",
                                  @"  Stream #0:0: Audio: mp3, 44100 Hz, stereo, fltp, 320 kb/s"]) [icy consumeLine:l];
            CHECK_EQ([icy takeTitle], @"Sade - Smooth Operator");
            CHECK_EQ([icy takeStationName], @"Smooth Jazz");
            CHECK([icy takeStationName] == nil);
            CHECK_EQ(icy.codec, @"MP3");
            CHECK(icy.bitrate == 320);
            RTFFmpegOutput *bad = [RTFFmpegOutput new];
            [bad consumeLine:@"[http @ 0x7f8] HTTP error 404 Not Found"];
            [bad consumeLine:@"http://x/y: Server returned 404 Not Found"];
            CHECK([bad.lastError containsString:@"404"]);
        }
        if (argc > 2) testBundledList([NSString stringWithUTF8String:argv[2]]);
        printf("%d verifiche, %d fallite\n", checks, failures);
    }
    return failures ? 1 : 0;
}
