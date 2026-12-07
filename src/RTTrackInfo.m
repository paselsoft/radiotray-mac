#import "RTTrackInfo.h"

static NSString *RTTrim(NSString *s)
{
    return s ? [s stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]] : @"";
}

NSString *RTTruncate(NSString *text, NSUInteger max)
{
    if (text.length <= max || max < 2) return text;
    NSRange r = [text rangeOfComposedCharacterSequencesForRange:NSMakeRange(0, max - 1)];
    return [RTTrim([text substringWithRange:r]) stringByAppendingString:@"…"];
}

@interface RTTrackInfo ()
@property (nonatomic, copy, readwrite) NSString *title;
@property (nonatomic, copy, readwrite) NSString *artist;
@end

@implementation RTTrackInfo

+ (NSDictionary<NSString *, NSString *> *)stationSongFromData:(NSData *)data
{
    if (data.length < 2) return nil;
    // il JSON può essere preceduto dal nome del proprietario del campo PRIV: si cerca tra la prima { e l'ultima }
    const char *bytes = data.bytes;
    NSInteger first = -1, last = -1;
    for (NSInteger i = 0; i < (NSInteger)data.length; i++) {
        if (bytes[i] == '{' && first < 0) first = i;
        if (bytes[i] == '}') last = i;
    }
    if (first < 0 || last <= first) return nil;
    id json = [NSJSONSerialization JSONObjectWithData:[data subdataWithRange:NSMakeRange((NSUInteger)first, (NSUInteger)(last - first + 1))]
                                              options:0 error:NULL];
    if (![json isKindOfClass:[NSDictionary class]]) return nil;
    // RTL 102.5 e Radiofreccia: {"songInfo": {"present": {"class": "Music", "mus_sng_title", "mus_art_name"…}}}
    if (json[@"songInfo"]) {
        NSDictionary *si = [json[@"songInfo"] isKindOfClass:[NSDictionary class]] ? json[@"songInfo"] : nil;
        NSDictionary *p = [si[@"present"] isKindOfClass:[NSDictionary class]] ? si[@"present"] : nil;
        NSString *(^pstr)(NSString *) = ^NSString *(NSString *key) { id v = p[key]; return [v isKindOfClass:[NSString class]] ? RTTrim(v) : @""; };
        if (![pstr(@"class") isEqualToString:@"Music"] || pstr(@"mus_sng_title").length == 0) return nil;
        NSMutableDictionary *out = [@{ @"title": pstr(@"mus_sng_title"), @"artist": pstr(@"mus_art_name") } mutableCopy];
        if ([pstr(@"mus_sng_itunescoverbig").lowercaseString hasPrefix:@"http"]) out[@"cover"] = pstr(@"mus_sng_itunescoverbig");
        return out;
    }
    NSString *(^str)(NSString *) = ^NSString *(NSString *key) {
        id v = json[key];
        return [v isKindOfClass:[NSString class]] ? RTTrim(v) : @"";
    };
    NSString *type = str(@"type").lowercaseString;
    if (type.length && ![type isEqualToString:@"song"]) return nil;
    NSString *title = str(@"titolo").length ? str(@"titolo") : str(@"traccia");
    NSString *artist = str(@"artista").length ? str(@"artista") : str(@"sottotitolo");
    if (title.length == 0) return nil;
    NSMutableDictionary *out = [@{ @"title": title, @"artist": artist } mutableCopy];
    NSString *cover = str(@"cover");
    if ([cover.lowercaseString hasPrefix:@"http"]) out[@"cover"] = cover;
    return out;
}

/// "PINGUINI TATTICI NUCLEARI" → "Pinguini Tattici Nucleari" (solo se tutto maiuscolo)
static NSString *RTSoftenCaps(NSString *s)
{
    if (s.length < 4) return s;
    NSCharacterSet *letters = [NSCharacterSet letterCharacterSet];
    if ([s rangeOfCharacterFromSet:letters].location == NSNotFound) return s;
    if (![s isEqualToString:s.uppercaseString]) return s;
    return [s capitalizedStringWithLocale:[NSLocale localeWithLocaleIdentifier:@"it_IT"]];
}

+ (instancetype)infoWithTitle:(NSString *)title artist:(NSString *)artist
{
    RTTrackInfo *info = [self new];
    info.title = RTSoftenCaps(RTTrim(title));
    info.artist = RTSoftenCaps(RTTrim(artist));
    // un titolo fatto solo di "-" è un tag vuoto
    if ([info.title isEqualToString:@"-"]) info.title = @"";
    if ([info.artist isEqualToString:@"-"]) info.artist = @"";
    return info;
}

+ (instancetype)infoWithStreamTitle:(NSString *)streamTitle split:(BOOL)split
{
    NSString *raw = RTTrim(streamTitle);

    // radio Mediaset (105, Virgin, R101, RMC…): "ARTISTA~TITOLO~ALBUM~ANNO~ISRC~DURATA~inizio~fine~STAZIONE";
    // le web radio (RMC VIP Lounge, 105 Hits…) aggiungono "~secondi~codice" e mettono prima il titolo
    NSArray<NSString *> *fields = [raw componentsSeparatedByString:@"~"];
    if (fields.count >= 3) {
        BOOL titleFirst = fields.count >= 11;
        NSString *artist = RTTrim(fields[titleFirst ? 1 : 0]), *title = RTTrim(fields[titleFirst ? 0 : 1]);
        if (title.length == 0) return [self infoWithTitle:artist artist:nil];
        return split ? [self infoWithTitle:title artist:artist]
                     : [self infoWithTitle:[NSString stringWithFormat:@"%@ - %@", artist, title] artist:nil];
    }

    // RDS e altre: "Titolo * Artista * 11712" (l'ultimo campo è un codice interno)
    NSArray<NSString *> *starred = [raw componentsSeparatedByString:@" * "];
    if (starred.count >= 2) {
        NSString *title = RTTrim(starred[0]), *artist = RTTrim(starred[1]);
        if (title.length && artist.length) {
            return split ? [self infoWithTitle:title artist:artist]
                         : [self infoWithTitle:[NSString stringWithFormat:@"%@ - %@", artist, title] artist:nil];
        }
    }

    if (!split) return [self infoWithTitle:raw artist:nil];

    NSRange sep = [raw rangeOfString:@" - "];
    if (sep.location == NSNotFound) return [self infoWithTitle:raw artist:nil];

    NSString *artist = RTTrim([raw substringToIndex:sep.location]);
    NSString *title = RTTrim([raw substringFromIndex:NSMaxRange(sep)]);

    // iHeartRadio: title="..." text="Titolo vero" song_spot=...
    NSRange text = [title rangeOfString:@"text=\""];
    if (text.location != NSNotFound) {
        NSUInteger start = NSMaxRange(text);
        NSRange end = [title rangeOfString:@"\"" options:0 range:NSMakeRange(start, title.length - start)];
        if (end.location != NSNotFound) {
            title = [title substringWithRange:NSMakeRange(start, end.location - start)];
        }
    }

    if (title.length == 0) {
        // "Artista - " senza titolo: meglio mostrare il testo intero
        return [self infoWithTitle:artist artist:nil];
    }
    return [self infoWithTitle:title artist:artist];
}

- (instancetype)init
{
    if ((self = [super init])) {
        _title = @"";
        _artist = @"";
    }
    return self;
}

- (RTTrackInfo *)swapped
{
    if (self.title.length == 0 || self.artist.length == 0) return self;
    RTTrackInfo *info = [RTTrackInfo new];
    info.title = self.artist;
    info.artist = self.title;
    return info;
}

static NSString *RTSimple(NSString *s)
{
    NSString *folded = [s ?: @"" stringByFoldingWithOptions:NSCaseInsensitiveSearch | NSDiacriticInsensitiveSearch
                                                      locale:[NSLocale localeWithLocaleIdentifier:@"en_US"]];
    NSMutableString *out = [NSMutableString string];
    NSCharacterSet *keep = [NSCharacterSet alphanumericCharacterSet];
    for (NSUInteger i = 0; i < folded.length; i++) {
        unichar c = [folded characterAtIndex:i];
        if ([keep characterIsMember:c]) [out appendFormat:@"%C", c];
    }
    return out;
}

- (BOOL)isFillerForStation:(NSString *)station
{
    NSString *s = RTSimple(station);
    NSString *t = RTSimple(self.title), *a = RTSimple(self.artist);
    if (t.length == 0 && a.length == 0) return NO;
    // "Radio 105" per la stazione "Radio 105 Network", "RadioFreccia" per "Radiofreccia"
    if (s.length >= 5 && ((t.length >= 5 && [s containsString:t]) || [t containsString:s] || [a containsString:s] ||
                          (a.length >= 5 && [s containsString:a]))) {
        return YES;
    }
    // nome corto ("R101"): il titolo che comincia con il nome della radio, senza artista ("R101 Enjoy the music")
    if (s.length >= 3 && a.length == 0 && [t hasPrefix:s]) return YES;
    // il nome di una radio senza un vero titolo ("Radio Subasio", "RADIO SUBASIO - Suoni…")
    return [t hasPrefix:@"radio"] && a.length == 0 && t.length <= 12;
}

- (BOOL)isEmpty
{
    return self.title.length == 0 && self.artist.length == 0;
}

- (BOOL)isEqualToInfo:(RTTrackInfo *)other
{
    return other && [self.title isEqualToString:other.title] && [self.artist isEqualToString:other.artist];
}

- (NSString *)clipboardText
{
    if (self.artist.length == 0) return self.title;
    if (self.title.length == 0) return self.artist;
    return [NSString stringWithFormat:@"%@\n%@", self.title, self.artist];
}

@end
