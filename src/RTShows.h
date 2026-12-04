// Palinsesto personale: i programmi che segui, con stazione, giorni, orari e foto.
// Ogni programma è un dizionario: name, host ("con …"), group, station, days (RTAlarmDays),
// slots ("12:15-13:00, 23:10-24:00"), image (percorso del file).
// Solo Foundation: testabile.
#import <Foundation/Foundation.h>

NS_ASSUME_NONNULL_BEGIN

@interface RTShows : NSObject
/// "12:15-13:00, 23:10-24:00" → [[735, 780], [1390, 1440]] (minuti dalla mezzanotte); nil se non valido.
+ (nullable NSArray<NSArray<NSNumber *> *> *)slotsFromString:(NSString *)text;
/// Il programma in onda su quella stazione in quel momento (gli orari che passano la mezzanotte valgono
/// anche nelle prime ore del giorno dopo); nil se nessuno.
+ (nullable NSDictionary *)showOnAir:(NSArray<NSDictionary *> *)shows group:(NSString *)group station:(NSString *)station
                                date:(NSDate *)date calendar:(NSCalendar *)calendar;
/// Il programma in onda in un palinsesto già pronto, senza guardare la stazione (vedi palinsesti.json); nil se nessuno.
+ (nullable NSDictionary *)showOnAir:(NSArray<NSDictionary *> *)shows date:(NSDate *)date calendar:(NSCalendar *)calendar;
/// Il primo programma che inizia dopo date, nelle prossime 24 ore: {"show": programma, "start": NSDate}; nil se nessuno (testabile).
+ (nullable NSDictionary *)nextShow:(NSArray<NSDictionary *> *)shows date:(NSDate *)date calendar:(NSCalendar *)calendar;
/// "A seguire alle 20:00: La Zanzara", oppure "Domani alle 6:00: …" se inizia il giorno dopo (testabile).
+ (NSString *)describeNext:(NSString *)name start:(NSDate *)start now:(NSDate *)now calendar:(NSCalendar *)calendar;
/// Dal file palinsesti.json: i programmi della radio a cui appartiene quell'indirizzo (riconosciuta da una parte
/// dell'indirizzo, "match"), ognuno con @"builtIn": @YES; nil se l'indirizzo non è di nessuna di quelle radio.
+ (nullable NSArray<NSDictionary *> *)builtInShowsForURL:(NSString *)url schedules:(nullable NSData *)json;
@end

NS_ASSUME_NONNULL_END
