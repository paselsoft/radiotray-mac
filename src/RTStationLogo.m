#import "RTStationLogo.h"
#import <CommonCrypto/CommonDigest.h>
#import <ImageIO/ImageIO.h>

static NSString *const RTRadioBrowserHost = @"de1.api.radio-browser.info";
static const NSInteger RTSmallLogo = 100;   // sotto i 100 pixel (una favicon) si cerca un logo più grande su TuneIn

@interface RTStationLogo ()
@property (nonatomic, strong) NSCache<NSString *, NSData *> *memory;
@property (nonatomic, strong) NSMutableSet<NSString *> *missing;
@property (nonatomic, copy) NSString *cacheDir;
@end

@implementation RTStationLogo

+ (instancetype)shared
{
    static RTStationLogo *shared;
    static dispatch_once_t once;
    dispatch_once(&once, ^{ shared = [RTStationLogo new]; });
    return shared;
}

- (instancetype)init
{
    if ((self = [super init])) {
        _memory = [NSCache new];
        _missing = [NSMutableSet set];
        NSString *caches = NSSearchPathForDirectoriesInDomains(NSCachesDirectory, NSUserDomainMask, YES).firstObject
                           ?: NSTemporaryDirectory();
        _cacheDir = [caches stringByAppendingPathComponent:@"io.github.paselsoft.radiotray-mac/loghi"];
        [[NSFileManager defaultManager] createDirectoryAtPath:_cacheDir withIntermediateDirectories:YES attributes:nil error:NULL];
    }
    return self;
}

+ (NSString *)bestFaviconFromJSON:(NSData *)data
{
    return [self faviconsFromJSON:data].firstObject;
}

+ (NSArray<NSString *> *)faviconsFromJSON:(NSData *)data
{
    NSMutableArray *out = [NSMutableArray array];
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![root isKindOfClass:[NSArray class]]) return out;
    for (NSDictionary *s in (NSArray *)root) {
        if (![s isKindOfClass:[NSDictionary class]]) continue;
        NSString *f = [s[@"favicon"] isKindOfClass:[NSString class]] ? s[@"favicon"] : @"";
        f = [f stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
        NSString *lower = f.lowercaseString;
        if (!([lower hasPrefix:@"http://"] || [lower hasPrefix:@"https://"])) continue;
        if ([lower containsString:@".svg"] || [lower containsString:@"facebook.com"]) continue;
        if (![out containsObject:f]) [out addObject:f];
    }
    return out;
}

+ (NSString *)homepageHostFromJSON:(NSData *)data
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    if (![root isKindOfClass:[NSArray class]]) return nil;
    for (NSDictionary *s in (NSArray *)root) {
        if (![s isKindOfClass:[NSDictionary class]] || ![s[@"homepage"] isKindOfClass:[NSString class]]) continue;
        NSString *host = [NSURL URLWithString:[s[@"homepage"] stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]]].host.lowercaseString;
        if ([host hasPrefix:@"www."]) host = [host substringFromIndex:4];
        if (host.length > 3 && [host containsString:@"."]) return host;
    }
    return nil;
}

+ (NSURL *)tuneInSearchURL:(NSString *)query
{
    NSURLComponents *c = [NSURLComponents componentsWithString:@"https://opml.radiotime.com/Search.ashx"];
    c.queryItems = @[[NSURLQueryItem queryItemWithName:@"query" value:query ?: @""],
                     [NSURLQueryItem queryItemWithName:@"render" value:@"json"]];
    return c.URL;
}

/// Solo lettere e cifre, minuscole e senza accenti: "SmoothJazz.com Global" → "smoothjazzcomglobal".
static NSString *RTCompact(NSString *text)
{
    NSString *folded = [text ?: @"" stringByFoldingWithOptions:NSCaseInsensitiveSearch | NSDiacriticInsensitiveSearch locale:nil];
    NSMutableString *out = [NSMutableString string];
    for (NSUInteger i = 0; i < folded.length; i++) {
        unichar c = [folded characterAtIndex:i];
        if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) [out appendFormat:@"%C", c];
    }
    return out;
}

+ (NSString *)tuneInLogoFromJSON:(NSData *)data name:(NSString *)name host:(NSString *)host
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    NSArray *body = [root isKindOfClass:[NSDictionary class]] && [root[@"body"] isKindOfClass:[NSArray class]] ? root[@"body"] : nil;
    // le parole del nome (almeno due lettere)
    NSMutableArray<NSString *> *words = [NSMutableArray array];
    for (NSString *w in [(name ?: @"") componentsSeparatedByCharactersInSet:[[NSCharacterSet alphanumericCharacterSet] invertedSet]]) {
        NSString *c = RTCompact(w);
        if (c.length >= 2) [words addObject:c];
    }
    NSString *site = RTCompact(host);   // "smoothjazz.com" → "smoothjazzcom"
    // prima una stazione con tutte le parole del nome, poi una con il sito nel nome
    for (int bySiteOnly = 0; bySiteOnly < 2; bySiteOnly++)
    for (NSDictionary *item in body) {
        if (![item isKindOfClass:[NSDictionary class]] || ![item[@"item"] isEqual:@"station"]) continue;
        NSString *image = [item[@"image"] isKindOfClass:[NSString class]] ? item[@"image"] : @"";
        if (![image containsString:@"tunein.com/"]) continue;
        NSString *text = RTCompact([item[@"text"] isKindOfClass:[NSString class]] ? item[@"text"] : @"");
        BOOL ok;
        if (bySiteOnly) ok = site.length >= 6 && [text containsString:site];
        else {
            ok = words.count > 0;
            for (NSString *w in words) if (![text containsString:w]) { ok = NO; break; }
        }
        if (!ok) continue;
        // logoq (145×145) → logog (600×600), in https
        NSString *big = [image componentsSeparatedByString:@"?"].firstObject;
        big = [big stringByReplacingOccurrencesOfString:@"/images/logoq." withString:@"/images/logog."];
        if ([big hasPrefix:@"http://"]) big = [@"https://" stringByAppendingString:[big substringFromIndex:7]];
        return big;
    }
    return nil;
}

+ (NSInteger)pixelSizeOfImageData:(NSData *)data
{
    if (data.length == 0) return 0;
    CGImageSourceRef src = CGImageSourceCreateWithData((__bridge CFDataRef)data, NULL);
    if (!src) return 0;
    NSInteger best = 0;
    size_t count = CGImageSourceGetCount(src);
    for (size_t i = 0; i < count; i++) {
        NSDictionary *p = CFBridgingRelease(CGImageSourceCopyPropertiesAtIndex(src, i, NULL));
        NSInteger w = [p[(__bridge NSString *)kCGImagePropertyPixelWidth] integerValue], h = [p[(__bridge NSString *)kCGImagePropertyPixelHeight] integerValue];
        best = MAX(best, MIN(w, h));
    }
    CFRelease(src);
    return best;
}

/// Logo di TuneIn per la stazione: cerca per nome, poi per sito; completion(nil) se non lo trova.
- (void)tuneInLogoForName:(NSString *)name host:(NSString *)host completion:(void (^)(NSData *_Nullable data))completion
{
    NSMutableArray<NSString *> *queries = [NSMutableArray array];
    if (name.length) [queries addObject:name];
    if (host.length && ![queries containsObject:host]) [queries addObject:host];
    __block void (^next)(NSUInteger);
    __weak typeof(self) weakSelf = self;
    next = ^(NSUInteger i) {
        if (i >= queries.count) { completion(nil); next = nil; return; }
        [weakSelf get:[RTStationLogo tuneInSearchURL:queries[i]] completion:^(NSData *json) {
            NSString *logo = [RTStationLogo tuneInLogoFromJSON:json name:name host:host];
            if (!logo) { next(i + 1); return; }
            [weakSelf get:[NSURL URLWithString:logo] completion:^(NSData *d) {
                if ([RTStationLogo pixelSizeOfImageData:d] >= RTSmallLogo) { completion(d); next = nil; }
                else next(i + 1);
            }];
        }];
    };
    next(0);
}

- (NSString *)tuneInFileForKey:(NSString *)key
{
    return [[self fileForKey:key] stringByAppendingPathExtension:@"tunein"];
}

/// Logo piccolo in cache: si prova TuneIn una volta al mese.
- (BOOL)shouldUpgradeLogo:(NSData *)data url:(NSString *)url
{
    if ([RTStationLogo pixelSizeOfImageData:data] >= RTSmallLogo) return NO;
    NSDate *date = [[NSFileManager defaultManager] attributesOfItemAtPath:[self tuneInFileForKey:url] error:NULL].fileModificationDate;
    return !(date && -date.timeIntervalSinceNow < 30 * 24 * 3600);
}

- (NSString *)fileForKey:(NSString *)key
{
    const char *s = key.UTF8String;
    unsigned char digest[CC_SHA256_DIGEST_LENGTH];
    CC_SHA256(s, (CC_LONG)strlen(s), digest);
    NSMutableString *hex = [NSMutableString string];
    for (int i = 0; i < CC_SHA256_DIGEST_LENGTH; i++) [hex appendFormat:@"%02x", digest[i]];
    return [self.cacheDir stringByAppendingPathComponent:hex];
}

- (NSString *)missingFileForKey:(NSString *)key
{
    return [[self fileForKey:key] stringByAppendingPathExtension:@"nessuno"];
}

- (void)forgetStationURL:(NSString *)url
{
    [self.memory removeObjectForKey:url];
    [self.missing removeObject:url];
    [[NSFileManager defaultManager] removeItemAtPath:[self fileForKey:url] error:NULL];
    [[NSFileManager defaultManager] removeItemAtPath:[self missingFileForKey:url] error:NULL];
}

- (BOOL)knownMissingForStationURL:(NSString *)url
{
    if ([self.missing containsObject:url]) return YES;
    // la ricerca senza risultati si ripete dopo una settimana (l'archivio si arricchisce)
    NSDate *date = [[NSFileManager defaultManager] attributesOfItemAtPath:[self missingFileForKey:url] error:NULL].fileModificationDate;
    if (date && -date.timeIntervalSinceNow < 7 * 24 * 3600) {
        [self.missing addObject:url];
        return YES;
    }
    return NO;
}

+ (NSString *)knownLogoForURL:(NSString *)url
{
    // web radio di Radio Monte Carlo: il loro logo dal sito di RMC, perché l'archivio Radio Browser non conosce gli
    // indirizzi edge.radiomontecarlo.net (la 014, Music Star Mina, ha il logo di RMC)
    static NSDictionary<NSString *, NSString *> *rmc;
    static dispatch_once_t once;
    dispatch_once(&once, ^{
        rmc = @{
        @"001": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfSElUU19XZWJSYWRpby0xNjAxNTI4MjA4MzE4LTMuanBnLXJtY19oaXRzLTMuanBn/-/0/0?r=e03719966665665d902cd409e6162b62",
        @"002": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfQnVkZGhhLUJhcl9NQ19XZWJSYWRpby0xNjYzNTc2NjI5NDI2LTIuanBnLXJtY19idWRkaGFfYmFyX21vbnRlX2NhcmxvX19fcmFkaW8tMi5qcGc/-/0/0?r=69c342c93c72a467bc4a4d4d21dc45a5",
        @"003": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfUkJfV2ViUmFkaW8tMTYwMTUyODc4MjI5Ni0yLmpwZy1yYWRpb19tb250ZV9jYXJsb19yX2ItMi5qcGc/-/0/0?r=e23f3b85bd59e30b94b5f03ea46eee30",
        @"004": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfQ09PTF9XZWJSYWRpby0xNjAxNTI3OTYzMDE1LTIuanBnLXJtY19jb29sLTIuanBn/-/0/0?r=d19f9da37b774c754b093306a3286f49",
        @"005": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfSVRBTElBX1dlYlJhZGlvLTE2MDE1MjgzMTIyNDktMi5qcGctcm1jX2l0YWxpYS0yLmpwZw/-/0/0?r=469f231ef9b39dceec5c7a35416bf7db",
        @"006": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfTE9WRVNPTkdfV2ViUmFkaW8tMTYwMTUyODM3MjA5MS0yLmpwZy1ybWNfbG92ZV9zb25ncy0yLmpwZw/-/0/0?r=9be45394807c9a67d7dbeeac76938cf8",
        @"007": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfR1JFQVRTX1dlYlJhZGlvLTE2MDE1MjgxNDU2OTAtMi5qcGctcm1jX2dyZWF0X2FydGlzdHMtMi5qcGc/-/0/0?r=f1b88deae26714235095a3eab161dd04",
        @"008": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfODBfV2ViUmFkaW8tMTYwMTUyNzczNjc2My0yLmpwZy1ybWNfODAtMi5qcGc/-/0/0?r=9aea69577e5f16f5c2f315fa43f89832",
        @"009": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfOTBfV2ViUmFkaW8tMTYwMTUyNzgwNDM5My0yLmpwZy1ybWNfOTAtMi5qcGc/-/0/0?r=f0b7e3e3fbb974ecf8efc50d592191f8",
        @"010": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfTUFSSU5FX1dlYlJhZGlvLTE2MDE1Mjg0NDM3MDktMi5qcGctcm1jX21hcmluZS0yLmpwZw/-/0/0?r=2005faa852aaaf29d177d9a608ad28a4",
        @"011": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfTkVXQ0xBU1NJQ19XZWJSYWRpby0xNjAxNTI4NjE0MDk4LTIuanBnLXJtY19uZXdfY2xhc3NpY3MtMi5qcGc/-/0/0?r=266543f853714796d3a116265433a94f",
        @"012": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfTUNTdG9yeV9XZWJSYWRpby0xNjAxNTI4NTMzMzk3LTIuanBnLW1vbnRlX2NhcmxvX25pZ2h0c19zdG9yeS0yLmpwZw/-/0/0?r=74847a5d03b0d5ae4ab5a1b8514ba7fb",
        @"014": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8wNS9jcm9wcGVkLWZhdmljb25fMS0xLnBuZw/-/0/0?r=073a79d0fa661589553336655a8ac844",
        @"015": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfUk9NQU5USUNfUk9DS19XZWJSYWRpby0xNjAxNTI4ODU5NTY5LTIuanBnLXJvbWFudGljX3JvY2stMi5qcGc/-/0/0?r=176c4f962c5d461cf6e8da30c2780ab3",
        @"016": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfQUNPVVNUSUNfV2ViUmFkaW8tMTYwMTUyOTMxODkwNy0yLmpwZy1yYWRpb19tb250ZV9jYXJsb19hY291c3RpYy0yLmpwZw/-/0/0?r=7c8c561b274f7cf9b0e567ee3f5e655b",
        @"017": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfQkxVRU1PT05fV2ViUmFkaW8tMTY2Njg1NjkzMTkyMi0zLmpwZy1ibHVlbW9vbi0zLmpwZw/-/0/0?r=c65d9167ecb6ef31c78faa5842b03b12",
        @"018": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfUEFSVFlfV2ViUmFkaW8tMTYwMTUyODY5MTI1NS0yLmpwZy1ybWNfcGFydHktMi5qcGc/-/0/0?r=43e3ce305664a9cb9110e7898ed8f996",
        @"019": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfSkFaWl9XZWJSYWRpby0xNjQxMjkxMTg2MjIzLTIuanBnLXJhZGlvX21vbnRlX2NhcmxvX2phenotMi5qcGc/-/0/0?r=0734ac952c658baffc80b6d66b3c7a46",
        @"020": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfVklQTG91bmdlX1dlYlJhZGlvLTE2MDE1Mjg5ODMxNDUtMi5qcGctcm1jX3ZpcF9sb3VuZ2UtMi5qcGc/-/0/0?r=82da301ef23346551bbc47a6b87360c0",
        @"021": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfUlVOTklOR19XZWJSYWRpby0xNjAxNTI4OTE4Mzc3LTIuanBnLXJ1bm5pbmdfcmFkaW8tMi5qcGc/-/0/0?r=8b6e38f6090c5230243cf633925b02a7",
        @"022": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfVk9ZQUdFX1dlYlJhZGlvLTE2MDE1MjkwMzU4ODktMi5qcGctcmFkaW9fbW9udGVfY2FybG9fdm95YWdlX3ZveWFnZS0yLmpwZw/-/0/0?r=2eec13da498095d056ab92a8b9d39e19",
        @"023": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfRklUTkVTU19XZWJSYWRpby0xNjAxNTI4MDg3MTQzLTIuanBnLWd5bV9yYWRpby0yLmpwZw/-/0/0?r=1d44cc9a71f5846bc86c0660ce00df94",
        @"025": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfRElTQ09GVU5LX1dlYlJhZGlvLTE2MDE1MjgwMjc0NTAtMi5qcGctcmFkaW9fbW9udGVfY2FybG9fZGlzY29fZnVuay0yLmpwZw/-/0/0?r=06eb2ddffdb97e7152e23ab50f34765f",
        @"026": @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfUExBTkVUX1dlYlJhZGlvX3NwZWNpYWwtMTY1MDQ0NzIyMzA4Mi0yLmpwZy1wbGFuZXQtMi5qcGc/-/0/0?r=9e150cdc4f8f972a0aa3ea1d63eb0afe",
        };
    });
    NSString *u = url.lowercaseString ?: @"";
    // Radio 105 e le sue web radio (105 Hits, 105 Classics…): il logo di 105
    if ([u containsString:@"unitedradio.it/radio105."] || [u containsString:@"unitedradio.it/105"])
        return @"https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cuMTA1Lm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8wMy9sb2dvX2NvbG9yZWQucG5n/-/0/0?r=7a2735470f07c50e2cbe26fd2470a4e8";
    // radio Rai (Radio 1, 2, 3 e Isoradio): logo di RaiPlay Sound, come per il programma in onda (src/RTOnAir.m)
    static NSDictionary<NSString *, NSString *> *rai;
    static dispatch_once_t raiOnce;
    dispatch_once(&raiOnce, ^{
        rai = @{
        @"/1.mp3": @"https://www.raiplaysound.it/dl/img/2023/04/19/1681890954745_logo-radio-1-2048x2048.png",
        @"/2.mp3": @"https://www.raiplaysound.it/dl/img/2021/12/09/1639047094089_radio-2_600x6001.png",
        @"/3.mp3": @"https://www.raiplaysound.it/dl/img/2021/12/09/1639049150856_Radio%203_Logo%20RGB.png",
        @"/6.mp3": @"https://www.raiplaysound.it/dl/img/2021/12/09/1639049177629_radio-isoradio_600x6001.png",
        @"cont=162834": @"https://www.raiplaysound.it/dl/img/2023/04/19/1681890954745_logo-radio-1-2048x2048.png",
        @"cont=162063": @"https://www.raiplaysound.it/dl/img/2021/12/09/1639047094089_radio-2_600x6001.png",
        @"cont=162841": @"https://www.raiplaysound.it/dl/img/2021/12/09/1639049150856_Radio%203_Logo%20RGB.png",
        @"cont=173875": @"https://www.raiplaysound.it/dl/img/2021/12/09/1639049177629_radio-isoradio_600x6001.png",
        };
    });
    if ([u containsString:@"icestreaming.rai.it"]) {
        NSString *path = [u componentsSeparatedByString:@"?"].firstObject;
        for (NSString *k in rai) if ([k hasPrefix:@"/"] && [path hasSuffix:k]) return rai[k];
    }
    if ([u containsString:@"mediapolis.rai.it"]) {
        for (NSString *k in rai) {
            if (![k hasPrefix:@"cont="]) continue;
            NSRange r = [u rangeOfString:k];
            if (r.location != NSNotFound && (NSMaxRange(r) == u.length || ![[NSCharacterSet decimalDigitCharacterSet] characterIsMember:[u characterAtIndex:NSMaxRange(r)]])) return rai[k];
        }
    }
    NSRegularExpression *re = [NSRegularExpression regularExpressionWithPattern:@"(unitedradio\\.it|radiomontecarlo\\.net)/rmcweb(\\d{3})\\b" options:0 error:NULL];
    NSTextCheckingResult *m = [re firstMatchInString:u options:0 range:NSMakeRange(0, u.length)];
    return m ? rmc[[u substringWithRange:[m rangeAtIndex:2]]] : nil;
}

- (NSData *)cachedLogoForStationURL:(NSString *)url image:(NSString *)image
{
    if (!image.length) image = [RTStationLogo knownLogoForURL:url];
    if (image.length) {
        NSString *lower = image.lowercaseString;
        BOOL web = [lower hasPrefix:@"http://"] || [lower hasPrefix:@"https://"];
        NSData *d = [self.memory objectForKey:image] ?: (web ? [NSData dataWithContentsOfFile:[self fileForKey:image]]
                                                            : [NSData dataWithContentsOfFile:image.stringByExpandingTildeInPath]);
        if (d) [self.memory setObject:d forKey:image];
        return d;
    }
    NSData *d = [self.memory objectForKey:url] ?: [NSData dataWithContentsOfFile:[self fileForKey:url]];
    if (d) [self.memory setObject:d forKey:url];
    return d;
}

- (void)get:(NSURL *)url completion:(void (^)(NSData *data))completion
{
    if (!url) {
        completion(nil);
        return;
    }
    NSMutableURLRequest *req = [NSMutableURLRequest requestWithURL:url];
    req.timeoutInterval = 12;
    // alcuni siti (Wikipedia) rifiutano i programmi che non si presentano con nome e indirizzo
    [req setValue:@"RadioTray-Mac/1.5 (https://github.com/paselsoft/radiotray-mac)" forHTTPHeaderField:@"User-Agent"];
    [[[NSURLSession sharedSession] dataTaskWithRequest:req completionHandler:^(NSData *d, NSURLResponse *r, NSError *e) {
        NSInteger code = [r isKindOfClass:[NSHTTPURLResponse class]] ? [(NSHTTPURLResponse *)r statusCode] : 0;
        completion(code == 200 && d.length ? d : nil);
    }] resume];
}

- (void)logoForStation:(NSString *)name url:(NSString *)url image:(NSString *)image completion:(RTLogoCompletion)completion
{
    if (!image.length) image = [RTStationLogo knownLogoForURL:url];   // web radio di RMC
    void (^done)(NSData *) = ^(NSData *d) { dispatch_async(dispatch_get_main_queue(), ^{ completion(d); }); };

    // 1. immagine scelta dall'utente nel file delle stazioni
    if (image.length) {
        NSString *lower = image.lowercaseString;
        if ([lower hasPrefix:@"http://"] || [lower hasPrefix:@"https://"]) {
            NSData *cachedImage = [self cachedLogoForStationURL:url image:image];
            if (cachedImage) {
                done(cachedImage);
                return;
            }
            __weak typeof(self) weakSelf = self;
            [self get:[NSURL URLWithString:image] completion:^(NSData *d) {
                if (d.length) {
                    [d writeToFile:[weakSelf fileForKey:image] atomically:YES];
                    dispatch_async(dispatch_get_main_queue(), ^{ [weakSelf.memory setObject:d forKey:image]; });
                }
                done(d);
            }];
        } else {
            done([NSData dataWithContentsOfFile:image.stringByExpandingTildeInPath]);
        }
        return;
    }

    // 2. cache (un logo piccolo, come una favicon, si prova a sostituire con quello grande di TuneIn)
    NSData *cached = [self.memory objectForKey:url] ?: [NSData dataWithContentsOfFile:[self fileForKey:url]];
    if ((cached && ![self shouldUpgradeLogo:cached url:url]) || (!cached && [self knownMissingForStationURL:url])) {
        if (cached) [self.memory setObject:cached forKey:url];
        done(cached);
        return;
    }

    // 3. archivio Radio Browser: per indirizzo, poi per nome
    __weak typeof(self) weakSelf = self;
    void (^save)(NSData *) = ^(NSData *logo) {
        dispatch_async(dispatch_get_main_queue(), ^{
            typeof(self) strongSelf = weakSelf;
            if (logo) {
                [strongSelf.memory setObject:logo forKey:url];
                [logo writeToFile:[strongSelf fileForKey:url] atomically:YES];
            } else {
                [strongSelf.missing addObject:url];
                [[NSData data] writeToFile:[strongSelf missingFileForKey:url] atomically:YES];
            }
            completion(logo);
        });
    };
    // logo piccolo (o nessuno): si cerca quello grande su TuneIn, altrimenti resta quello piccolo
    __block NSString *siteHost = nil;
    void (^store)(NSData *) = ^(NSData *logo) {
        if ([RTStationLogo pixelSizeOfImageData:logo] >= RTSmallLogo) { save(logo); return; }
        [weakSelf tuneInLogoForName:name host:siteHost completion:^(NSData *big) {
            [[NSData data] writeToFile:[weakSelf tuneInFileForKey:url] atomically:YES];
            save(big ?: logo);
        }];
    };
    NSURLComponents *byURL = [NSURLComponents new];
    byURL.scheme = @"https";
    byURL.host = RTRadioBrowserHost;
    byURL.path = @"/json/stations/byurl";
    byURL.queryItems = @[[NSURLQueryItem queryItemWithName:@"url" value:url]];
    if (cached) {   // in cache c'è già il logo piccolo: basta il sito della radio (da Radio Browser) e TuneIn
        [self get:byURL.URL completion:^(NSData *d1) {
            siteHost = [RTStationLogo homepageHostFromJSON:d1];
            store(cached);
        }];
        return;
    }
    // si provano i loghi uno dopo l'altro finché uno si scarica
    __block void (^tryNext)(NSArray<NSString *> *);
    void (^download)(NSArray<NSString *> *) = ^(NSArray<NSString *> *candidates) { tryNext(candidates); };
    tryNext = ^(NSArray<NSString *> *candidates) {
        if (candidates.count == 0) {
            store(nil);
            tryNext = nil;   // spezza il riferimento circolare del blocco
            return;
        }
        NSArray *rest = [candidates subarrayWithRange:NSMakeRange(1, candidates.count - 1)];
        [self get:[NSURL URLWithString:candidates[0]] completion:^(NSData *d) {
            if (d.length > 100 && [RTStationLogo pixelSizeOfImageData:d] > 0) {   // un'immagine, non una pagina di errore
                store(d);
                tryNext = nil;
            } else {
                NSLog(@"RadioTray: logo non scaricabile: %@", candidates[0]);
                tryNext(rest);
            }
        }];
    };
    [self get:byURL.URL completion:^(NSData *d1) {
        NSArray *byURLLogos = [RTStationLogo faviconsFromJSON:d1];
        siteHost = [RTStationLogo homepageHostFromJSON:d1];
        NSURLComponents *byName = [NSURLComponents new];
        byName.scheme = @"https";
        byName.host = RTRadioBrowserHost;
        byName.path = @"/json/stations/search";
        byName.queryItems = @[[NSURLQueryItem queryItemWithName:@"name" value:name],
                              [NSURLQueryItem queryItemWithName:@"order" value:@"clickcount"],
                              [NSURLQueryItem queryItemWithName:@"reverse" value:@"true"],
                              [NSURLQueryItem queryItemWithName:@"limit" value:@"10"]];
        [self get:byName.URL completion:^(NSData *d2) {
            NSMutableArray *all = [byURLLogos mutableCopy];
            for (NSString *f in [RTStationLogo faviconsFromJSON:d2]) if (![all containsObject:f]) [all addObject:f];
            if (!siteHost) siteHost = [RTStationLogo homepageHostFromJSON:d2];
            download(all);
        }];
    }];
}

@end
