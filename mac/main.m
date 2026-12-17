#import <Cocoa/Cocoa.h>
#import <WebKit/WebKit.h>
#import <Security/Security.h>
#import <CommonCrypto/CommonDigest.h>

static NSString *repo=@"Andrew201456/Planner";
static NSString *version(void){return [NSBundle.mainBundle objectForInfoDictionaryKey:@"CFBundleShortVersionString"];}
static NSString *session(NSString *save){
    NSMutableDictionary *q=[@{(__bridge id)kSecClass:(__bridge id)kSecClassGenericPassword,
        (__bridge id)kSecAttrService:@"gr.andrewflame.planner",
        (__bridge id)kSecAttrAccount:@"session"} mutableCopy];
    if(save){
        SecItemDelete((__bridge CFDictionaryRef)q);
        if(save.length){
            q[(__bridge id)kSecValueData]=[save dataUsingEncoding:NSUTF8StringEncoding];
            if(SecItemAdd((__bridge CFDictionaryRef)q,NULL)!=errSecSuccess)return @"";
        }
        return save;
    }
    q[(__bridge id)kSecReturnData]=@YES;
    CFTypeRef data=NULL;
    if(SecItemCopyMatching((__bridge CFDictionaryRef)q,&data)!=errSecSuccess)return @"";
    return [[NSString alloc]initWithData:CFBridgingRelease(data) encoding:NSUTF8StringEncoding]?:@"";
}
@interface Planner:NSObject<NSApplicationDelegate,WKScriptMessageHandler,WKNavigationDelegate,WKUIDelegate>
@property(strong) NSWindow *window;
@property(strong) WKWebView *web;
@property(copy) NSString *token;
@property BOOL updating;
@property BOOL testMode;
@end
@implementation Planner
-(void)applicationDidFinishLaunching:(NSNotification*)notification{
    self.testMode=[NSProcessInfo.processInfo.arguments containsObject:@"--test-ui"];
    if(self.testMode)dispatch_after(dispatch_time(DISPATCH_TIME_NOW,30*NSEC_PER_SEC),dispatch_get_main_queue(),^{exit(2);});
    NSMenu *menu=[NSMenu new];
    for(NSString *name in @[@"Planner",@"Επεξεργασία"]){
        NSMenuItem *item=[menu addItemWithTitle:name action:nil keyEquivalent:@""];
        NSMenu *sub=[[NSMenu alloc]initWithTitle:name];item.submenu=sub;
        if([name isEqual:@"Planner"])[sub addItemWithTitle:@"Έξοδος" action:@selector(terminate:) keyEquivalent:@"q"];
        else for(NSArray *a in @[@[@"Αναίρεση",@"undo:",@"z"],@[@"Αποκοπή",@"cut:",@"x"],@[@"Αντιγραφή",@"copy:",@"c"],@[@"Επικόλληση",@"paste:",@"v"],@[@"Επιλογή όλων",@"selectAll:",@"a"]])
            [sub addItemWithTitle:a[0] action:NSSelectorFromString(a[1]) keyEquivalent:a[2]];
    }
    NSApp.mainMenu=menu;
    self.window=[[NSWindow alloc]initWithContentRect:NSMakeRect(0,0,1080,690) styleMask:15 backing:NSBackingStoreBuffered defer:NO];
    self.window.releasedWhenClosed=NO;self.window.minSize=NSMakeSize(800,530);self.window.title=@"Planner";
    WKWebViewConfiguration *config=[WKWebViewConfiguration new];
    [config.userContentController addScriptMessageHandler:self name:@"planner"];
    self.web=[[WKWebView alloc]initWithFrame:self.window.contentView.bounds configuration:config];
    self.web.navigationDelegate=self;self.web.UIDelegate=self;self.window.contentView=self.web;
    NSURL *file=[NSBundle.mainBundle URLForResource:@"index" withExtension:@"html"];
    [self.web loadFileURL:file allowingReadAccessToURL:file.URLByDeletingLastPathComponent];
    [self.window center];[self.window makeKeyAndOrderFront:nil];[NSApp activateIgnoringOtherApps:YES];
}
-(BOOL)applicationShouldTerminateAfterLastWindowClosed:(NSApplication*)app{return YES;}
-(void)webView:(WKWebView*)w decidePolicyForNavigationAction:(WKNavigationAction*)a decisionHandler:(void (^)(WKNavigationActionPolicy))handler{
    handler([a.request.URL.path isEqual:[NSBundle.mainBundle pathForResource:@"index" ofType:@"html"] ]&&a.request.URL.isFileURL?WKNavigationActionPolicyAllow:WKNavigationActionPolicyCancel);
}
-(void)webView:(WKWebView*)w runOpenPanelWithParameters:(WKOpenPanelParameters*)params initiatedByFrame:(WKFrameInfo*)frame completionHandler:(void (^)(NSArray<NSURL*>*))done{
    NSOpenPanel *p=[NSOpenPanel openPanel];p.allowedFileTypes=@[@"png",@"jpg",@"jpeg"];
    [p beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r){done(r==NSModalResponseOK?p.URLs:nil);}];
}
-(void)reply:(NSNumber*)i value:(id)v error:(NSString*)error{
    NSData *data=[NSJSONSerialization dataWithJSONObject:@[i,error?:@"",v?:[NSNull null]] options:0 error:nil];
    NSString *b64=[data base64EncodedStringWithOptions:0];
    dispatch_async(dispatch_get_main_queue(),^{[self.web evaluateJavaScript:[NSString stringWithFormat:@"receive('%@')",b64] completionHandler:nil];});
}
-(void)userContentController:(WKUserContentController*)u didReceiveScriptMessage:(WKScriptMessage*)m{
    if(!m.frameInfo.mainFrame||![m.body isKindOfClass:NSDictionary.class])return;
    NSDictionary *msg=m.body;NSNumber *i=msg[@"id"];NSString *path=msg[@"path"];
    if([path isEqual:@"version"]){[self reply:i value:version() error:nil];return;}
    if([path isEqual:@"update"]){if(!self.updating){self.updating=YES;dispatch_async(dispatch_get_global_queue(0,0),^{[self update:i];});}return;}
    if(self.testMode){
        if([path isEqual:@"session"]){
            [self reply:i value:nil error:@"login"];
            dispatch_after(dispatch_time(DISPATCH_TIME_NOW,2*NSEC_PER_SEC),dispatch_get_main_queue(),^{
                [self.web evaluateJavaScript:@"document.getElementById('login') !== null && document.getElementById('ver').textContent.length > 0" completionHandler:^(id ok,NSError *error){
                    NSLog(@"Planner login UI: %@ %@",ok,error);exit([ok boolValue]?0:3);
                }];
            });
        }
        return;
    }
    if([path isEqual:@"logout"]){self.token=nil;session(@"");[self reply:i value:@YES error:nil];return;}
    BOOL login=[path isEqual:@"login"];
    if([path isEqual:@"session"]){self.token=session(nil);if(!self.token.length){[self reply:i value:nil error:@"login"];return;}}
    if(!login&&![path isEqual:@"session"]&&![path hasPrefix:@"planner?"]&&![path hasPrefix:@"work?"])return;
    NSMutableURLRequest *r=[NSMutableURLRequest requestWithURL:[NSURL URLWithString:[@"https://planner.asmylonas8.workers.dev/api/" stringByAppendingString:path]] cachePolicy:NSURLRequestReloadIgnoringLocalCacheData timeoutInterval:25];
    if(!login&&self.token.length)[r setValue:[@"Bearer " stringByAppendingString:self.token] forHTTPHeaderField:@"Authorization"];
    if(msg[@"body"]){
        r.HTTPMethod=login?@"POST":@"PUT";[r setValue:@"application/json" forHTTPHeaderField:@"Content-Type"];
        r.HTTPBody=[NSJSONSerialization dataWithJSONObject:msg[@"body"] options:0 error:nil];
    }
    [[[NSURLSession sharedSession] dataTaskWithRequest:r completionHandler:^(NSData *data,NSURLResponse *res,NSError *err){
        NSInteger code=[(NSHTTPURLResponse*)res statusCode];
        NSMutableDictionary *v=data?[NSJSONSerialization JSONObjectWithData:data options:NSJSONReadingMutableContainers error:nil]:nil;
        if(code!=200||![v isKindOfClass:NSDictionary.class]){
            [self reply:i value:nil error:code==401?(login?@"Λάθος στοιχεία σύνδεσης.":@"login"):code==409?@"Η εγγραφή άλλαξε αλλού.":err.localizedDescription?:@"Αποτυχία επικοινωνίας με το Planner."];return;
        }
        if(login){self.token=v[@"token"];[v removeObjectForKey:@"token"];session([msg[@"remember"] boolValue]?self.token:@"");}
        [self reply:i value:v error:nil];
    }]resume];
}
-(void)phase:(NSString*)s{
    dispatch_async(dispatch_get_main_queue(),^{[self.web evaluateJavaScript:[NSString stringWithFormat:@"phase('%@')",s] completionHandler:nil];});
}
-(void)update:(NSNumber*)i{
    NSFileManager *fm=NSFileManager.defaultManager;
    NSURL *app=NSBundle.mainBundle.bundleURL,*tmp=nil;
    @try{
        NSString *api=[NSString stringWithFormat:@"https://api.github.com/repos/%@/releases?per_page=100",repo];
        NSData *data=[NSData dataWithContentsOfURL:[NSURL URLWithString:api]];
        id releases=data?[NSJSONSerialization JSONObjectWithData:data options:0 error:nil]:nil;
        if(![releases isKindOfClass:NSArray.class])@throw @"Δεν ήταν δυνατός ο έλεγχος.";
        NSString *best=version();NSDictionary *asset=nil;
        for(NSDictionary *rel in releases){
            NSString *tag=rel[@"tag_name"];
            if([rel[@"draft"] boolValue]||[rel[@"prerelease"] boolValue]||[tag rangeOfString:@"^mac-v[0-9]+[.][0-9]+[.][0-9]+$" options:NSRegularExpressionSearch].location==NSNotFound)continue;
            NSString *v=[tag substringFromIndex:5];
            if([v compare:best options:NSNumericSearch]!=NSOrderedDescending)continue;
            for(NSDictionary *a in rel[@"assets"])if([a[@"name"] isEqual:@"Planner.zip"]){asset=a;best=v;}
        }
        if(!asset){[self reply:i value:@"Έχεις την τελευταία έκδοση" error:nil];return;}
        NSString *url=[NSString stringWithFormat:@"https://github.com/%@/releases/download/mac-v%@/Planner.zip",repo,best];
        if(![asset[@"browser_download_url"] isEqual:url]||[asset[@"size"] longLongValue]>30000000)@throw @"Μη έγκυρη έκδοση.";
        [self phase:@"Λήψη ενημέρωσης…"];
        NSData *zip=[NSData dataWithContentsOfURL:[NSURL URLWithString:url]];
        if(!zip.length||zip.length!=[asset[@"size"] unsignedIntegerValue])@throw @"Η λήψη απέτυχε.";
        unsigned char hash[CC_SHA256_DIGEST_LENGTH];CC_SHA256(zip.bytes,(CC_LONG)zip.length,hash);
        NSMutableString *digest=[@"sha256:" mutableCopy];for(int j=0;j<32;j++)[digest appendFormat:@"%02x",hash[j]];
        if(![digest isEqual:asset[@"digest"]])@throw @"Αποτυχία επαλήθευσης.";
        [self phase:@"Εγκατάσταση…"];
        tmp=[fm URLForDirectory:NSItemReplacementDirectory inDomain:NSUserDomainMask appropriateForURL:app create:YES error:nil];
        if(!tmp)@throw @"Μετέφερε το Planner στις Εφαρμογές.";
        NSURL *z=[tmp URLByAppendingPathComponent:@"Planner.zip"],*next=[tmp URLByAppendingPathComponent:@"Planner.app"];
        if(![zip writeToURL:z atomically:YES])@throw @"Αποτυχία αποθήκευσης.";
        NSTask *task=[NSTask launchedTaskWithLaunchPath:@"/usr/bin/ditto" arguments:@[@"-x",@"-k",z.path,tmp.path]];[task waitUntilExit];
        NSDictionary *info=[NSDictionary dictionaryWithContentsOfURL:[next URLByAppendingPathComponent:@"Contents/Info.plist"]];
        if(task.terminationStatus||![info[@"CFBundleIdentifier"] isEqual:NSBundle.mainBundle.bundleIdentifier]||![info[@"CFBundleShortVersionString"] isEqual:best])@throw @"Μη έγκυρο πακέτο.";
        NSString *bak=[@"Planner-backup-" stringByAppendingString:NSUUID.UUID.UUIDString];
        if(![fm replaceItemAtURL:app withItemAtURL:next backupItemName:bak options:NSFileManagerItemReplacementWithoutDeletingBackupItem resultingItemURL:NULL error:nil])@throw @"Χρειάζονται δικαιώματα εγγραφής στις Εφαρμογές.";
        NSURL *backup=[app.URLByDeletingLastPathComponent URLByAppendingPathComponent:bak];
        NSTask *launch=[NSTask launchedTaskWithLaunchPath:@"/usr/bin/open" arguments:@[@"-n",app.path]];[launch waitUntilExit];
        if(launch.terminationStatus){[fm replaceItemAtURL:app withItemAtURL:backup backupItemName:nil options:0 resultingItemURL:NULL error:nil];@throw @"Η επανεκκίνηση απέτυχε.";}
        [fm removeItemAtURL:backup error:nil];dispatch_async(dispatch_get_main_queue(),^{[NSApp terminate:nil];});
    }@catch(id error){[self reply:i value:nil error:[error isKindOfClass:NSString.class]?error:@"Η ενημέρωση απέτυχε."];}
    @finally{if(tmp)[fm removeItemAtURL:tmp error:nil];self.updating=NO;}
}
@end
int main(){@autoreleasepool{NSApplication *app=[NSApplication sharedApplication];Planner *delegate=[Planner new];app.delegate=delegate;[app setActivationPolicy:NSApplicationActivationPolicyRegular];[app run];}return 0;}
