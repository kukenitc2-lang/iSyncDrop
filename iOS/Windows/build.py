"""Build the native arm64 receiver on Windows. No Apple identity is included."""
import os, sys, subprocess, plistlib, zipfile, hashlib, tarfile, shutil, urllib.request
from pathlib import Path
source = Path(__file__).resolve().parent
root = source.parents[1]
os.chdir(root)
tools = root/'obj/ios-tools'
temp = root/'obj/ios'
temp.mkdir(exist_ok=True,parents=True)
sys.path.insert(0,str(tools))
zig = tools/'ziglang/zig.exe'
if not zig.exists():
    subprocess.run([sys.executable,'-m','pip','install','--target',str(tools),'ziglang==0.13.0','lief==1.0.0','pillow==13.0.0'],check=True)
import lief
from PIL import Image, ImageDraw
lld = temp/'rust-lld.exe'
if not lld.exists():
    package='rustc-1.86.0-x86_64-pc-windows-msvc'
    archive=temp/'rust.tar.xz'
    if not archive.exists():
        urllib.request.urlretrieve('https://static.rust-lang.org/dist/'+package+'.tar.xz',archive)
    if hashlib.sha256(archive.read_bytes()).hexdigest()!='fdde839fea274529a31e51eb85c6df1782cc8479c9d1bc24e2914d66a0de41ab':
        raise ValueError('Unexpected Rust package digest')
    with tarfile.open(archive,'r:xz') as tar:
        with tar.extractfile(package+'/rustc/lib/rustlib/x86_64-pc-windows-msvc/bin/rust-lld.exe') as src, lld.open('wb') as dst:
            shutil.copyfileobj(src,dst)
obj=temp/'Receiver.o'
subprocess.run([zig,'cc','-target','aarch64-ios.15.0','-O2','-g0','-fno-sanitize=all','-fobjc-arc','-fblocks','-Wall','-Werror','-c',source/'Receiver.m','-o',obj],check=True)
# Link-time text interfaces only. The app loads the actual frameworks from iOS.
def classes(names):
    return ['_OBJC_CLASS_$_'+name for name in names.split()]
exports = {
    'libSystem':['dyld_stub_binder','__NSConcreteStackBlock','__NSConcreteGlobalBlock','__Block_object_assign','__Block_object_dispose','___stack_chk_guard','___stack_chk_fail','_memcpy','_memset'],
    'libobjc':classes('NSObject')+['_OBJC_METACLASS_$_NSObject','__objc_empty_cache']+['_objc_'+s for s in 'alloc alloc_init autoreleasePoolPop autoreleasePoolPush autoreleaseReturnValue getProperty msgSend msgSendSuper2 release retain retainBlock retainAutoreleasedReturnValue setProperty_atomic storeStrong unsafeClaimAutoreleasedReturnValue'.split()],
    'CoreFoundation':['___CFConstantStringClassReference'],
    'Foundation':classes('NSArray NSDictionary NSFileManager NSJSONSerialization NSMutableURLRequest NSNumber NSOperationQueue NSString NSTimer NSURL NSURLSession NSURLSessionConfiguration NSUUID NSUserDefaults')+['_NSTemporaryDirectory','_NSFileSize'],
    'UIKit':classes('UIApplication UIButton UIColor UIFont UILabel UIScreen UIScrollView UISwitch UITextField UIView UIViewController UIWindow')+['_OBJC_METACLASS_$_UIViewController','_UIApplicationMain','_UIVideoAtPathIsCompatibleWithSavedPhotosAlbum'],
    'Photos':classes('PHAssetCreationRequest PHPhotoLibrary')
}
stubs=[]
for lib,symbols in exports.items():
    path={'libSystem':'/usr/lib/libSystem.B.dylib','libobjc':'/usr/lib/libobjc.A.dylib'}.get(lib,f'/System/Library/Frameworks/{lib}.framework/{lib}')
    stub=temp/(lib+'.tbd')
    stub.write_text(f"""--- !tapi-tbd
tbd-version: 4
targets: [ arm64-ios ]
install-name: '{path}'
exports:
  - targets: [ arm64-ios ]
    symbols: [ {', '.join(repr(x) for x in symbols)} ]
...
""",encoding='ascii')
    stubs.append(stub)
binary=temp/'iSyncDrop'
subprocess.run([lld,'-flavor','darwin','-arch','arm64','-platform_version','ios','15.0','18.0','-pie','-no_adhoc_codesign','-dead_strip','-o',binary,obj,*stubs],check=True)
info=plistlib.loads((source.parent/'Info.plist').read_bytes())
info.update(CFBundleExecutable='iSyncDrop',CFBundleName='iSyncDrop',CFBundleIdentifier='com.hydb.iSyncDrop',
            CFBundleSupportedPlatforms=['iPhoneOS'],MinimumOSVersion='15.0',UIDeviceFamily=[1],
            UIRequiredDeviceCapabilities=['arm64'],DTPlatformName='iphoneos',CFBundleVersion='2',
            CFBundleIcons={'CFBundlePrimaryIcon':{'CFBundleIconFiles':['AppIcon60x60']}},
            CFBundleIconFiles=['AppIcon60x60'])
(temp/'Info.plist').write_bytes(plistlib.dumps(info))
# Render the original iSyncDrop mark at both iPhone icon scales.
art=Image.new('RGB',(1024,1024))
draw=ImageDraw.Draw(art)
for y in range(1024):
    draw.line((0,y,1024,y),fill=(55-y*28//1024,153-y*78//1024,255-y*32//1024))
for line in [[(206,458),(436,228),(674,466)],[(350,558),(588,796),(818,566)]]:
    draw.line(line,'white',width=100,joint='curve')
    for x,y in line:draw.ellipse((x-50,y-50,x+50,y+50),fill='white')
icons=[]
for scale in [2,3]:
    icon=temp/f'AppIcon60x60@{scale}x.png'
    art.resize((60*scale,60*scale),Image.Resampling.LANCZOS).save(icon)
    icons.append(icon)
out=root/'dist/iSyncDrop-HYDB-arm64.ipa'
out.parent.mkdir(exist_ok=True)
with zipfile.ZipFile(out,'w') as z:
    for f in [binary,temp/'Info.plist',*icons]:
        entry=zipfile.ZipInfo('Payload/iSyncDrop.app/'+f.name)
        entry.create_system=3
        entry.external_attr=(0o100755 if f==binary else 0o100644)<<16
        z.writestr(entry,f.read_bytes(),compress_type=zipfile.ZIP_DEFLATED)
with zipfile.ZipFile(out) as z:
    assert z.testzip() is None
    meta=plistlib.loads(z.read('Payload/iSyncDrop.app/Info.plist'))
    exe='Payload/iSyncDrop.app/'+meta['CFBundleExecutable']
    assert z.getinfo(exe).external_attr>>16==0o100755
    assert z.read(exe)==binary.read_bytes() and '$(' not in str(meta)
b=lief.parse(str(binary))
assert b.header.cpu_type.name=='ARM64' and b.header.file_type.name=='EXECUTE'
assert b.has_main_command and b.build_version.platform.name=='IOS'
assert len(b.libraries)==6 and not b.has_code_signature
print(b.header,b.build_version)
print([x.name for x in b.libraries])
print(out,out.stat().st_size,hashlib.sha256(out.read_bytes()).hexdigest())
