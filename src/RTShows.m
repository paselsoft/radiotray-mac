#import "RTShows.h"

@implementation RTShows

static NSInteger RTMinutes(NSString *hhmm)
{
    NSArray *p = [[hhmm stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceCharacterSet]]
                  componentsSeparatedByCharactersInSet:[NSCharacterSet characterSetWithCharactersInString:@":."]];
    if (p.count != 2) return -1;
    NSString *h = p[0], *m = p[1];
    NSCharacterSet *notDigit = [[NSCharacterSet decimalDigitCharacterSet] invertedSet];
    if (!h.length || h.length > 2 || m.length != 2 || [h rangeOfCharacterFromSet:notDigit].location != NSNotFound ||
        [m rangeOfCharacterFromSet:notDigit].location != NSNotFound) return -1;
    NSInteger hours = h.integerValue, minutes = m.integerValue;
    if (minutes > 59 || hours > 24 || (hours == 24 && minutes > 0)) return -1;
    return hours * 60 + minutes;
}

+ (NSArray<NSArray<NSNumber *> *> *)slotsFromString:(NSString *)text
{
    NSMutableArray *out = [NSMutableArray array];
    for (NSString *part in [text componentsSeparatedByCharactersInSet:[NSCharacterSet characterSetWithCharactersInString:@",;"]]) {
        NSString *t = [part stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceCharacterSet]];
        if (!t.length) continue;
        NSArray *range = [t componentsSeparatedByCharactersInSet:[NSCharacterSet characterSetWithCharactersInString:@"-–"]];
        if (range.count != 2) return nil;
        NSInteger a = RTMinutes(range[0]), b = RTMinutes(range[1]);
        if (a < 0 || b < 0 || a == b || a >= 1440) return nil;
        [out addObject:@[@(a), @(b)]];
    }
    return out.count ? out : nil;
}

/// lunedì = bit 0 … domenica = bit 6
static NSUInteger RTDayBit(NSDate *date, NSCalendar *cal)
{
    NSInteger weekday = [cal component:NSCalendarUnitWeekday fromDate:date];   // 1 = domenica
    return 1u << (NSUInteger)((weekday + 5) % 7);
}

+ (NSDictionary *)showOnAir:(NSArray<NSDictionary *> *)shows group:(NSString *)group station:(NSString *)station
                       date:(NSDate *)date calendar:(NSCalendar *)calendar
{
    NSMutableArray *mine = [NSMutableArray array];
    for (NSDictionary *show in shows) {
        if ([show isKindOfClass:[NSDictionary class]] && [show[@"group"] isEqual:group] && [show[@"station"] isEqual:station]) [mine addObject:show];
    }
    return [self showOnAir:mine date:date calendar:calendar];
}

/// La radio dei palinsesti già pronti a cui appartiene l'indirizzo, oppure nil.
+ (NSDictionary *)radioForURL:(NSString *)url schedules:(NSData *)json
{
    NSString *u = url.lowercaseString;
    if (!u.length || !json) return nil;
    id root = [NSJSONSerialization JSONObjectWithData:json options:0 error:NULL];
    NSArray *radios = [root isKindOfClass:[NSDictionary class]] ? root[@"radios"] : nil;
    if (![radios isKindOfClass:[NSArray class]]) return nil;
    for (NSDictionary *radio in radios) {
        if (![radio isKindOfClass:[NSDictionary class]] || ![radio[@"match"] isKindOfClass:[NSArray class]]) continue;
        for (id m in radio[@"match"]) {
            NSString *part = [m isKindOfClass:[NSString class]] ? [m lowercaseString] : @"";
            if ([part hasSuffix:@"$"]) { if (part.length >= 5 && [u hasSuffix:[part substringToIndex:part.length - 1]]) return radio; }
            else if (part.length >= 4 && [u containsString:part]) return radio;
        }
    }
    return nil;
}

+ (NSArray<NSString *> *)fmForURL:(NSString *)url schedules:(NSData *)json place:(NSString *)place other:(BOOL *)other
{
    if (other) *other = NO;
    if (!place.length) return nil;
    NSDictionary *radio = [self radioForURL:url schedules:json];
    NSDictionary *fm = [radio[@"fm"] isKindOfClass:[NSDictionary class]] ? radio[@"fm"] : nil;
    NSArray *f = [fm[place] isKindOfClass:[NSArray class]] ? fm[place] : nil;
    if (f.count) return f;
    NSString *alt = [place hasSuffix:@"-città"] ? [place substringToIndex:place.length - 6] : [place stringByAppendingString:@"-città"];
    f = [fm[alt] isKindOfClass:[NSArray class]] ? fm[alt] : nil;
    if (f.count && other) *other = YES;
    return f.count ? f : nil;
}

+ (NSString *)describeFm:(NSArray<NSString *> *)freqs withOthers:(BOOL)withOthers
{
    if (!freqs.count) return nil;
    NSString *text = [@"FM " stringByAppendingString:freqs[0]];
    if (withOthers && freqs.count > 1)
        text = [text stringByAppendingFormat:@" (anche %@)", [[freqs subarrayWithRange:NSMakeRange(1, freqs.count - 1)] componentsJoinedByString:@", "]];
    return text;
}

+ (NSArray<NSDictionary *> *)builtInShowsForURL:(NSString *)url schedules:(NSData *)json
{
    NSString *u = url.lowercaseString;
    if (!u.length || !json) return nil;
    id root = [NSJSONSerialization JSONObjectWithData:json options:0 error:NULL];
    NSArray *radios = [root isKindOfClass:[NSDictionary class]] ? root[@"radios"] : nil;
    if (![radios isKindOfClass:[NSArray class]]) return nil;
    for (NSDictionary *radio in radios) {
        if (![radio isKindOfClass:[NSDictionary class]] || ![radio[@"match"] isKindOfClass:[NSArray class]]) continue;
        BOOL hit = NO;
        for (id m in radio[@"match"]) {
            NSString *part = [m isKindOfClass:[NSString class]] ? [m lowercaseString] : @"";
            // "…$" = l'indirizzo finisce così (per distinguere "rtl-1025" da "rtl-1025-broandsis")
            if ([part hasSuffix:@"$"]) { if (part.length >= 5 && [u hasSuffix:[part substringToIndex:part.length - 1]]) hit = YES; }
            else if (part.length >= 4 && [u containsString:part]) hit = YES;
        }
        if (!hit) continue;
        NSMutableArray *out = [NSMutableArray array];
        for (NSDictionary *show in [radio[@"shows"] isKindOfClass:[NSArray class]] ? radio[@"shows"] : @[]) {
            if (![show isKindOfClass:[NSDictionary class]] || ![show[@"name"] isKindOfClass:[NSString class]]) continue;
            NSMutableDictionary *m = [show mutableCopy];
            m[@"builtIn"] = @YES;
            m[@"station"] = radio[@"name"] ?: @"";
            if ([radio[@"podcasts"] isKindOfClass:[NSString class]]) m[@"publisher"] = radio[@"podcasts"];
            [out addObject:m];
        }
        return out;
    }
    return nil;
}

+ (NSData *)mergeSchedules:(NSData *)bundled downloaded:(NSData *)downloaded
{
    id mineRoot = bundled.length ? [NSJSONSerialization JSONObjectWithData:bundled options:0 error:NULL] : nil;
    id theirsRoot = downloaded.length ? [NSJSONSerialization JSONObjectWithData:downloaded options:0 error:NULL] : nil;
    NSArray *mine = [mineRoot isKindOfClass:[NSDictionary class]] && [mineRoot[@"radios"] isKindOfClass:[NSArray class]] ? mineRoot[@"radios"] : @[];
    NSArray *theirs = [theirsRoot isKindOfClass:[NSDictionary class]] && [theirsRoot[@"radios"] isKindOfClass:[NSArray class]] ? theirsRoot[@"radios"] : @[];
    if (!theirs.count) return bundled;
    NSString *(^field)(id, NSString *) = ^NSString *(id radio, NSString *key) {
        id v = [radio isKindOfClass:[NSDictionary class]] ? radio[key] : nil;
        return [v isKindOfClass:[NSString class]] ? v : @"";
    };
    NSMutableArray *result = [NSMutableArray array];
    for (id r in mine) {
        id other = nil;
        for (id t in theirs) if ([field(t, @"name") isEqualToString:field(r, @"name")]) { other = t; break; }
        if (other && [other isKindOfClass:[NSDictionary class]] && [r isKindOfClass:[NSDictionary class]] &&
            [field(other, @"updated") compare:field(r, @"updated")] != NSOrderedAscending) {
            // quello scaricato, con i campi che non ha ancora presi dall'app (per esempio "fm" in una versione di prova)
            NSMutableDictionary *m = [other mutableCopy];
            for (NSString *k in r) if (!m[k]) m[k] = r[k];
            [result addObject:m];
        } else {
            [result addObject:r];
        }
    }
    for (id t in theirs) {
        BOOL known = NO;
        for (id r in mine) if ([field(t, @"name") isEqualToString:field(r, @"name")]) known = YES;
        if (!known) [result addObject:t];
    }
    NSMutableDictionary *root = [([theirsRoot isKindOfClass:[NSDictionary class]] ? theirsRoot : @{}) mutableCopy];
    root[@"radios"] = result;
    return [NSJSONSerialization dataWithJSONObject:root options:0 error:NULL];
}

+ (NSArray<NSDictionary *> *)allBuiltInShows:(NSData *)json
{
    id root = json ? [NSJSONSerialization JSONObjectWithData:json options:0 error:NULL] : nil;
    NSArray *radios = [root isKindOfClass:[NSDictionary class]] ? root[@"radios"] : nil;
    if (![radios isKindOfClass:[NSArray class]]) return @[];
    NSMutableArray *out = [NSMutableArray array];
    for (NSDictionary *radio in radios) {
        if (![radio isKindOfClass:[NSDictionary class]]) continue;
        for (NSDictionary *show in [radio[@"shows"] isKindOfClass:[NSArray class]] ? radio[@"shows"] : @[]) {
            if (![show isKindOfClass:[NSDictionary class]] || ![show[@"name"] isKindOfClass:[NSString class]]) continue;
            NSMutableDictionary *m = [show mutableCopy];
            m[@"builtIn"] = @YES;
            m[@"station"] = radio[@"name"] ?: @"";
            if ([radio[@"podcasts"] isKindOfClass:[NSString class]]) m[@"publisher"] = radio[@"podcasts"];
            [out addObject:m];
        }
    }
    return out;
}

+ (NSDictionary *)showOnAir:(NSArray<NSDictionary *> *)shows date:(NSDate *)date calendar:(NSCalendar *)calendar
{
    NSDateComponents *c = [calendar components:NSCalendarUnitHour | NSCalendarUnitMinute fromDate:date];
    NSInteger now = c.hour * 60 + c.minute;
    NSUInteger today = RTDayBit(date, calendar);
    NSUInteger yesterday = RTDayBit([date dateByAddingTimeInterval:-24 * 3600], calendar);
    for (NSDictionary *show in shows) {
        if (![show isKindOfClass:[NSDictionary class]]) continue;
        NSUInteger days = [show[@"days"] unsignedIntegerValue];
        NSArray *slots = [show[@"slots"] isKindOfClass:[NSString class]] ? [self slotsFromString:show[@"slots"]] : nil;
        for (NSArray<NSNumber *> *slot in slots) {
            NSInteger a = slot[0].integerValue, b = slot[1].integerValue;
            if (a < b) {
                if ((days & today) && now >= a && now < b) return show;
            } else {
                // passa la mezzanotte: la sera del giorno scelto e le prime ore del giorno dopo
                if (((days & today) && now >= a) || ((days & yesterday) && now < b)) return show;
            }
        }
    }
    return nil;
}

+ (NSArray<NSNumber *> *)currentSlotForShow:(NSDictionary *)show date:(NSDate *)date calendar:(NSCalendar *)calendar
{
    if (![show isKindOfClass:[NSDictionary class]] || ![show[@"slots"] isKindOfClass:[NSString class]]) return nil;
    NSDateComponents *c = [calendar components:NSCalendarUnitHour | NSCalendarUnitMinute fromDate:date];
    NSInteger now = c.hour * 60 + c.minute;
    NSUInteger today = RTDayBit(date, calendar), yesterday = RTDayBit([date dateByAddingTimeInterval:-24 * 3600], calendar);
    NSUInteger days = [show[@"days"] unsignedIntegerValue];
    for (NSArray<NSNumber *> *slot in [self slotsFromString:show[@"slots"]] ?: @[]) {
        NSInteger a = slot[0].integerValue, b = slot[1].integerValue;
        BOOL on = a < b ? ((days & today) && now >= a && now < b) : (((days & today) && now >= a) || ((days & yesterday) && now < b));
        if (!on) continue;
        NSInteger left = ((b % 1440) - now + 1440) % 1440;
        if (left == 0) left = 1440;
        return @[@(a), @(b), @(left)];
    }
    return nil;
}

+ (NSString *)describeTimesForShow:(NSDictionary *)show date:(NSDate *)date calendar:(NSCalendar *)calendar
{
    NSArray<NSNumber *> *slot = [self currentSlotForShow:show date:date calendar:calendar];
    if (!slot) return nil;
    NSInteger a = slot[0].integerValue, b = slot[1].integerValue;
    return [NSString stringWithFormat:@"%02ld:%02ld–%02ld:%02ld · mancano %ld min", (long)(a / 60 % 24), (long)(a % 60),
                                      (long)(b / 60 % 24), (long)(b % 60), (long)slot[2].integerValue];
}

+ (NSDictionary *)nextShow:(NSArray<NSDictionary *> *)shows date:(NSDate *)date calendar:(NSCalendar *)calendar
{
    NSDictionary *best = nil;
    NSDate *bestStart = nil, *limit = [date dateByAddingTimeInterval:24 * 3600];
    NSDate *today = [calendar startOfDayForDate:date];
    for (NSDictionary *show in shows) {
        if (![show isKindOfClass:[NSDictionary class]]) continue;
        NSUInteger days = [show[@"days"] unsignedIntegerValue];
        NSArray *slots = [show[@"slots"] isKindOfClass:[NSString class]] ? [self slotsFromString:show[@"slots"]] : nil;
        for (NSInteger offset = 0; offset <= 1; offset++) {
            NSDate *day = [calendar dateByAddingUnit:NSCalendarUnitDay value:offset toDate:today options:0];
            if (!day || !(days & RTDayBit(day, calendar))) continue;
            for (NSArray<NSNumber *> *slot in slots) {
                NSInteger a = slot[0].integerValue;
                NSDate *t = [calendar dateBySettingHour:a / 60 minute:a % 60 second:0 ofDate:day options:0];
                if (!t || [t compare:date] != NSOrderedDescending || [t compare:limit] == NSOrderedDescending) continue;
                if (!bestStart || [t compare:bestStart] == NSOrderedAscending) { best = show; bestStart = t; }
            }
        }
    }
    return best ? @{ @"show": best, @"start": bestStart } : nil;
}

+ (NSString *)describeNext:(NSString *)name start:(NSDate *)start now:(NSDate *)now calendar:(NSCalendar *)calendar
{
    NSDateComponents *c = [calendar components:NSCalendarUnitHour | NSCalendarUnitMinute fromDate:start];
    BOOL tomorrow = ![calendar isDate:start inSameDayAsDate:now];
    return [NSString stringWithFormat:@"%@ alle %ld:%02ld: %@", tomorrow ? @"Domani" : @"A seguire", (long)c.hour, (long)c.minute, name];
}

+ (NSString *)followKeyForShow:(NSDictionary *)show
{
    NSString *group = [show[@"builtIn"] boolValue] ? @"" : ([show[@"group"] isKindOfClass:[NSString class]] ? show[@"group"] : @"");
    NSString *station = [show[@"station"] isKindOfClass:[NSString class]] ? show[@"station"] : @"";
    NSString *name = [show[@"name"] isKindOfClass:[NSString class]] ? show[@"name"] : @"";
    return [NSString stringWithFormat:@"%@\t%@\t%@", group, station, name];
}

+ (NSString *)followLabelForKey:(NSString *)key
{
    NSArray *p = [key componentsSeparatedByString:@"\t"];
    return p.count == 3 ? [NSString stringWithFormat:@"%@ (%@)", p[2], p[1]] : key;
}

+ (NSArray<NSDictionary *> *)todayShows:(NSArray<NSDictionary *> *)shows date:(NSDate *)date calendar:(NSCalendar *)calendar
{
    NSUInteger bit = RTDayBit(date, calendar);
    NSMutableArray *out = [NSMutableArray array];
    for (NSDictionary *show in shows) {
        if (![show isKindOfClass:[NSDictionary class]] || !([show[@"days"] unsignedIntegerValue] & bit)) continue;
        NSArray *slots = [show[@"slots"] isKindOfClass:[NSString class]] ? [self slotsFromString:show[@"slots"]] : nil;
        for (NSArray<NSNumber *> *slot in slots) [out addObject:@{ @"minute": slot[0], @"show": show }];
    }
    [out sortWithOptions:NSSortStable usingComparator:^NSComparisonResult(NSDictionary *a, NSDictionary *b) {
        return [a[@"minute"] compare:b[@"minute"]];
    }];
    return out;
}

+ (NSArray<NSDictionary *> *)dueAlerts:(NSArray<NSDictionary *> *)shows followed:(NSArray<NSString *> *)followed
                                  date:(NSDate *)date leadMinutes:(NSInteger)lead calendar:(NSCalendar *)calendar
{
    NSMutableArray *out = [NSMutableArray array];
    NSSet *keys = [NSSet setWithArray:followed ?: @[]];
    for (NSDictionary *show in shows) {
        if (![show isKindOfClass:[NSDictionary class]] || ![keys containsObject:[self followKeyForShow:show]]) continue;
        NSDictionary *next = [self nextShow:@[show] date:[date dateByAddingTimeInterval:-60] calendar:calendar];
        if (next && [[next[@"start"] dateByAddingTimeInterval:-60.0 * lead] compare:date] != NSOrderedDescending) [out addObject:next];
    }
    return out;
}

+ (NSString *)describeAlertForStation:(NSString *)station start:(NSDate *)start now:(NSDate *)now
{
    NSInteger minutes = (NSInteger)ceil([start timeIntervalSinceDate:now] / 60.0);
    if (minutes <= 0) return [NSString stringWithFormat:@"Ora su %@", station];
    return minutes == 1 ? [NSString stringWithFormat:@"Tra 1 minuto su %@", station]
                        : [NSString stringWithFormat:@"Tra %ld minuti su %@", (long)minutes, station];
}

@end
