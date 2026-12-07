#import "RTPodcasts.h"
#import "RTArtwork.h"

const NSUInteger RTMaxEpisodes = 5;
NSString *const RTSiteEpisodesURL = @"https://paselsoft.github.io/radiotray-mac/puntate.json";

@implementation RTPodcasts

+ (NSString *)feedURLFromJSON:(NSData *)data name:(NSString *)name publisher:(NSString *)publisher
{
    if (!data) return nil;
    id root = [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL];
    NSArray *results = [root isKindOfClass:[NSDictionary class]] ? root[@"results"] : nil;
    if (![results isKindOfClass:[NSArray class]]) return nil;
    NSString *n = [RTArtwork normalized:name ?: @""], *p = [RTArtwork normalized:publisher ?: @""];
    if (!n.length || !p.length) return nil;
    for (NSDictionary *item in results) {
        if (![item isKindOfClass:[NSDictionary class]]) continue;
        NSString *collection = [item[@"collectionName"] isKindOfClass:[NSString class]] ? item[@"collectionName"] : @"";
        NSString *artist = [item[@"artistName"] isKindOfClass:[NSString class]] ? item[@"artistName"] : @"";
        if (![[RTArtwork normalized:collection] isEqualToString:n] || ![[RTArtwork normalized:artist] isEqualToString:p]) continue;
        NSString *feed = [item[@"feedUrl"] isKindOfClass:[NSString class]] ? item[@"feedUrl"] : nil;
        if ([feed.lowercaseString hasPrefix:@"http"]) return feed;
    }
    return nil;
}

static NSString *RTOneLine(NSString *s)
{
    NSArray *parts = [s componentsSeparatedByCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    return [[parts filteredArrayUsingPredicate:[NSPredicate predicateWithFormat:@"length > 0"]] componentsJoinedByString:@" "];
}

/// Testo di un elemento XML semplice: CDATA tolto, entità più comuni sciolte.
static NSString *RTXMLText(NSString *s)
{
    s = [s stringByReplacingOccurrencesOfString:@"<![CDATA[" withString:@""];
    s = [s stringByReplacingOccurrencesOfString:@"]]>" withString:@""];
    for (NSArray *p in @[@[@"&lt;", @"<"], @[@"&gt;", @">"], @[@"&quot;", @"\""], @[@"&apos;", @"'"], @[@"&#39;", @"'"], @[@"&amp;", @"&"]])
        s = [s stringByReplacingOccurrencesOfString:p[0] withString:p[1]];
    return RTOneLine(s);
}

/// Lettura di riserva, tollerante, quando il lettore XML rifiuta il feed: si cercano gli elementi delle puntate nel testo.
+ (NSArray<NSDictionary *> *)episodesFromLooseRSS:(NSString *)text max:(NSUInteger)max
{
    NSMutableArray *list = [NSMutableArray array];
    NSRegularExpression *itemRe = [NSRegularExpression regularExpressionWithPattern:@"<item[\\s>].*?</item>" options:NSRegularExpressionDotMatchesLineSeparators error:NULL];
    NSString *(^find)(NSString *, NSString *) = ^NSString *(NSString *item, NSString *pattern) {
        NSRegularExpression *re = [NSRegularExpression regularExpressionWithPattern:pattern options:NSRegularExpressionDotMatchesLineSeparators | NSRegularExpressionCaseInsensitive error:NULL];
        NSTextCheckingResult *m = [re firstMatchInString:item options:0 range:NSMakeRange(0, item.length)];
        return m && [m rangeAtIndex:1].location != NSNotFound ? [item substringWithRange:[m rangeAtIndex:1]] : nil;
    };
    for (NSTextCheckingResult *m in [itemRe matchesInString:text options:0 range:NSMakeRange(0, text.length)]) {
        NSString *item = [text substringWithRange:m.range];
        NSString *enclosure = find(item, @"(<enclosure\\b[^>]*>)");
        NSString *url = enclosure ? find(enclosure, @"\\burl\\s*=\\s*[\"']([^\"']+)") : nil;
        NSString *type = enclosure ? find(enclosure, @"\\btype\\s*=\\s*[\"']([^\"']+)") : nil;
        url = [RTXMLText(url ?: @"") stringByReplacingOccurrencesOfString:@" " withString:@""];
        if (![url.lowercaseString hasPrefix:@"http"] || (type.length && ![type.lowercaseString hasPrefix:@"audio/"])) continue;
        NSMutableDictionary *e = [NSMutableDictionary dictionaryWithDictionary:@{ @"url": url, @"title": RTXMLText(find(item, @"<title>(.*?)</title>") ?: @"") }];
        NSDate *d = [self dateFromRFC822:find(item, @"<pubDate>(.*?)</pubDate>")];
        if (d) e[@"date"] = d;
        NSString *img = find(item, @"<itunes:image[^>]*href\\s*=\\s*[\"']([^\"']+)");
        if ([img.lowercaseString hasPrefix:@"http"]) e[@"image"] = RTXMLText(img);
        NSTimeInterval dur = [self durationFromString:find(item, @"<itunes:duration>(.*?)</itunes:duration>")];
        if (dur > 0) e[@"duration"] = @(dur);
        [list addObject:e];
    }
    NSArray *sorted = [list sortedArrayWithOptions:NSSortStable usingComparator:^NSComparisonResult(NSDictionary *a, NSDictionary *b) {
        return [(b[@"date"] ?: [NSDate distantPast]) compare:(a[@"date"] ?: [NSDate distantPast])];
    }];
    return sorted.count > max ? [sorted subarrayWithRange:NSMakeRange(0, max)] : sorted;
}

+ (NSArray<NSDictionary *> *)episodesFromRSS:(NSData *)data max:(NSUInteger)max
{
    if (!data.length) return nil;
    NSError *xmlError = nil;
    NSXMLDocument *doc = [[NSXMLDocument alloc] initWithData:data options:NSXMLNodeLoadExternalEntitiesNever error:&xmlError];
    if (!doc || ![doc.rootElement.localName isEqualToString:@"rss"]) {
        NSString *text = [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding]
                         ?: [[NSString alloc] initWithData:data encoding:NSISOLatin1StringEncoding];
        if (![text containsString:@"<rss"]) return nil;
        NSLog(@"RadioTray: feed letto con la lettura di riserva (%@)", xmlError.localizedDescription ?: @"radice non rss");
        return [self episodesFromLooseRSS:text max:max];
    }
    NSMutableArray<NSDictionary *> *list = [NSMutableArray array];
    for (NSXMLElement *item in [doc nodesForXPath:@"//*[local-name()='item']" error:NULL]) {
        if (![item isKindOfClass:[NSXMLElement class]]) continue;
        NSMutableDictionary *e = [NSMutableDictionary dictionaryWithDictionary:@{ @"title": @"", @"url": @"" }];
        for (NSXMLNode *node in item.children) {
            if (![node isKindOfClass:[NSXMLElement class]]) continue;
            NSXMLElement *el = (NSXMLElement *)node;
            NSString *local = el.localName;
            if ([local isEqualToString:@"title"] && !el.URI.length) {
                e[@"title"] = RTOneLine(el.stringValue ?: @"");
            } else if ([local isEqualToString:@"pubDate"]) {
                NSDate *d = [self dateFromRFC822:el.stringValue];
                if (d) e[@"date"] = d;
            } else if ([local isEqualToString:@"enclosure"]) {
                NSString *type = [el attributeForName:@"type"].stringValue.lowercaseString ?: @"";
                NSString *url = [[el attributeForName:@"url"].stringValue stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
                if (url.length && (!type.length || [type hasPrefix:@"audio/"])) e[@"url"] = url;
            } else if ([local isEqualToString:@"duration"]) {
                NSTimeInterval d = [self durationFromString:el.stringValue];
                if (d > 0) e[@"duration"] = @(d);
            } else if ([local isEqualToString:@"image"]) {
                NSString *href = [[el attributeForName:@"href"].stringValue stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
                if ([href.lowercaseString hasPrefix:@"http"]) e[@"image"] = href;
            }
        }
        if ([[e[@"url"] lowercaseString] hasPrefix:@"http"]) [list addObject:e];
    }
    // di solito il feed è già dalla più recente, ma non sempre (a parità di data resta l'ordine del feed)
    NSArray *sorted = [list sortedArrayWithOptions:NSSortStable usingComparator:^NSComparisonResult(NSDictionary *a, NSDictionary *b) {
        NSDate *da = a[@"date"] ?: [NSDate distantPast], *db = b[@"date"] ?: [NSDate distantPast];
        return [db compare:da];
    }];
    return sorted.count > max ? [sorted subarrayWithRange:NSMakeRange(0, max)] : sorted;
}

+ (NSArray<NSDictionary *> *)episodesFromSiteJSON:(NSData *)data radio:(NSString *)radio show:(NSString *)show
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    id radios = [root isKindOfClass:[NSDictionary class]] ? root[@"radios"] : nil;
    id shows = [radios isKindOfClass:[NSDictionary class]] ? radios[radio ?: @""] : nil;
    id list = [shows isKindOfClass:[NSDictionary class]] ? shows[show ?: @""] : nil;
    if (![list isKindOfClass:[NSArray class]]) return nil;
    NSISO8601DateFormatter *iso = [NSISO8601DateFormatter new];
    NSMutableArray *out = [NSMutableArray array];
    for (id o in list) {
        if (![o isKindOfClass:[NSDictionary class]] || ![o[@"url"] isKindOfClass:[NSString class]] || ![[o[@"url"] lowercaseString] hasPrefix:@"http"]) continue;
        NSMutableDictionary *e = [NSMutableDictionary dictionaryWithDictionary:@{ @"url": o[@"url"], @"title": [o[@"title"] isKindOfClass:[NSString class]] ? o[@"title"] : @"" }];
        if ([o[@"image"] isKindOfClass:[NSString class]] && [o[@"image"] hasPrefix:@"http"]) e[@"image"] = o[@"image"];
        NSDate *d = [o[@"date"] isKindOfClass:[NSString class]] ? [iso dateFromString:o[@"date"]] : nil;
        if (d) e[@"date"] = d;
        [out addObject:e];
    }
    return out.count ? out : nil;
}

+ (NSTimeInterval)durationFromString:(NSString *)text
{
    NSArray *parts = [[text ?: @"" stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]] componentsSeparatedByString:@":"];
    if (parts.count > 3) return 0;
    double total = 0;
    for (NSString *p in parts) {
        NSScanner *sc = [NSScanner scannerWithString:p];
        double v = 0;
        if (![sc scanDouble:&v] || !sc.isAtEnd || v < 0) return 0;
        total = total * 60 + v;
    }
    return total;
}

+ (NSString *)clock:(NSTimeInterval)seconds
{
    long s = (long)MAX(0, floor(seconds));
    return s >= 3600 ? [NSString stringWithFormat:@"%ld:%02ld:%02ld", s / 3600, s / 60 % 60, s % 60]
                     : [NSString stringWithFormat:@"%ld:%02ld", s / 60, s % 60];
}

+ (NSArray<NSDictionary *> *)episodesFromRaiProgramJSON:(NSData *)data max:(NSUInteger)max
{
    id root = data ? [NSJSONSerialization JSONObjectWithData:data options:0 error:NULL] : nil;
    NSDictionary *block = [root isKindOfClass:[NSDictionary class]] && [root[@"block"] isKindOfClass:[NSDictionary class]] ? root[@"block"] : nil;
    NSArray *cards = [block[@"cards"] isKindOfClass:[NSArray class]] ? block[@"cards"] : nil;
    if (!cards) return nil;
    NSString *(^str)(id, NSString *) = ^NSString *(id d, NSString *k) {
        id v = [d isKindOfClass:[NSDictionary class]] ? d[k] : nil;
        return [v isKindOfClass:[NSString class]] ? [v stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]] : @"";
    };
    NSDateFormatter *f = [NSDateFormatter new];
    f.locale = [NSLocale localeWithLocaleIdentifier:@"en_US_POSIX"];
    f.timeZone = [NSTimeZone timeZoneForSecondsFromGMT:0];
    f.dateFormat = @"dd-MM-yyyy";
    NSMutableArray *list = [NSMutableArray array];
    for (id card in cards) {
        id audio = [card isKindOfClass:[NSDictionary class]] ? card[@"audio"] : nil;
        NSString *url = str(audio, @"url");
        if (![url.lowercaseString hasPrefix:@"http"]) continue;
        NSMutableDictionary *e = [NSMutableDictionary dictionary];
        e[@"url"] = url;
        e[@"title"] = str(card, @"episode_title").length ? str(card, @"episode_title") : str(card, @"title");
        NSTimeInterval d = [self durationFromString:str(audio, @"duration")];
        if (d > 0) e[@"duration"] = @(d);
        NSDate *day = [f dateFromString:str(card, @"create_date")];
        if (day) e[@"date"] = [day dateByAddingTimeInterval:12 * 3600];   // a mezzogiorno: il giorno giusto in ogni fuso
        NSString *img = str(card, @"image").length ? str(card, @"image") : str(audio, @"poster");
        if ([img hasPrefix:@"/"]) img = [@"https://www.raiplaysound.it" stringByAppendingString:img];
        if ([img.lowercaseString hasPrefix:@"http"]) e[@"image"] = img;
        [list addObject:e];
    }
    NSArray *sorted = [list sortedArrayWithOptions:NSSortStable usingComparator:^NSComparisonResult(NSDictionary *a, NSDictionary *b) {
        return [(b[@"date"] ?: [NSDate distantPast]) compare:(a[@"date"] ?: [NSDate distantPast])];
    }];
    return sorted.count > max ? [sorted subarrayWithRange:NSMakeRange(0, max)] : sorted;
}

+ (NSDate *)dateFromRFC822:(NSString *)text
{
    if (!text.length) return nil;
    NSRegularExpression *re = [NSRegularExpression regularExpressionWithPattern:
        @"(\\d{1,2})\\s+([A-Za-z]{3})[a-z]*\\s+(\\d{4})\\s+(\\d{1,2}):(\\d{2})(?::(\\d{2}))?\\s*(GMT|UTC?|Z|[+-]\\d{4}|[A-Z]{3})?" options:0 error:NULL];
    NSTextCheckingResult *m = [re firstMatchInString:text options:0 range:NSMakeRange(0, text.length)];
    if (!m) return nil;
    NSString *(^group)(NSUInteger) = ^NSString *(NSUInteger i) {
        NSRange r = [m rangeAtIndex:i];
        return r.location == NSNotFound ? nil : [text substringWithRange:r];
    };
    NSArray *months = @[@"jan", @"feb", @"mar", @"apr", @"may", @"jun", @"jul", @"aug", @"sep", @"oct", @"nov", @"dec"];
    NSUInteger month = [months indexOfObject:group(2).lowercaseString];
    if (month == NSNotFound) return nil;
    NSDateComponents *c = [NSDateComponents new];
    c.year = group(3).integerValue;
    c.month = (NSInteger)month + 1;
    c.day = group(1).integerValue;
    c.hour = group(4).integerValue;
    c.minute = group(5).integerValue;
    c.second = group(6).integerValue;
    NSCalendar *cal = [[NSCalendar alloc] initWithCalendarIdentifier:NSCalendarIdentifierGregorian];
    cal.timeZone = [NSTimeZone timeZoneForSecondsFromGMT:0];
    if (c.hour > 23 || c.minute > 59 || c.second > 59) return nil;
    NSDate *date = [cal dateFromComponents:c];
    // 31 febbraio e simili: il calendario li sposta al mese dopo
    NSDateComponents *back = [cal components:NSCalendarUnitDay | NSCalendarUnitMonth fromDate:date];
    if (!date || back.day != c.day || back.month != c.month) return nil;
    NSString *zone = group(7) ?: @"";
    NSInteger shift = 0;   // secondi da aggiungere per avere l'ora UTC
    if (zone.length == 5 && ([zone hasPrefix:@"+"] || [zone hasPrefix:@"-"])) {
        NSInteger minutes = [zone substringWithRange:NSMakeRange(1, 2)].integerValue * 60 + [zone substringWithRange:NSMakeRange(3, 2)].integerValue;
        shift = ([zone hasPrefix:@"+"] ? -minutes : minutes) * 60;
    } else if ([zone isEqualToString:@"EST"]) shift = 5 * 3600;
    else if ([zone isEqualToString:@"EDT"]) shift = 4 * 3600;
    else if ([zone isEqualToString:@"PST"]) shift = 8 * 3600;
    else if ([zone isEqualToString:@"PDT"]) shift = 7 * 3600;
    return [date dateByAddingTimeInterval:shift];
}

static NSString *RTFormatDate(NSDate *date, NSString *format, NSTimeZone *zone)
{
    NSDateFormatter *f = [NSDateFormatter new];
    f.locale = [NSLocale localeWithLocaleIdentifier:@"it_IT"];
    f.timeZone = zone;
    f.dateFormat = format;
    return [[f stringFromDate:date] stringByReplacingOccurrencesOfString:@"." withString:@""];
}

+ (NSString *)labelForEpisode:(NSDictionary *)episode timeZone:(NSTimeZone *)zone
{
    NSString *title = [episode[@"title"] length] ? episode[@"title"] : @"Puntata";
    NSDate *date = episode[@"date"];
    if (!date) return title;
    return [NSString stringWithFormat:@"%@ · %@", RTFormatDate(date, @"EEE d MMM", zone), title];
}

+ (NSString *)shortDate:(NSDate *)date timeZone:(NSTimeZone *)zone
{
    return RTFormatDate(date, @"d MMM", zone);
}

@end
