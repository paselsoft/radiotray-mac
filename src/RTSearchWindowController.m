#import "RTSearchWindowController.h"
#import "RTRadioBrowser.h"
#import "RTTableCell.h"

static NSString *const kColName = @"name";
static NSString *const kColCountry = @"country";
static NSString *const kColFormat = @"format";
static NSString *const kColTags = @"tags";
static NSString *const kMinBitrateKey = @"search-min-bitrate";

@interface RTSearchWindowController () <NSTableViewDataSource, NSTableViewDelegate, NSSearchFieldDelegate, NSWindowDelegate>
@property (nonatomic, strong) NSSearchField *searchField;
@property (nonatomic, strong) NSPopUpButton *countryPopup;
@property (nonatomic, strong) NSPopUpButton *sourcePopup;   // 0 Radio Browser, 1 SomaFM, 2 Xiph
@property (nonatomic, strong) NSPopUpButton *modePopup;   // 0 nome, 1 genere, 2 più ascoltate (tutte per SomaFM e Xiph)
@property (nonatomic, strong) NSPopUpButton *qualityPopup;   // tag = bitrate minimo
@property (nonatomic, copy) NSArray<RTFoundStation *> *allResults;   // prima del filtro della qualità
@property (nonatomic, copy) NSString *resultsMessage;
@property (nonatomic, strong) NSTableView *table;
@property (nonatomic, strong) NSTextField *statusLabel;
@property (nonatomic, strong) NSProgressIndicator *spinner;
@property (nonatomic, strong) NSButton *playButton;
@property (nonatomic, strong) NSButton *addButton;
@property (nonatomic, strong) RTRadioBrowser *browser;
@property (nonatomic, copy) NSArray<RTFoundStation *> *results;
@end

@implementation RTSearchWindowController

- (instancetype)init
{
    NSWindow *window = [[NSWindow alloc] initWithContentRect:NSMakeRect(0, 0, 940, 460)
                                                   styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable |
                                                             NSWindowStyleMaskResizable | NSWindowStyleMaskMiniaturizable
                                                     backing:NSBackingStoreBuffered defer:YES];
    window.title = @"Cerca stazioni";
    window.minSize = NSMakeSize(820, 300);
    window.releasedWhenClosed = NO;
    window.frameAutosaveName = @"RadioTraySearchWindow";
    if ((self = [super initWithWindow:window])) {
        _browser = [RTRadioBrowser new];
        _results = @[];
        window.delegate = self;
        [self buildContent];
        [window center];
    }
    return self;
}

- (NSButton *)buttonWithTitle:(NSString *)title action:(SEL)action
{
    NSButton *b = [NSButton buttonWithTitle:title target:self action:action];
    b.bezelStyle = NSBezelStyleRounded;
    return b;
}

- (void)buildContent
{
    NSView *content = self.window.contentView;
    CGFloat w = content.bounds.size.width, h = content.bounds.size.height;

    // riga di ricerca
    self.sourcePopup = [[NSPopUpButton alloc] initWithFrame:NSMakeRect(18, h - 46, 140, 26) pullsDown:NO];
    [self.sourcePopup addItemsWithTitles:@[@"Radio Browser", @"SomaFM", @"Xiph (Icecast)"]];
    self.sourcePopup.toolTip = @"Dove cercare: l'archivio Radio Browser, i canali di SomaFM o l'elenco pubblico dei server Icecast (Xiph)";
    self.sourcePopup.target = self;
    self.sourcePopup.action = @selector(sourceChanged:);
    self.sourcePopup.autoresizingMask = NSViewMaxXMargin | NSViewMinYMargin;
    [content addSubview:self.sourcePopup];

    self.modePopup = [[NSPopUpButton alloc] initWithFrame:NSMakeRect(162, h - 46, 140, 26) pullsDown:NO];
    [self.modePopup addItemsWithTitles:@[@"Per nome", @"Per genere", @"Più ascoltate"]];
    self.modePopup.target = self;
    self.modePopup.action = @selector(modeChanged:);
    self.modePopup.autoresizingMask = NSViewMaxXMargin | NSViewMinYMargin;
    [content addSubview:self.modePopup];

    self.searchField = [[NSSearchField alloc] initWithFrame:NSMakeRect(310, h - 44, w - 660, 24)];
    self.searchField.placeholderString = @"Nome della stazione (per esempio: Radio 24, RTL, RMC)";
    self.searchField.target = self;
    self.searchField.action = @selector(search:);
    self.searchField.sendsWholeSearchString = YES;
    self.searchField.autoresizingMask = NSViewWidthSizable | NSViewMinYMargin;
    [content addSubview:self.searchField];

    self.qualityPopup = [[NSPopUpButton alloc] initWithFrame:NSMakeRect(w - 342, h - 46, 152, 26) pullsDown:NO];
    NSInteger minBitrate = [[NSUserDefaults standardUserDefaults] integerForKey:kMinBitrateKey];
    for (NSArray *q in @[@[@"Qualità: tutte", @0], @[@"Almeno 64 kbps", @64], @[@"Almeno 128 kbps", @128], @[@"Almeno 192 kbps", @192]]) {
        [self.qualityPopup addItemWithTitle:q[0]];
        self.qualityPopup.lastItem.tag = [q[1] integerValue];
    }
    [self.qualityPopup selectItemWithTag:minBitrate];
    if (self.qualityPopup.indexOfSelectedItem < 0) [self.qualityPopup selectItemAtIndex:0];
    self.qualityPopup.toolTip = @"Nasconde le stazioni con una qualità più bassa (quelle con qualità sconosciuta restano)";
    self.qualityPopup.target = self;
    self.qualityPopup.action = @selector(qualityChanged:);
    self.qualityPopup.autoresizingMask = NSViewMinXMargin | NSViewMinYMargin;
    [content addSubview:self.qualityPopup];

    self.countryPopup = [[NSPopUpButton alloc] initWithFrame:NSMakeRect(w - 182, h - 46, 162, 26) pullsDown:NO];
    NSArray *countries = @[@[@"Italia", @"IT"], @[@"Tutti i paesi", @""], @[@"Svizzera", @"CH"], @[@"Regno Unito", @"GB"],
                           @[@"Stati Uniti", @"US"], @[@"Francia", @"FR"], @[@"Germania", @"DE"], @[@"Spagna", @"ES"]];
    for (NSArray *c in countries) {
        [self.countryPopup addItemWithTitle:c[0]];
        self.countryPopup.lastItem.representedObject = c[1];
    }
    self.countryPopup.target = self;
    self.countryPopup.action = @selector(search:);
    self.countryPopup.autoresizingMask = NSViewMinXMargin | NSViewMinYMargin;
    [content addSubview:self.countryPopup];

    // tabella dei risultati
    NSScrollView *scroll = [[NSScrollView alloc] initWithFrame:NSMakeRect(20, 56, w - 40, h - 112)];
    scroll.hasVerticalScroller = YES;
    scroll.borderType = NSBezelBorder;
    scroll.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable;
    self.table = [[NSTableView alloc] initWithFrame:scroll.bounds];
    self.table.usesAlternatingRowBackgroundColors = YES;
    self.table.allowsMultipleSelection = NO;
    self.table.columnAutoresizingStyle = NSTableViewLastColumnOnlyAutoresizingStyle;
    NSArray *cols = @[@[kColName, @"Stazione", @260], @[kColCountry, @"Paese", @50], @[kColFormat, @"Formato", @110],
                      @[kColTags, @"Generi", @220]];
    for (NSArray *c in cols) {
        NSTableColumn *col = [[NSTableColumn alloc] initWithIdentifier:c[0]];
        col.title = c[1];
        col.width = [c[2] doubleValue];
        col.editable = NO;
        [self.table addTableColumn:col];
    }
    self.table.dataSource = self;
    self.table.delegate = self;
    self.table.target = self;
    self.table.doubleAction = @selector(play:);
    scroll.documentView = self.table;
    [content addSubview:scroll];

    // riga in basso
    self.spinner = [[NSProgressIndicator alloc] initWithFrame:NSMakeRect(20, 20, 16, 16)];
    self.spinner.style = NSProgressIndicatorStyleSpinning;
    self.spinner.controlSize = NSControlSizeSmall;
    self.spinner.displayedWhenStopped = NO;
    [content addSubview:self.spinner];

    self.statusLabel = [NSTextField labelWithString:@"Scrivi il nome e premi Invio. Doppio clic per ascoltare."];
    self.statusLabel.frame = NSMakeRect(42, 19, w - 330, 18);
    self.statusLabel.textColor = [NSColor secondaryLabelColor];
    self.statusLabel.lineBreakMode = NSLineBreakByTruncatingTail;
    self.statusLabel.autoresizingMask = NSViewWidthSizable | NSViewMaxYMargin;
    [content addSubview:self.statusLabel];

    self.playButton = [self buttonWithTitle:@"Ascolta" action:@selector(play:)];
    self.playButton.frame = NSMakeRect(w - 280, 12, 110, 32);
    self.playButton.autoresizingMask = NSViewMinXMargin | NSViewMaxYMargin;
    [content addSubview:self.playButton];

    self.addButton = [self buttonWithTitle:@"Aggiungi…" action:@selector(add:)];
    self.addButton.frame = NSMakeRect(w - 166, 12, 146, 32);
    self.addButton.autoresizingMask = NSViewMinXMargin | NSViewMaxYMargin;
    self.addButton.keyEquivalent = @"\r";
    [content addSubview:self.addButton];

    [self updateButtons];
}

- (void)showAndFocus
{
    [NSApp activateIgnoringOtherApps:YES];
    [self showWindow:nil];
    [self.window makeKeyAndOrderFront:nil];
    [self.window makeFirstResponder:self.searchField];
}

#pragma mark - Ricerca

- (void)sourceChanged:(id)sender
{
    NSInteger source = self.sourcePopup.indexOfSelectedItem;
    self.countryPopup.enabled = source == 0;   // SomaFM e Xiph non dicono il paese
    [self.modePopup itemAtIndex:2].title = source == 0 ? @"Più ascoltate" : @"Tutte";
    self.searchField.enabled = self.modePopup.indexOfSelectedItem != 2;
    self.statusLabel.stringValue = source == 1 ? @"I canali di SomaFM, la radio indipendente di San Francisco senza pubblicità."
                                 : source == 2 ? @"L'elenco pubblico dei server Icecast (Xiph): tante radio piccole o amatoriali, alcune rispondono solo a tratti."
                                               : @"Scrivi il nome e premi Invio. Doppio clic per ascoltare.";
    if (source == 1) [self search:nil];
}

/// SomaFM (1) o Xiph (2): l'elenco si scarica (Xiph al massimo una volta al giorno) e si cerca qui.
- (void)searchDirectory:(NSInteger)source text:(NSString *)text byGenre:(BOOL)byGenre
{
    [self.spinner startAnimation:nil];
    self.statusLabel.stringValue = source == 1 ? @"Leggo i canali di SomaFM…" : @"Leggo l'elenco di Xiph (la prima volta del giorno si scaricano circa 9 MB)…";
    __weak typeof(self) weakSelf = self;
    RTSearchCompletion done = ^(NSArray<RTFoundStation *> *stations, NSString *error) {
        typeof(self) strongSelf = weakSelf;
        if (!strongSelf || strongSelf.sourcePopup.indexOfSelectedItem != source) return;
        [strongSelf.spinner stopAnimation:nil];
        if (!stations) {
            strongSelf.statusLabel.stringValue = error ?: @"Elenco non disponibile.";
            return;
        }
        NSUInteger limit = source == 2 ? 300 : NSUIntegerMax;
        NSArray *found = [RTRadioBrowser search:stations text:text byGenre:byGenre limit:limit];
        NSString *note = source == 2 && found.count == limit ? @" (le prime 300: scrivi qualcosa di più preciso)" : @"";
        [strongSelf showAll:found message:note empty:@"Nessuna stazione trovata."];
    };
    if (source == 1) [RTRadioBrowser loadSomaFM:done];
    else [RTRadioBrowser loadXiph:done];
}

- (void)modeChanged:(id)sender
{
    NSInteger mode = self.modePopup.indexOfSelectedItem;
    self.searchField.enabled = mode != 2;
    self.searchField.placeholderString = mode == 0 ? @"Nome della stazione (per esempio: Radio 24, RTL, RMC)"
                                       : mode == 1 ? @"Genere (per esempio: jazz, rock, classica, news, 80s)"
                                                   : @"Le stazioni più ascoltate del paese scelto";
    if (mode == 2 || self.searchField.stringValue.length >= 2) [self search:nil];
    else [self.window makeFirstResponder:self.searchField];
}

/// "classica" → "classical": i generi nell'archivio sono quasi tutti in inglese.
- (NSString *)tagForGenre:(NSString *)genre
{
    NSDictionary *it = @{ @"classica": @"classical", @"notizie": @"news", @"musica italiana": @"italian",
                          @"italiana": @"italian", @"cristiana": @"christian", @"sport": @"sports", @"lirica": @"opera",
                          @"anni 60": @"60s", @"anni 70": @"70s", @"anni 80": @"80s", @"anni 90": @"90s", @"latina": @"latin",
                          @"elettronica": @"electronic", @"dance": @"dance", @"bambini": @"children", @"parlato": @"talk" };
    return it[genre.lowercaseString] ?: genre;
}

- (void)search:(id)sender
{
    NSString *text = [self.searchField.stringValue stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    NSInteger mode = self.modePopup.indexOfSelectedItem;
    NSInteger source = self.sourcePopup.indexOfSelectedItem;
    if (source != 0) {
        [self searchDirectory:source text:mode == 2 ? @"" : text byGenre:mode == 1];
        return;
    }
    if (mode == 2 || mode == 1) {
        if (mode == 1 && text.length < 2) {
            self.statusLabel.stringValue = @"Scrivi un genere, per esempio jazz, rock, classica, news.";
            return;
        }
        NSString *country = self.countryPopup.selectedItem.representedObject;
        [self.spinner startAnimation:nil];
        self.statusLabel.stringValue = @"Ricerca in corso…";
        __weak typeof(self) weakSelf = self;
        RTSearchCompletion done = ^(NSArray<RTFoundStation *> *stations, NSString *error) {
            [weakSelf showResults:stations error:error label:mode == 2 ? @"più ascoltate" : [NSString stringWithFormat:@"genere «%@»", text]];
        };
        if (mode == 2) [self.browser topStationsInCountry:country completion:done];
        else [self.browser searchTag:[self tagForGenre:text] country:country completion:done];
        return;
    }
    if (text.length < 2) {
        self.statusLabel.stringValue = @"Scrivi almeno due lettere del nome.";
        return;
    }
    NSString *country = self.countryPopup.selectedItem.representedObject;
    [self.spinner startAnimation:nil];
    self.statusLabel.stringValue = @"Ricerca in corso…";
    [self searchText:text original:text alternatives:[RTRadioBrowser alternativeNamesFor:text] country:country];
}

/// Se il nome non dà risultati si riprova con i nomi alternativi (sigle, senza "Radio"…), uno alla volta.
- (void)searchText:(NSString *)text original:(NSString *)original alternatives:(NSArray<NSString *> *)alternatives
           country:(NSString *)country
{
    __weak typeof(self) weakSelf = self;
    [self.browser searchName:text country:country completion:^(NSArray<RTFoundStation *> *stations, NSString *error) {
        typeof(self) strongSelf = weakSelf;
        if (!strongSelf) return;
        if (stations.count == 0 && alternatives.count) {
            strongSelf.statusLabel.stringValue = [NSString stringWithFormat:@"Nessun risultato per «%@», provo «%@»…", original, alternatives[0]];
            [strongSelf searchText:alternatives[0] original:original
                      alternatives:[alternatives subarrayWithRange:NSMakeRange(1, alternatives.count - 1)] country:country];
            return;
        }
        [strongSelf.spinner stopAnimation:nil];
        if (!stations) {
            strongSelf.statusLabel.stringValue = [NSString stringWithFormat:@"Ricerca non riuscita: %@", error];
            return;
        }
        NSString *how = [text isEqualToString:original] ? @"" : [NSString stringWithFormat:@" per «%@»", text];
        [strongSelf showAll:stations message:how empty:@"Nessuna stazione trovata. Prova con un nome più corto o con \"Tutti i paesi\"."];
    }];
}

- (void)showResults:(NSArray<RTFoundStation *> *)stations error:(NSString *)error label:(NSString *)label
{
    [self.spinner stopAnimation:nil];
    if (!stations) {
        self.statusLabel.stringValue = [NSString stringWithFormat:@"Ricerca non riuscita: %@", error];
        return;
    }
    [self showAll:stations message:[NSString stringWithFormat:@" (%@)", label]
            empty:@"Nessuna stazione trovata. Prova con un altro genere o con \"Tutti i paesi\"."];
}

- (void)showAll:(NSArray<RTFoundStation *> *)stations message:(NSString *)message empty:(NSString *)empty
{
    self.allResults = stations;
    self.resultsMessage = message;
    [self showFiltered];
    if (stations.count == 0) self.statusLabel.stringValue = empty;
}

/// Mostra i risultati che passano il filtro della qualità.
- (void)showFiltered
{
    NSInteger min = self.qualityPopup.selectedTag;
    NSArray<RTFoundStation *> *stations = [RTRadioBrowser stations:self.allResults ?: @[] withMinimumBitrate:min];
    self.results = stations;
    [self.table reloadData];
    [self.table scrollRowToVisible:0];
    if (stations.count) [self.table selectRowIndexes:[NSIndexSet indexSetWithIndex:0] byExtendingSelection:NO];
    NSUInteger unplayable = 0;
    for (RTFoundStation *s in stations) if (!s.playable) unplayable++;
    NSUInteger hidden = self.allResults.count - stations.count;
    NSMutableString *text = [NSMutableString stringWithFormat:@"%lu %@%@", (unsigned long)stations.count,
                             stations.count == 1 ? @"stazione" : @"stazioni", self.resultsMessage ?: @""];
    if (hidden) [text appendFormat:@", %lu nascoste perché sotto i %ld kbps", (unsigned long)hidden, (long)min];
    if (unplayable) [text appendFormat:@" (%lu in grigio: formato non supportato da macOS)", (unsigned long)unplayable];
    self.statusLabel.stringValue = text;
    [self updateButtons];
}

- (void)qualityChanged:(id)sender
{
    [[NSUserDefaults standardUserDefaults] setInteger:self.qualityPopup.selectedTag forKey:kMinBitrateKey];
    if (self.allResults) [self showFiltered];
}

- (RTFoundStation *)selected
{
    NSInteger row = self.table.selectedRow;
    return row >= 0 && row < (NSInteger)self.results.count ? self.results[(NSUInteger)row] : nil;
}

- (void)updateButtons
{
    RTFoundStation *s = [self selected];
    self.playButton.enabled = s.playable;
    self.addButton.enabled = s.playable;
}

- (void)play:(id)sender
{
    RTFoundStation *s = [self selected];
    if (!s.playable) return;
    [self.delegate searchWindowPlayStation:s.name url:s.url];
}

- (void)add:(id)sender
{
    RTFoundStation *s = [self selected];
    if (!s.playable) return;
    [self.delegate searchWindowAddStation:s.name url:s.url tags:s.tags country:s.country homepage:s.homepage];
}

#pragma mark - Tabella

- (NSInteger)numberOfRowsInTableView:(NSTableView *)tableView
{
    return (NSInteger)self.results.count;
}

- (NSView *)tableView:(NSTableView *)tableView viewForTableColumn:(NSTableColumn *)column row:(NSInteger)row
{
    RTTableCell *cell = [RTTableCell cellInTable:tableView identifier:column.identifier owner:self];
    RTFoundStation *s = self.results[(NSUInteger)row];
    NSString *value = @"";
    if ([column.identifier isEqualToString:kColName]) value = s.name;
    else if ([column.identifier isEqualToString:kColCountry]) value = s.country;
    else if ([column.identifier isEqualToString:kColFormat]) value = s.formatDescription;
    else if ([column.identifier isEqualToString:kColTags]) value = s.tags;
    cell.textField.stringValue = value ?: @"";
    cell.normalColor = s.playable ? [NSColor labelColor] : [NSColor tertiaryLabelColor];
    cell.toolTip = s.details.length ? [NSString stringWithFormat:@"%@\n%@", s.details, s.url] : s.url;
    return cell;
}

- (void)tableViewSelectionDidChange:(NSNotification *)notification
{
    [self updateButtons];
}

- (void)windowWillClose:(NSNotification *)notification
{
    [self.browser cancel];
}

@end
