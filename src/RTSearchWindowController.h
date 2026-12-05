// Finestra "Cerca stazioni": ricerca in Radio Browser, SomaFM o Xiph, ascolto di prova e aggiunta ai preferiti.
#import <Cocoa/Cocoa.h>

NS_ASSUME_NONNULL_BEGIN

@protocol RTSearchWindowDelegate <NSObject>
- (void)searchWindowPlayStation:(NSString *)name url:(NSString *)url;
/// tags e country servono a proporre il gruppo giusto; homepage (se la fonte la conosce) si salva nella stazione.
- (void)searchWindowAddStation:(NSString *)name url:(NSString *)url tags:(nullable NSString *)tags country:(nullable NSString *)country
                      homepage:(nullable NSString *)homepage;
@end

@interface RTSearchWindowController : NSWindowController
@property (nonatomic, weak, nullable) id<RTSearchWindowDelegate> delegate;
- (void)showAndFocus;
@end

NS_ASSUME_NONNULL_END
