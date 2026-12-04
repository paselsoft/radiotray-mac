#import "RTRadioBrowser.h"
#import "RTFFmpegOutput.h"

// server dell'archivio: si prova il primo, poi gli altri se non risponde
static NSArray<NSString *> *RTServers(void)
{
    return @[@"de1.api.radio-browser.info", @"de2.api.radio-browser.info", @"fi1.api.radio-browser.info",
             @"all.api.radio-browser.info"];
}

static NSString *RTStr(id v)
{
    if ([v isKindOfClass:[NSString class]]) {
        return [(NSString *)v stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    }
    if ([v isKindOfClass:[NSNumber class]]) return [v description];
    return @"";
}

@implementation RTFoundStation

static int RTFFmpegState = -1;   // -1 da controllare, 0 no, 1 sì

+ (void)setFFmpegAvailable:(BOOL)available
{
    RTFFmpegState = available ? 1 : 0;
}

- (BOOL)playable
{
    if (RTFFmpegState < 0) RTFFmpegState = [RTFFmpegOutput ffmpegPath] ? 1 : 0;
    NSString *c = self.codec.uppercaseString;
    if ([c containsString:@"WMA"]) return NO;
    if (RTFFmpegState == 1) return YES;   // Ogg Vorbis, Opus e FLAC li suona ffmpeg
    for (NSString *bad in @[@"OGG", @"OPUS", @"FLAC", @"VORBIS"]) {
        if ([c containsString:bad]) return NO;
    }
    return YES;
}

- (NSString *)formatDescription
{
    NSString *codec = self.codec.length && ![self.codec isEqualToString:@"UNKNOWN"] ? self.codec : (self.hls ? @"HLS" : @"?");
    return self.bitrate > 0 ? [NSString stringWithFormat:@"%@ %ld kbps", codec, (long)self.bitrate] : codec;
}

@end

@interface RTRadioBrowser ()
@property (nonatomic, strong) NSURLSession *session;
@property (nonatomic, strong, nullable) NSURLSessionDataTask *task;
@property (nonatomic) NSUInteger generation;
@end

@implementation RTRadioBrowser

- (instancetype)init
{
    if ((self = [super init])) {
        NSURLSessionConfiguration *cfg = [NSURLSessionConfiguration ephemeralSessionConfiguration];
        cfg.timeoutIntervalForRequest = 12;
        cfg.HTTPAdditionalHeaders = @{ @"User-Agent": @"RadioTray-Mac/1.9", @"Accept": @"application/json" };
        _session = [NSURLSession sessionWithConfiguration:cfg];
    }
    return self;
}

- (void)dealloc
{
    [_session invalidateAndCancel];
}

- (void)cancel
{
    self.generation++;
    [self.task cancel];
    self.task = nil;
}

+ (NSArray<RTFoundStation *> *)stationsFromJSON:(NSData *)data
{
    id root = [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL];
    if (![root isKindOfClass:[NSArray class]]) return nil;
    NSMutableArray<RTFoundStation *> *playable = [NSMutableArray array], *other = [NSMutableArray array];
    NSMutableSet<NSString *> *seen = [NSMutableSet set];
    for (id item in (NSArray *)root) {
        if (![item isKindOfClass:[NSDictionary class]]) continue;
        RTFoundStation *s = [RTFoundStation new];
        s.name = RTStr(item[@"name"]);
        NSString *resolved = RTStr(item[@"url_resolved"]);
        s.url = resolved.length ? resolved : RTStr(item[@"url"]);
        if (s.name.length == 0 || s.url.length == 0) continue;
        NSString *lowerURL = s.url.lowercaseString;
        if (!([lowerURL hasPrefix:@"http://"] || [lowerURL hasPrefix:@"https://"])) continue;
        // stessa stazione registrata più volte: si tiene la prima (la più ascoltata)
        NSString *key = [NSString stringWithFormat:@"%@|%@", s.name.lowercaseString, lowerURL];
        if ([seen containsObject:key]) continue;
        [seen addObject:key];
        s.country = RTStr(item[@"countrycode"]).uppercaseString;
        s.codec = RTStr(item[@"codec"]).uppercaseString;
        s.bitrate = [RTStr(item[@"bitrate"]) integerValue];
        s.tags = [RTStr(item[@"tags"]) stringByReplacingOccurrencesOfString:@"," withString:@", "];
        s.votes = [RTStr(item[@"votes"]) integerValue];
        s.hls = [RTStr(item[@"hls"]) integerValue] != 0;
        s.favicon = RTStr(item[@"favicon"]);
        [(s.playable ? playable : other) addObject:s];
    }
    [playable addObjectsFromArray:other];
    return playable;
}

- (void)searchName:(NSString *)name country:(NSString *)countryCode completion:(RTSearchCompletion)completion
{
    [self cancel];
    [self search:@[[NSURLQueryItem queryItemWithName:@"name" value:name]] country:countryCode serverIndex:0
      generation:self.generation completion:completion];
}

- (void)searchTag:(NSString *)tag country:(NSString *)countryCode completion:(RTSearchCompletion)completion
{
    [self cancel];
    [self search:@[[NSURLQueryItem queryItemWithName:@"tag" value:tag.lowercaseString]] country:countryCode serverIndex:0
      generation:self.generation completion:completion];
}

- (void)topStationsInCountry:(NSString *)countryCode completion:(RTSearchCompletion)completion
{
    [self cancel];
    [self search:@[] country:countryCode serverIndex:0 generation:self.generation completion:completion];
}

- (void)search:(NSArray<NSURLQueryItem *> *)criteria country:(NSString *)countryCode serverIndex:(NSUInteger)index
    generation:(NSUInteger)generation completion:(RTSearchCompletion)completion
{
    NSURLComponents *c = [NSURLComponents new];
    c.scheme = @"https";
    c.host = RTServers()[index];
    c.path = @"/json/stations/search";
    NSMutableArray *query = [NSMutableArray arrayWithArray:criteria];
    [query addObjectsFromArray:@[
        [NSURLQueryItem queryItemWithName:@"hidebroken" value:@"true"],
        [NSURLQueryItem queryItemWithName:@"order" value:@"clickcount"],
        [NSURLQueryItem queryItemWithName:@"reverse" value:@"true"],
        [NSURLQueryItem queryItemWithName:@"limit" value:@"100"],
    ]];
    if (countryCode.length) [query addObject:[NSURLQueryItem queryItemWithName:@"countrycode" value:countryCode]];
    c.queryItems = query;

    __weak typeof(self) weakSelf = self;
    NSURLSessionDataTask *task = [self.session dataTaskWithURL:c.URL
        completionHandler:^(NSData *data, NSURLResponse *response, NSError *error) {
            NSInteger code = [response isKindOfClass:[NSHTTPURLResponse class]] ? [(NSHTTPURLResponse *)response statusCode] : 0;
            NSArray<RTFoundStation *> *stations = (!error && code == 200 && data) ? [RTRadioBrowser stationsFromJSON:data] : nil;
            dispatch_async(dispatch_get_main_queue(), ^{
                RTRadioBrowser *strongSelf = weakSelf;
                if (!strongSelf || strongSelf.generation != generation) return;
                if ([error.domain isEqualToString:NSURLErrorDomain] && error.code == NSURLErrorCancelled) return;
                if (stations) {
                    strongSelf.task = nil;
                    completion(stations, nil);
                } else if (index + 1 < RTServers().count) {
                    NSLog(@"RadioTray: archivio %@ non disponibile (%@), provo il successivo", RTServers()[index],
                          error.localizedDescription ?: [NSString stringWithFormat:@"HTTP %ld", (long)code]);
                    [strongSelf search:criteria country:countryCode serverIndex:index + 1 generation:generation completion:completion];
                } else {
                    strongSelf.task = nil;
                    completion(nil, error.localizedDescription ?: @"L'archivio delle stazioni non risponde");
                }
            });
        }];
    self.task = task;
    [task resume];
}

+ (NSArray<NSString *> *)alternativeNamesFor:(NSString *)name
{
    NSString *clean = [[name stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]]
                       stringByFoldingWithOptions:NSDiacriticInsensitiveSearch locale:nil];
    while ([clean containsString:@"  "]) clean = [clean stringByReplacingOccurrencesOfString:@"  " withString:@" "];
    NSString *lower = clean.lowercaseString;
    NSMutableArray<NSString *> *out = [NSMutableArray array];
    void (^add)(NSString *) = ^(NSString *candidate) {
        candidate = [candidate stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceCharacterSet]];
        if (candidate.length < 2 || [candidate caseInsensitiveCompare:clean] == NSOrderedSame) return;
        for (NSString *x in out) if ([x caseInsensitiveCompare:candidate] == NSOrderedSame) return;
        [out addObject:candidate];
    };

    // 1. sigle e nomi corti con cui le radio italiane sono nell'archivio (si sostituisce l'inizio del nome)
    NSArray<NSArray<NSString *> *> *aliases = @[
        @[@"radio monte carlo", @"RMC"], @[@"radio montecarlo", @"RMC"], @[@"radiomontecarlo", @"RMC"], @[@"monte carlo", @"RMC"],
        @[@"radio dimensione suono", @"RDS"], @[@"dimensione suono", @"RDS"],
        @[@"radio deejay", @"Deejay"], @[@"radio dee jay", @"Deejay"], @[@"radio dj", @"Deejay"],
        @[@"radio 105 network", @"Radio 105"], @[@"rete 105", @"Radio 105"],
        @[@"radio capital", @"Capital"], @[@"radio kiss kiss", @"Kiss Kiss"],
        @[@"radio italia solo musica italiana", @"Radio Italia"],
        @[@"radio freccia", @"Radiofreccia"], @[@"radio subasio", @"Subasio"],
        @[@"radio m2o", @"m2o"], @[@"radio virgin", @"Virgin Radio"], @[@"radio r101", @"R101"], @[@"radio 101", @"R101"],
        @[@"rtl 102,5", @"RTL 102.5"], @[@"rtl1025", @"RTL 102.5"], @[@"radio rtl", @"RTL 102.5"],
        @[@"radio rai", @"Rai Radio"], @[@"radio uno", @"Rai Radio 1"], @[@"radio due", @"Rai Radio 2"], @[@"radio tre", @"Rai Radio 3"],
        @[@"radio 24 il sole 24 ore", @"Radio 24"], @[@"radio ventiquattro", @"Radio 24"],
    ];
    for (NSArray<NSString *> *a in aliases) {
        NSString *key = a[0];
        if ([lower isEqualToString:key] ||
            ([lower hasPrefix:key] && [lower characterAtIndex:key.length] == ' ')) {
            add([a[1] stringByAppendingString:[clean substringFromIndex:key.length]]);
        }
    }

    NSArray<NSString *> *words = [clean componentsSeparatedByString:@" "];
    // 2. senza "Radio" all'inizio ("Radio Subasio" → "Subasio")
    if (words.count >= 2 && [words[0].lowercaseString isEqualToString:@"radio"]) {
        add([[words subarrayWithRange:NSMakeRange(1, words.count - 1)] componentsJoinedByString:@" "]);
    }
    // 3. iniziali dei primi 3 o più nomi, il resto invariato ("Radio Dimensione Suono Top" → "RDS Top")
    if (words.count >= 3) {
        NSMutableString *initials = [NSMutableString string];
        NSUInteger n = 0;
        for (NSString *w in words) {
            unichar c = w.length ? [w characterAtIndex:0] : 0;
            if (![[NSCharacterSet letterCharacterSet] characterIsMember:c]) break;
            [initials appendString:[w substringToIndex:1].uppercaseString];
            n++;
        }
        if (n >= 3) {
            add(initials);
            if (n > 3) add([[initials substringToIndex:3] stringByAppendingFormat:@" %@",
                            [[words subarrayWithRange:NSMakeRange(3, words.count - 3)] componentsJoinedByString:@" "]]);
        }
    }
    // 4. con e senza spazio tra "Radio" e il nome ("Radio Freccia" ↔ "Radiofreccia")
    if (words.count == 2 && [words[0].lowercaseString isEqualToString:@"radio"]) add([@"Radio" stringByAppendingString:words[1].lowercaseString]);
    if (words.count == 1 && [lower hasPrefix:@"radio"] && lower.length > 6) {
        add([NSString stringWithFormat:@"Radio %@", [clean substringFromIndex:5]]);
    }
    return out;
}

+ (NSString *)stationUUIDFromJSON:(NSData *)data
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![root isKindOfClass:[NSArray class]]) return nil;
    for (NSDictionary *s in (NSArray *)root) {
        if (![s isKindOfClass:[NSDictionary class]]) continue;
        NSString *uuid = [s[@"stationuuid"] isKindOfClass:[NSString class]] ? s[@"stationuuid"] : nil;
        if (uuid.length) return uuid;
    }
    return nil;
}

+ (void)reportListeningToURL:(NSString *)url
{
    static NSMutableDictionary<NSString *, NSDate *> *reported;
    static NSURLSession *session;
    static dispatch_once_t once;
    dispatch_once(&once, ^{
        reported = [NSMutableDictionary dictionary];
        NSURLSessionConfiguration *cfg = [NSURLSessionConfiguration ephemeralSessionConfiguration];
        cfg.timeoutIntervalForRequest = 15;
        cfg.HTTPAdditionalHeaders = @{ @"User-Agent": @"RadioTray-Mac/1.9", @"Accept": @"application/json" };
        session = [NSURLSession sessionWithConfiguration:cfg];
    });
    if (!url.length) return;
    NSDate *last = reported[url];
    if (last && -last.timeIntervalSinceNow < 24 * 3600) return;
    reported[url] = [NSDate date];

    NSString *host = RTServers().firstObject;
    NSURLComponents *byURL = [NSURLComponents new];
    byURL.scheme = @"https";
    byURL.host = host;
    byURL.path = @"/json/stations/byurl";
    byURL.queryItems = @[[NSURLQueryItem queryItemWithName:@"url" value:url]];
    [[session dataTaskWithURL:byURL.URL completionHandler:^(NSData *data, NSURLResponse *response, NSError *error) {
        NSString *uuid = [RTRadioBrowser stationUUIDFromJSON:data];
        if (!uuid) return;   // stazione non nell'archivio
        NSURLComponents *click = [NSURLComponents new];
        click.scheme = @"https";
        click.host = host;
        click.path = [@"/json/url/" stringByAppendingString:uuid];
        [[session dataTaskWithURL:click.URL completionHandler:^(NSData *d, NSURLResponse *r, NSError *e) {
            NSInteger code = [r isKindOfClass:[NSHTTPURLResponse class]] ? [(NSHTTPURLResponse *)r statusCode] : 0;
            NSLog(@"RadioTray: ascolto segnalato a Radio Browser (%@, HTTP %ld)", uuid, (long)code);
        }] resume];
    }] resume];
}

+ (NSArray<RTFoundStation *> *)stations:(NSArray<RTFoundStation *> *)stations withMinimumBitrate:(NSInteger)kbps
{
    if (kbps <= 0) return stations;
    NSMutableArray *out = [NSMutableArray array];
    for (RTFoundStation *s in stations) if (s.bitrate == 0 || s.bitrate >= kbps) [out addObject:s];
    return out;
}

static NSArray<NSString *> *RTWords(NSString *text)
{
    NSString *t = [(text ?: @"").lowercaseString stringByFoldingWithOptions:NSDiacriticInsensitiveSearch locale:nil];
    NSMutableArray *out = [NSMutableArray array];
    for (NSString *w in [t componentsSeparatedByCharactersInSet:[[NSCharacterSet alphanumericCharacterSet] invertedSet]])
        if (w.length) [out addObject:w];
    return out;
}

/// Stessa parola, o con la stessa radice: "classica" e "classical", "italiane" e "italian".
static BOOL RTSameRoot(NSString *a, NSString *b)
{
    if (a.length < 2 || b.length < 2) return NO;
    if ([a isEqualToString:b]) return YES;
    NSUInteger shorter = MIN(a.length, b.length);
    if (shorter < 4) return NO;
    NSUInteger need = MIN((NSUInteger)5, shorter);
    return [[a substringToIndex:need] isEqualToString:[b substringToIndex:need]];
}

+ (NSString *)suggestedGroupForName:(NSString *)name tags:(NSString *)tags country:(NSString *)country groups:(NSArray<NSString *> *)groups
{
    static NSDictionary<NSString *, NSArray<NSString *> *> *genreWords, *countryWords;
    static NSSet<NSString *> *stop;
    static dispatch_once_t once;
    dispatch_once(&once, ^{
        genreWords = @{ @"classical": @[@"classica", @"classico"], @"news": @[@"notizie", @"informazione", @"giornale"],
                        @"talk": @[@"parlato", @"talk", @"informazione"], @"electronic": @[@"elettronica"],
                        @"italian": @[@"italiana", @"italiane"], @"christian": @[@"cristiana", @"religiosa"], @"sports": @[@"sport"],
                        @"opera": @[@"lirica"], @"children": @[@"bambini"], @"latin": @[@"latina", @"latino"],
                        @"chillout": @[@"lounge", @"chill"], @"oldies": @[@"anni", @"revival"], @"80s": @[@"anni 80", @"ottanta"],
                        @"70s": @[@"anni 70", @"settanta"], @"90s": @[@"anni 90", @"novanta"], @"60s": @[@"anni 60", @"sessanta"],
                        @"soundtrack": @[@"colonne sonore"], @"country": @[@"country"] };
        countryWords = @{ @"IT": @[@"italiane", @"italia", @"italian"], @"CH": @[@"svizzere", @"svizzera", @"swiss"],
                          @"GB": @[@"inglesi", @"uk", @"british"], @"US": @[@"americane", @"usa"], @"FR": @[@"francesi", @"francia"],
                          @"DE": @[@"tedesche", @"germania"], @"ES": @[@"spagnole", @"spagna"] };
        stop = [NSSet setWithArray:@[@"radio", @"e", @"di", @"da", @"la", @"il", @"le", @"the", @"and", @"musica", @"music",
                                     @"stazioni", @"fm", @"web", @"mie"]];
    });
    NSMutableArray<NSString *> *names = [NSMutableArray array];
    NSMutableArray<NSArray<NSString *> *> *words = [NSMutableArray array];
    for (NSString *g in groups) {
        if (g.length == 0 || [g isEqualToString:@"root"]) continue;
        NSMutableArray *w = [NSMutableArray array];
        for (NSString *x in RTWords(g)) if (![stop containsObject:x]) [w addObject:x];
        if (w.count == 0) continue;
        [names addObject:g];
        [words addObject:w];
    }
    if (names.count == 0) return nil;
    NSArray *nameWords = RTWords(name);
    for (NSUInteger i = 0; i < names.count; i++) {
        BOOL all = YES;
        for (NSString *w in words[i]) if (![nameWords containsObject:w]) { all = NO; break; }
        if (all) return names[i];
    }
    for (NSString *tag in [tags ?: @"" componentsSeparatedByString:@","]) {
        NSString *t = [[tag stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceCharacterSet]].lowercaseString
                       stringByFoldingWithOptions:NSDiacriticInsensitiveSearch locale:nil];
        if (t.length < 2) continue;
        NSMutableArray *candidates = [NSMutableArray arrayWithObject:t];
        if (genreWords[t]) [candidates addObjectsFromArray:genreWords[t]];
        for (NSUInteger i = 0; i < names.count; i++) {
            NSArray *allGroupWords = RTWords(names[i]);
            for (NSString *c in candidates) {
                NSArray *cw = RTWords(c);
                BOOL match = NO;
                if (cw.count > 1) {
                    match = YES;
                    for (NSString *x in cw) {
                        BOOL found = [allGroupWords containsObject:x];
                        for (NSString *w in words[i]) if (RTSameRoot(w, x)) found = YES;
                        if (!found) { match = NO; break; }
                    }
                } else {
                    for (NSString *w in words[i]) if (RTSameRoot(w, c)) match = YES;
                }
                if (match) return names[i];
            }
        }
    }
    NSArray *cwords = country.length ? countryWords[country.uppercaseString] : nil;
    for (NSUInteger i = 0; i < names.count; i++)
        for (NSString *w in words[i])
            for (NSString *c in cwords) if (RTSameRoot(w, c)) return names[i];
    return nil;
}

@end
