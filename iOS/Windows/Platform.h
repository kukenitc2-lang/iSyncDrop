// Public Objective-C interfaces used by the arm64 iPhone build.
// The implementation of each platform method is provided by iOS.
typedef _Bool BOOL;
typedef unsigned long UInt;
typedef long Int;
typedef struct { double x,y; } CGPoint;
typedef struct { double width,height; } CGSize;
typedef struct { CGPoint origin; CGSize size; } CGRect;
typedef struct { double top,left,bottom,right; } UIEdgeInsets;
#define nil ((id)0)
#define YES ((BOOL)1)
#define NO ((BOOL)0)
@class NSString, NSArray, NSURL, NSDictionary, NSError, NSData, NSNumber;
__attribute__((objc_root_class))
@interface NSObject
+ (instancetype)new;
+ (instancetype)alloc;
+ (Class)class;
- (BOOL)isKindOfClass:(Class)c;
@end
@interface NSString:NSObject
+ (instancetype)stringWithFormat:(NSString *)fmt,... __attribute__((format(__NSString__,1,2)));
- (NSString *)stringByAppendingString:(NSString *)s;
- (NSString *)stringByAppendingPathComponent:(NSString *)s;
- (BOOL)hasPrefix:(NSString *)s;
- (BOOL)isEqualToString:(NSString *)s;
- (NSArray *)componentsSeparatedByString:(NSString *)sep;
@property(readonly) NSString *stringByRemovingPercentEncoding;
@property(readonly) Int integerValue;
@property(readonly) UInt length;
@end
@interface NSArray:NSObject
@property(readonly) UInt count;
- (id)objectAtIndexedSubscript:(UInt)i;
@end
@interface NSDictionary:NSObject
- (id)objectForKeyedSubscript:(id)key;
@end
@interface NSNumber:NSObject
@property(readonly) long long longLongValue;
@end
@interface NSError:NSObject
@property(readonly) NSString *localizedDescription;
@end
@interface NSUUID:NSObject
+ (instancetype)UUID;
@property(readonly) NSString *UUIDString;
@end
@interface NSUserDefaults:NSObject
+ (instancetype)standardUserDefaults;
- (void)setObject:(id)o forKey:(NSString *)key;
- (NSString *)stringForKey:(NSString *)key;
- (void)removeObjectForKey:(NSString *)key;
@end
@interface NSURL:NSObject
+ (instancetype)URLWithString:(NSString *)s;
+ (instancetype)fileURLWithPath:(NSString *)s;
@property(readonly) NSString *host,*scheme,*query,*path,*absoluteString;
@end
@interface NSMutableURLRequest:NSObject
+ (instancetype)requestWithURL:(NSURL *)url;
@property(copy) NSString *HTTPMethod;
@property double timeoutInterval;
@end
@interface NSHTTPURLResponse:NSObject
@property(readonly) Int statusCode;
@end
@interface NSURLSessionTask:NSObject
- (void)resume;
@end
@interface NSURLSessionConfiguration:NSObject
+ (instancetype)ephemeralSessionConfiguration;
@property double timeoutIntervalForRequest;
@end
@interface NSURLSession:NSObject
+ (instancetype)sessionWithConfiguration:(NSURLSessionConfiguration *)config delegate:(id)delegate delegateQueue:(id)queue;
- (NSURLSessionTask *)dataTaskWithRequest:(id)request completionHandler:(void (^)(NSData *,NSHTTPURLResponse *,NSError *))handler;
- (NSURLSessionTask *)downloadTaskWithURL:(NSURL *)url completionHandler:(void (^)(NSURL *,NSHTTPURLResponse *,NSError *))handler;
@end
@interface NSJSONSerialization:NSObject
+ (id)JSONObjectWithData:(NSData *)data options:(UInt)flags error:(NSError **)error;
@end
@interface NSOperationQueue:NSObject
+ (instancetype)mainQueue;
- (void)addOperationWithBlock:(void (^)(void))block;
@end
@interface NSFileManager:NSObject
+ (instancetype)defaultManager;
- (BOOL)moveItemAtURL:(NSURL *)src toURL:(NSURL *)dest error:(NSError **)err;
- (BOOL)removeItemAtURL:(NSURL *)url error:(NSError **)err;
- (NSDictionary *)attributesOfItemAtPath:(NSString *)path error:(NSError **)err;
@end
extern NSString *NSTemporaryDirectory(void);
extern NSString *const NSFileSize;
@interface NSTimer:NSObject
+ (instancetype)scheduledTimerWithTimeInterval:(double)seconds repeats:(BOOL)repeats block:(void (^)(NSTimer *))block;
@end
@interface UIColor:NSObject
+ (instancetype)colorWithRed:(double)r green:(double)g blue:(double)b alpha:(double)a;
+ (instancetype)whiteColor;
@end
@interface UIFont:NSObject
+ (instancetype)systemFontOfSize:(double)points weight:(double)weight;
@end
@interface CALayer:NSObject
@property double cornerRadius;
@end
@interface UIView:NSObject
- (instancetype)initWithFrame:(CGRect)r;
@property CGRect frame;
@property(readonly) CGRect bounds;
@property(readonly) UIEdgeInsets safeAreaInsets;
@property(strong) UIColor *backgroundColor,*tintColor;
@property(readonly) CALayer *layer;
@property BOOL clipsToBounds;
@property double alpha;
- (void)addSubview:(UIView *)v;
- (BOOL)endEditing:(BOOL)force;
@end
@interface UIScreen:NSObject
+ (instancetype)mainScreen;
@property(readonly) CGRect bounds;
@end
@interface UIViewController:NSObject
@property(strong) UIView *view;
- (void)viewDidLoad;
- (void)viewDidLayoutSubviews;
@property(readonly) Int preferredStatusBarStyle;
@end
@interface UIWindow:UIView
@property(strong) UIViewController *rootViewController;
- (void)makeKeyAndVisible;
@end
@interface UIScrollView:UIView
@property CGSize contentSize;
@property Int keyboardDismissMode,contentInsetAdjustmentBehavior;
@end
@interface UILabel:UIView
@property(copy) NSString *text;
@property(strong) UIColor *textColor;
@property(strong) UIFont *font;
@property Int numberOfLines,textAlignment;
@end
@interface UIControl:UIView
@property(getter=isEnabled) BOOL enabled;
- (void)addTarget:(id)target action:(SEL)action forControlEvents:(UInt)events;
@end
@interface UIButton:UIControl
+ (instancetype)buttonWithType:(Int)type;
- (void)setTitle:(NSString *)s forState:(UInt)state;
- (void)setTitleColor:(UIColor *)c forState:(UInt)state;
@property(readonly) UILabel *titleLabel;
@end
@interface UITextField:UIControl
@property(copy) NSString *text,*placeholder;
@property(strong) UIColor *textColor;
@property(strong) UIFont *font;
@property Int keyboardType,autocapitalizationType,autocorrectionType,returnKeyType,textAlignment,keyboardAppearance;
@end
@interface UISwitch:UIControl
@property(getter=isOn) BOOL on;
@property(strong) UIColor *onTintColor;
@end
@protocol UIApplicationDelegate
@end
@interface UIApplication:NSObject
+ (instancetype)sharedApplication;
@property(readonly) Int applicationState;
@property(getter=isIdleTimerDisabled) BOOL idleTimerDisabled;
@end
extern int UIApplicationMain(int argc,char **argv,NSString *app,NSString *delegate);
extern BOOL UIVideoAtPathIsCompatibleWithSavedPhotosAlbum(NSString *path);
@interface PHPhotoLibrary:NSObject
+ (instancetype)sharedPhotoLibrary;
+ (void)requestAuthorizationForAccessLevel:(Int)level handler:(void (^)(Int))handler;
- (void)performChanges:(void (^)(void))changes completionHandler:(void (^)(BOOL,NSError *))completion;
@end
@interface PHAssetCreationRequest:NSObject
+ (instancetype)creationRequestForAsset;
- (void)addResourceWithType:(Int)type fileURL:(NSURL *)url options:(id)options;
@end
