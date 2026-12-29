#import "Platform.h"

static UIColor *rgb(UInt c) {
    return [UIColor colorWithRed:((c>>16)&255)/255.0 green:((c>>8)&255)/255.0 blue:(c&255)/255.0 alpha:1];
}
static CGRect box(double x,double y,double w,double h) { return (CGRect){{x,y},{w,h}}; }
static void mainThread(void (^work)(void)) { [[NSOperationQueue mainQueue] addOperationWithBlock:work]; }
static BOOL text(id v) { return [v isKindOfClass:NSString.class] && [v length]>0; }
static NSString *endpoint(NSString *raw) {
    if(!text(raw))return nil;
    NSString *url=[raw hasPrefix:@"http://"] ? raw : [@"http://" stringByAppendingString:raw];
    NSURL *parsed=[NSURL URLWithString:url];
    NSArray *parts=[parsed.host componentsSeparatedByString:@"."];
    if(parts.count!=4)return nil;
    Int octets[4];
    for(UInt i=0;i<4;i++){
        NSString *s=parts[i];
        Int n=s.integerValue;
        if(n<0 || n>255 || ![s isEqualToString:[NSString stringWithFormat:@"%ld",n]])return nil;
        octets[i]=n;
    }
    if(!(octets[0]==10 || (octets[0]==192 && octets[1]==168) ||
        (octets[0]==172 && octets[1]>=16 && octets[1]<=31)))return nil;
    NSArray *pieces=[url componentsSeparatedByString:@":"];
    if(pieces.count!=3)return nil;
    Int port=[pieces[2] integerValue];
    if(port<1 || port>65535)return nil;
    NSString *base=[NSString stringWithFormat:@"http://%@:%ld",parsed.host,port];
    if(![base isEqualToString:url] && ![[base stringByAppendingString:@"/"] isEqualToString:url])return nil;
    return base;
}
static NSString *failure(NSHTTPURLResponse *r,NSError *err){
    if(err)return err.localizedDescription;
    if(r.statusCode==401)return @"Bật Kết nối nhanh trên PC và kiểm tra Wi-Fi.";
    if(r.statusCode==404)return @"Không tìm thấy video. Hãy kiểm tra lại hàng đợi.";
    if(r.statusCode!=200)return [NSString stringWithFormat:@"PC trả về HTTP %ld.",r.statusCode];
    return nil;
}
@interface Receiver : UIViewController {
    UIScrollView *page;
    UILabel *brand,*author,*intro,*caption,*count,*status,*autoLabel,*hint,*stats;
    UIButton *receive,*inspect;
    UITextField *address;
    UISwitch *automatic;
    UIView *panel;
    NSURLSession *session;
    NSString *base;
    NSArray *batch;
    UInt index,saved;
    BOOL busy,autoBatch;
}
- (void)connect:(NSString *)value;
- (void)fetch:(BOOL)download;
- (void)nextVideo;
- (void)confirm:(NSURL *)url key:(NSString *)key;
@end

@implementation Receiver
- (Int)preferredStatusBarStyle { return 1; }
- (UILabel *)label:(NSString *)s size:(double)size weight:(double)weight color:(UInt)color {
    UILabel *l=[UILabel new];
    l.text=s; l.font=[UIFont systemFontOfSize:size weight:weight];
    l.textColor=rgb(color);l.numberOfLines=0;
    [page addSubview:l];
    return l;
}
- (UIButton *)button:(NSString *)name action:(SEL)selector primary:(BOOL)primary {
    UIButton *b=[UIButton buttonWithType:1];
    [b setTitle:name forState:0];
    b.backgroundColor=rgb(primary?0x3769f6:0x1d2c46);
    b.layer.cornerRadius=15;
    [b setTitleColor:UIColor.whiteColor forState:0];
    b.titleLabel.font=[UIFont systemFontOfSize:16 weight:0.3];
    [b addTarget:self action:selector forControlEvents:64];
    [page addSubview:b];return b;
}
- (void)viewDidLoad {
    [super viewDidLoad];
    self.view.backgroundColor=rgb(0x0b0f19);
    page=[UIScrollView new];
    page.contentInsetAdjustmentBehavior=2;
    page.keyboardDismissMode=1;
    [self.view addSubview:page];
    panel=[UIView new];panel.layer.cornerRadius=23;panel.backgroundColor=rgb(0x142340);[page addSubview:panel];
    brand=[self label:@"iSyncDrop" size:30 weight:0.5 color:0xffffff];
    author=[self label:@"by HYDB" size:14 weight:0.4 color:0x93bbff];
    author.textAlignment=1;author.backgroundColor=rgb(0x172c52);author.layer.cornerRadius=10;author.clipsToBounds=YES;
    intro=[self label:@"Nhận video từ máy tính" size:16 weight:0 color:0xaabbd6];
    caption=[self label:@"MÁY TÍNH · WI-FI" size:12 weight:0.4 color:0x98b6e7];
    address=[UITextField new];address.backgroundColor=rgb(0x0b1322);
    address.textColor=UIColor.whiteColor;address.font=[UIFont systemFontOfSize:17 weight:0.2];
    address.keyboardType=3;address.keyboardAppearance=1;address.autocapitalizationType=0;address.autocorrectionType=1;
    address.textAlignment=1;address.returnKeyType=9;address.layer.cornerRadius=14;
    address.placeholder=@"192.168.1.147:5050";
    address.text=[NSUserDefaults.standardUserDefaults stringForKey:@"PC"];
    [address addTarget:self action:@selector(inspectPC) forControlEvents:1<<19];
    [page addSubview:address];
    inspect=[self button:@"Kiểm tra kết nối" action:@selector(inspectPC) primary:NO];
    count=[self label:@"Chờ kết nối" size:26 weight:0.45 color:0xffffff];
    status=[self label:@"Bật Kết nối nhanh trên PC. Quét QR bằng Camera rồi chọn Mở app hoặc nhập IP và cổng ở trên." size:15 weight:0 color:0xb8cdf3];
    receive=[self button:@"Lưu tất cả vào Ảnh" action:@selector(receiveAll) primary:YES];
    autoLabel=[self label:@"Tự nhận video mới" size:17 weight:0.3 color:0xf2f6ff];
    automatic=[UISwitch new];automatic.onTintColor=rgb(0x4175ff);
    [automatic addTarget:self action:@selector(toggle) forControlEvents:1<<12];[page addSubview:automatic];
    hint=[self label:@"Kiểm tra mỗi 5 giây khi app đang mở. Chỉ kết nối với máy tính và mạng Wi-Fi tin cậy." size:14 weight:0 color:0x94a7c5];
    stats=[self label:@"Đã lưu trong phiên này · 0" size:14 weight:0.3 color:0x60dec0];
    NSURLSessionConfiguration *config=NSURLSessionConfiguration.ephemeralSessionConfiguration;
    config.timeoutIntervalForRequest=30;
    session=[NSURLSession sessionWithConfiguration:config delegate:self delegateQueue:nil];
    [NSTimer scheduledTimerWithTimeInterval:5 repeats:YES block:^(NSTimer *timer){
        if(self->automatic.isOn && !self->busy && UIApplication.sharedApplication.applicationState==0)
            [self fetch:YES];
    }];
}
- (void)viewDidLayoutSubviews {
    [super viewDidLayoutSubviews];
    CGRect bounds=self.view.bounds;
    UIEdgeInsets area=self.view.safeAreaInsets;
    double w=bounds.size.width-40, y=area.top+17;
    page.frame=bounds;
    page.contentSize=(CGSize){bounds.size.width,y+655+area.bottom};
    brand.frame=box(20,y,195,42);author.frame=box(w-65,y+6,85,30);
    intro.frame=box(20,y+43,w,24);
    caption.frame=box(20,y+100,w,18);
    address.frame=box(20,y+126,w,48);
    inspect.frame=box(20,y+184,w,44);
    panel.frame=box(20,y+250,w,218);
    count.frame=box(38,y+265,w-36,36);
    status.frame=box(38,y+302,w-36,86);
    receive.frame=box(36,y+399,w-32,52);
    autoLabel.frame=box(20,y+491,w-60,36);
    automatic.frame=box(w-31,y+492,51,31);
    hint.frame=box(20,y+530,w,67);
    stats.frame=box(20,y+609,w,24);
}
- (void)connect:(NSString *)value {
    if(busy || !endpoint(value))return;
    automatic.on=NO;address.enabled=YES;address.text=endpoint(value);
    count.text=@"Đã nhận địa chỉ";
    status.text=@"Kiểm tra địa chỉ máy tính trước khi nhận video.";
    status.textColor=rgb(0xb8cdf3);
}
- (void)URLSession:(NSURLSession *)s task:(NSURLSessionTask *)task willPerformHTTPRedirection:(NSHTTPURLResponse *)r
        newRequest:(id)request completionHandler:(void (^)(id))handler { handler(nil); }
- (void)lockControls:(BOOL)on {
    busy=on;receive.enabled=!on;inspect.enabled=!on;address.enabled=!on && !automatic.isOn;
    receive.alpha=on?0.55:1;inspect.alpha=on?0.55:1;
    UIApplication.sharedApplication.idleTimerDisabled=on;
}
- (void)fail:(NSString *)message {
    automatic.on=NO;[self lockControls:NO];
    count.text=@"Chưa hoàn tất";status.text=message;status.textColor=rgb(0xffbe79);
}
- (void)inspectPC { [self fetch:NO]; }
- (void)receiveAll { [self fetch:YES]; }
- (void)toggle {
    address.enabled=!automatic.isOn && !busy;
    if(automatic.isOn && !busy)[self fetch:YES];
}
- (void)fetch:(BOOL)download {
    if(busy)return;
    [self.view endEditing:YES];
    base=endpoint(address.text);
    if(!base){[self fail:@"Nhập IPv4 nội bộ kèm cổng, ví dụ 192.168.1.147:5050."];return;}
    autoBatch=automatic.isOn;
    [self lockControls:YES];
    status.textColor=rgb(0xb8cdf3);
    if(!autoBatch)status.text=@"Đang kiểm tra Outbox…";
    NSURL *url=[NSURL URLWithString:[base stringByAppendingString:@"/api/list"]];
    NSMutableURLRequest *request=[NSMutableURLRequest requestWithURL:url];request.timeoutInterval=12;
    [[session dataTaskWithRequest:request completionHandler:^(NSData *data,NSHTTPURLResponse *r,NSError *err){
        NSString *problem=failure(r,err);
        id items=(!problem && data)?[NSJSONSerialization JSONObjectWithData:data options:0 error:0]:nil;
        mainThread(^{
            if(problem || ![items isKindOfClass:NSArray.class]){[self fail:problem?:@"Phản hồi không hợp lệ."];return;}
            [NSUserDefaults.standardUserDefaults setObject:self->base forKey:@"PC"];
            self->batch=items; self->index=0;
            self->count.text=[NSString stringWithFormat:@"%lu video",self->batch.count];
            if(!download || !self->batch.count){
                self->status.text=self->batch.count?@"Sẵn sàng lưu vào thư viện Ảnh.":@"Đã kết nối. Đang chờ video mới từ PC.";
                [self lockControls:NO];return;
            }
            [PHPhotoLibrary requestAuthorizationForAccessLevel:1 handler:^(Int state){
                mainThread(^{
                    if(state==3 || state==4)[self nextVideo];
                    else [self fail:@"Cho phép iSyncDrop thêm video vào Ảnh trong Cài đặt iPhone."];
                });
            }];
        });
    }] resume];
}
- (void)nextVideo {
    if(index>=batch.count || (autoBatch && (!automatic.isOn || UIApplication.sharedApplication.applicationState!=0))){
        [self lockControls:NO];
        count.text=index==batch.count?@"Đã hoàn tất":@"Đã tạm dừng";
        status.text=[NSString stringWithFormat:@"Đã xác nhận %lu/%lu video với máy tính.",index,batch.count];
        return;
    }
    NSDictionary *item=batch[index];
    if(![item isKindOfClass:NSDictionary.class]){[self fail:@"Danh sách video không hợp lệ."];return;}
    NSString *path=item[@"downloadUrl"],*ack=item[@"savedUrl"];
    NSNumber *size=item[@"bytes"];
    if(!text(path) || !text(ack) || ![path hasPrefix:@"/api/file/"] || ![ack hasPrefix:@"/api/saved/"] ||
       ![size isKindOfClass:NSNumber.class] || size.longLongValue<=0){
        [self fail:@"Mở bản iSyncDrop by HYDB mới trên PC rồi thử lại."];return;
    }
    NSURL *video=[NSURL URLWithString:[base stringByAppendingString:path]];
    NSURL *receipt=[NSURL URLWithString:[base stringByAppendingString:ack]];
    if(!video || !receipt){[self fail:@"Đường dẫn video không hợp lệ."];return;}
    NSString *key=[@"saved:" stringByAppendingString:ack];
    count.text=[NSString stringWithFormat:@"Video %lu / %lu",index+1,batch.count];
    if([NSUserDefaults.standardUserDefaults stringForKey:key]){[self confirm:receipt key:key];return;}
    status.text=@"Đang tải video từ PC…";
    [[session downloadTaskWithURL:video completionHandler:^(NSURL *temp,NSHTTPURLResponse *r,NSError *err){
        NSString *problem=failure(r,err);
        if(problem || !temp){mainThread(^{[self fail:problem?:@"Không nhận được tệp."];});return;}
        NSFileManager *fm=NSFileManager.defaultManager;
        NSNumber *length=[fm attributesOfItemAtPath:temp.path error:0][NSFileSize];
        if(length.longLongValue!=size.longLongValue){mainThread(^{[self fail:@"Tệp tải chưa đầy đủ."];});return;}
        NSString *name=[NSUUID.UUID.UUIDString stringByAppendingString:@".mp4"];
        NSURL *local=[NSURL fileURLWithPath:[NSTemporaryDirectory() stringByAppendingPathComponent:name]];
        NSError *moveError=nil;
        if(![fm moveItemAtURL:temp toURL:local error:&moveError]){
            mainThread(^{[self fail:moveError.localizedDescription];});return;
        }
        mainThread(^{
            if(!UIVideoAtPathIsCompatibleWithSavedPhotosAlbum(local.path)){
                [fm removeItemAtURL:local error:0];[self fail:@"Video không tương thích với Ảnh."];return;
            }
            self->status.text=@"Đang lưu vào thư viện Ảnh…";
            [PHPhotoLibrary.sharedPhotoLibrary performChanges:^{
                [[PHAssetCreationRequest creationRequestForAsset] addResourceWithType:2 fileURL:local options:nil];
            } completionHandler:^(BOOL ok,NSError *photoError){
                [fm removeItemAtURL:local error:0];
                if(ok)[NSUserDefaults.standardUserDefaults setObject:@"yes" forKey:key];
                mainThread(^{
                    if(!ok){[self fail:photoError.localizedDescription?:@"Không thể lưu video."];return;}
                    self->saved++;
                    self->stats.text=[NSString stringWithFormat:@"Đã lưu trong phiên này · %lu",self->saved];
                    [self confirm:receipt key:key];
                });
            }];
        });
    }] resume];
}
- (void)confirm:(NSURL *)url key:(NSString *)key {
    status.text=@"Đã lưu vào Ảnh. Đang xác nhận với máy tính…";
    NSMutableURLRequest *req=[NSMutableURLRequest requestWithURL:url];req.HTTPMethod=@"POST";
    [[session dataTaskWithRequest:req completionHandler:^(NSData *data,NSHTTPURLResponse *r,NSError *err){
        NSString *problem=failure(r,err);
        mainThread(^{
            if(problem){[self fail:[@"Đã lưu vào Ảnh. Chưa xác nhận với PC. " stringByAppendingString:problem]];return;}
            [NSUserDefaults.standardUserDefaults removeObjectForKey:key];
            self->index++;[self nextVideo];
        });
    }] resume];
}
@end

@interface DropDelegate : NSObject <UIApplicationDelegate>
@property(strong) UIWindow *window;
@end
@implementation DropDelegate
- (BOOL)application:(UIApplication *)app didFinishLaunchingWithOptions:(NSDictionary *)options {
    self.window=[[UIWindow alloc] initWithFrame:UIScreen.mainScreen.bounds];
    self.window.rootViewController=[Receiver new];
    [self.window makeKeyAndVisible];return YES;
}
- (BOOL)application:(UIApplication *)app openURL:(NSURL *)url options:(NSDictionary *)options {
    if(![url.scheme isEqualToString:@"isyncdrophydb"] || ![url.host isEqualToString:@"connect"] ||
       ![url.query hasPrefix:@"pc="])return NO;
    NSArray *pair=[url.query componentsSeparatedByString:@"="];
    if(pair.count!=2)return NO;
    NSString *value=[pair[1] stringByRemovingPercentEncoding];
    if(!endpoint(value))return NO;
    [(Receiver *)self.window.rootViewController connect:value];return YES;
}
@end

int main(int argc,char **argv) {
    @autoreleasepool { return UIApplicationMain(argc,argv,nil,@"DropDelegate"); }
}
