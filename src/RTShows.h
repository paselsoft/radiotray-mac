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
/// Tutti i programmi dei palinsesti già pronti, di tutte le radio (come builtInShowsForURL:) (testabile).
+ (NSArray<NSDictionary *> *)allBuiltInShows:(nullable NSData *)json;
/// Palinsesti dell'app uniti a quelli scaricati da GitHub, radio per radio: vale quello scaricato se è aggiornato almeno
/// quanto quello dell'app ("updated"); restano le radio che GitHub non ha ancora (testabile).
/// Frequenze FM della radio (palinsesti.json, campo "fm") nel luogo scelto ("RM-città", "SI"…); se mancano, quelle della
/// città o della provincia corrispondente (other = YES). nil se la radio non ne ha (testabile).
+ (nullable NSArray<NSString *> *)fmForURL:(NSString *)url schedules:(nullable NSData *)json place:(nullable NSString *)place
                                     other:(nullable BOOL *)other;
/// "FM 90.3" oppure "FM 90.3 (anche 96.5, 101)".
+ (nullable NSString *)describeFm:(nullable NSArray<NSString *> *)freqs withOthers:(BOOL)withOthers;
+ (nullable NSData *)mergeSchedules:(nullable NSData *)bundled downloaded:(nullable NSData *)downloaded;
/// Il primo programma che inizia dopo date, nelle prossime 24 ore: {"show": programma, "start": NSDate}; nil se nessuno (testabile).
/// "21:00–22:00 · mancano 55 min" del programma in onda; nil se non è in onda (testabile).
/// L'orario in corso del programma: minuti di inizio e di fine (da mezzanotte) e minuti che mancano; nil se non è in onda.
+ (nullable NSArray<NSNumber *> *)currentSlotForShow:(NSDictionary *)show date:(NSDate *)date calendar:(NSCalendar *)calendar;
+ (nullable NSString *)describeTimesForShow:(NSDictionary *)show date:(NSDate *)date calendar:(NSCalendar *)calendar;
+ (nullable NSDictionary *)nextShow:(NSArray<NSDictionary *> *)shows date:(NSDate *)date calendar:(NSCalendar *)calendar;
/// Chiave di un programma seguito, uguale su Windows: "gruppo\tstazione\tnome"; per i palinsesti già pronti il
/// gruppo è vuoto e la stazione è il nome della radio (testabile).
+ (NSString *)followKeyForShow:(NSDictionary *)show;
/// "La Zanzara (Radio 24)" dalla chiave (testabile).
+ (NSString *)followLabelForKey:(NSString *)key;
/// I programmi che iniziano oggi, in ordine di orario: [{"minute": minuti dalla mezzanotte, "show"}] (testabile).
+ (NSArray<NSDictionary *> *)todayShows:(NSArray<NSDictionary *> *)shows date:(NSDate *)date calendar:(NSCalendar *)calendar;
/// I programmi seguiti per cui è ora di avvisare: iniziano entro leadMinutes minuti (o sono iniziati da meno di un
/// minuto): [{"show", "start"}]. Chi chiama ricorda quelli già avvisati (testabile).
+ (NSArray<NSDictionary *> *)dueAlerts:(NSArray<NSDictionary *> *)shows followed:(NSArray<NSString *> *)followed
                                  date:(NSDate *)date leadMinutes:(NSInteger)lead calendar:(NSCalendar *)calendar;
/// "Tra 5 minuti su Radio 24", "Tra 1 minuto…", "Ora su Radio 24" (testabile).
+ (NSString *)describeAlertForStation:(NSString *)station start:(NSDate *)start now:(NSDate *)now;
/// "A seguire alle 20:00: La Zanzara", oppure "Domani alle 6:00: …" se inizia il giorno dopo (testabile).
+ (NSString *)describeNext:(NSString *)name start:(NSDate *)start now:(NSDate *)now calendar:(NSCalendar *)calendar;
/// Dal file palinsesti.json: i programmi della radio a cui appartiene quell'indirizzo (riconosciuta da una parte
/// dell'indirizzo, "match"), ognuno con @"builtIn": @YES; nil se l'indirizzo non è di nessuna di quelle radio.
+ (nullable NSArray<NSDictionary *> *)builtInShowsForURL:(NSString *)url schedules:(nullable NSData *)json;
@end

NS_ASSUME_NONNULL_END
