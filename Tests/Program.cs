using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Lilt;

static partial class Program
{
    static int passed;
    static void Check(bool pass,string name)
    {
        if (!pass) throw new Exception("FAIL "+name);
        Console.WriteLine($"PASS {++passed} {name}");
    }
    [STAThread]
    static int Main(string[] args)
    {
        string root=Path.Combine(Path.GetTempPath(),"Lilt-test-"+Guid.NewGuid());
        try
        {
            var local=new LocalStore(root);
            if (args is ["--waves"])
            {
                WaveTests(local);
                Console.WriteLine($"Passed {passed} playback wave checks");
                return 0;
            }
            if (args is ["--palette"])
            {
                PaletteTests(local);
                Console.WriteLine($"Passed {passed} palette checks");
                return 0;
            }
            if (args is ["--playback"])
            {
                Contracts(local).GetAwaiter().GetResult();
                Console.WriteLine($"Passed {passed} API and playback checks");
                return 0;
            }
            if (args is ["--device-check"])
            {
                InspectDevices().GetAwaiter().GetResult();
                return 0;
            }
            if (args is ["--engine-check",string enginePath])
            {
                VerifyLocalStatus(local,enginePath).GetAwaiter().GetResult();
                return 0;
            }
            if (args is ["--views"])
            {
                ViewRestartTests(local);
                Console.WriteLine($"Passed {passed} view restart checks");
                return 0;
            }
            if (args is ["--window"])
            {
                WindowTests(local);
                Console.WriteLine($"Passed {passed} window checks");
                return 0;
            }
            PlayerStateTests(local);
            InstallerTests(local).GetAwaiter().GetResult();
            if (args.Length>0)
            {
                string path=args[0]=="--official" ? Official(local).GetAwaiter().GetResult() : Path.GetFullPath(args[0]);
                Check(Publisher.IsSpotify(path) && !Publisher.IsSpotify(Environment.ProcessPath!),"Spotify publisher and unrelated executable");
                using var version=System.Diagnostics.Process.Start(Soloist.Command(path,"--version"))!;
                var label=version.StandardOutput.ReadToEnd();
                version.WaitForExit();
                Check(version.ExitCode==0 && label.Contains("windows/x86_64"),"Official Soloist "+label.Trim());
                var setup=Soloist.Command(path,"setup-api-key","--data-dir",local.EngineData);
                setup.RedirectStandardInput=true;
                using var cmd=System.Diagnostics.Process.Start(setup)!;
                cmd.StandardInput.WriteLine("offline-test-placeholder");
                cmd.StandardInput.Close();
                Check(cmd.WaitForExit(8000) && cmd.ExitCode==0,"Official stdin setup with dummy input only");
                local.Disconnect();
            }
            Check(Soloist.ExitReason(10).Contains("到期"),"Expired build");
            Check(OAuth.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk")=="E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM","RFC 7636 S256 vector");
            Callback().GetAwaiter().GetResult();
            Contracts(local).GetAwaiter().GetResult();
            local.Disconnect();
            Check(local.Read("test")==null && !Directory.Exists(local.EngineData),"Disconnect cleanup");
            Render(local);
            Console.WriteLine($"Passed {passed} checks");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (Directory.Exists(root)) Directory.Delete(root,true); }
    }
    // Explicit opt-in only. Use the application's normal OAuth path and never print device IDs, names or credentials.
    static async Task InspectDevices()
    {
        var store=new LocalStore();
        var settings=store.Load();
        using var http=new HttpClient(new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false}) {Timeout=TimeSpan.FromSeconds(12)};
        var api=new SpotifyApi(http,new OAuth(http,store,settings.ClientId),default,settings.Device);
        var devices=await api.Devices();
        var playback=await api.State();
        using var observer=new Soloist(store);
        var local=await observer.InspectPlayback(settings.Device,default);
        Console.WriteLine($"Soloist: login={local.Login} status={local.Status} hasItem={local.HasItem} canPlay={local.CanPlay}");
        Console.WriteLine($"Playback: mobile={playback?.Device.Mobile} playing={playback?.Playing}");
        if (playback!=null)
            Console.WriteLine($"Has item={playback.Song!=null} transferBlocked={playback.Disallows.Yes("transferring_playback")} resumeBlocked={playback.Disallows.Yes("resuming")} interruptBlocked={playback.Disallows.Yes("interrupting_playback")}");
        Console.WriteLine($"Connect devices: {devices.Count}");
        foreach (var d in devices)
        {
            var kind=d.MatchesLocal(settings.Device) ? "Lilt" : d.Mobile ? "Mobile" :
                d.Type.Equals("computer",StringComparison.OrdinalIgnoreCase) ? "Computer" : "Other";
            Console.WriteLine($"{kind} active={d.Active} restrictedOrMissingId={d.Restricted} supportsVolume={d.SupportsVolume}");
        }
    }

    static async Task VerifyLocalStatus(LocalStore local,string path)
    {
        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var soloist=new Soloist(local);
        var settings=new Settings { Device="Lilt - Local status test", EnginePath=path,Volume=0 };
        await soloist.Start(settings,"offline-test-placeholder",cancel.Token);
        var login=Soloist.LoginState.Unknown;
        for (int i=0;i<8 && login==Soloist.LoginState.Unknown;i++)
        {
            await Task.Delay(450,cancel.Token);
            login=await soloist.Activate(settings.Device,cancel.Token);
        }
        Check(login==Soloist.LoginState.NeedsPairing,"Official Soloist loopback status detects isolated unpaired session");
    }
    static async Task<string> Official(LocalStore store)
    {
        var installer=new SoloistInstaller(store);
        var build=await installer.Download(null,default);
        Check(File.Exists(build.Path) && File.Exists(Path.Combine(Path.GetDirectoryName(build.Path)!,"THIRD_PARTY_LICENSES.txt")),"Live Spotify CDN download, verified extraction and notices");
        Check(build.Expiry>DateTimeOffset.UtcNow && (await Soloist.Inspect(build.Path,default))==build,"Published file signed and not expired");
        var mock=new ZipResponse(File.ReadAllBytes(build.Path));
        var same=await installer.Download(build,default,mock);
        Check(same==build && File.Exists(same.Path),"Identical build kept");
        string data=Directory.CreateDirectory(store.EngineData).FullName;
        File.WriteAllText(Path.Combine(data,"pair-test"),"test");
        var prior=build with {Created=build.Created.AddDays(-80)};
        var updated=await installer.Download(prior,default,new ZipResponse(File.ReadAllBytes(build.Path)));
        Check(updated.Path!=build.Path && File.Exists(build.Path) && File.Exists(updated.Path) &&
            File.Exists(Path.Combine(data,"pair-test")),"Update staged without replacing old engine or account data");
        installer.RetireOld(updated.Path);
        Check(File.Exists(updated.Path) && !File.Exists(build.Path),"Old managed build retired after activation");
        return updated.Path;
    }
    sealed class ZipResponse(byte[] exe):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            if (req.RequestUri?.AbsoluteUri!=SoloistInstaller.Url || req.Headers.Authorization!=null) throw new Exception("Unexpected download request");
            using var memory=new MemoryStream();
            using (var zip=new ZipArchive(memory,ZipArchiveMode.Create,true))
            {
                foreach (var name in new [] {"soloist.exe","THIRD_PARTY_LICENSES.txt","../no-extract.txt","other.dll"})
                {
                    using var output=zip.CreateEntry(name,CompressionLevel.NoCompression).Open();
                    output.Write(name=="soloist.exe"?exe:"test"u8.ToArray());
                }
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(memory.ToArray())});
        }
    }
    static async Task InstallerTests(LocalStore store)
    {
        var now=DateTimeOffset.UtcNow;
        var build=new Soloist.Build("sample","1",now.AddDays(-76));
        Check(SoloistInstaller.Due(null,now,now) && !SoloistInstaller.Due(build with {Created=now},default,now),"Auto-install only if missing or near expiry");
        Check(SoloistInstaller.Due(build,default,now) && !SoloistInstaller.Due(build,now.AddHours(-23),now)
          && SoloistInstaller.Due(build,now.AddDays(-1),now),"14-day update window and daily throttle");
        Check(SoloistInstaller.Due(build with {Created=now.AddDays(-91)},now,now),"Expired build bypasses throttle");
        try
        {
            await new SoloistInstaller(store).Download(null,default,new ZipResponse("invalid"u8.ToArray()));
            throw new Exception("Unsigned executable accepted");
        }
        catch (UserError ex) {Check(ex.Message.Contains("簽章"),"Unsigned executable refused before startup");}
        Check(!Directory.EnumerateFileSystemEntries(Path.Combine(store.Root,"Builds")).Any(),"Failed download cleaned, no external archive paths");
    }
    static async Task Callback()
    {
        using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        using var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        var result=OAuth.Receive(server,"valid",cts.Token);
        using var browser=new HttpClient(new HttpClientHandler { UseProxy=false });
        var address=$"http://{server.LocalEndpoint}/callback?code=sample&state=";
        try { await browser.GetAsync(address+"wrong",cts.Token); } catch (HttpRequestException) { }
        Check(!result.IsCompleted,"Reject wrong state");
        using var accepted=await browser.GetAsync(address+"valid",cts.Token);
        Check(accepted.IsSuccessStatusCode && await result=="sample","Loopback redirect");
    }
    const string Track="""{"id":"x","type":"track","name":"微光之間","duration_ms":221000,"artists":[{"name":"林沐"},{"name":"夏天"}],"album":{"name":"海岸線"}}""";
    static async Task Contracts(LocalStore local)
    {
        local.Save(new Settings { Volume=33 });
        Check(local.Load().Volume==33,"Settings round trip");
        local.Protect("test","dummy-local-grant");
        Check(local.Read("test")=="dummy-local-grant" && local.Read("other")==null &&
            !File.ReadAllText(Path.Combine(local.Root,"session.dpapi")).Contains("dummy-local-grant"),"DPAPI binding and encryption");
        var mock=new Mock();
        using var http=new HttpClient(mock);
        var auth=new OAuth(http,local,"test");
        var api=new SpotifyApi(http,auth,default,"Lilt");
        mock.Add("""{"access_token":"first","refresh_token":"new-grant","expires_in":3600}""");
        mock.Add("",401);
        mock.Add("""{"access_token":"second","expires_in":3600}""");
        mock.Add("""{"id":"a","display_name":"Ada"}""");
        Check((await api.Profile()).Name=="Ada" && mock.Calls.Count==4 && local.Read("test")=="new-grant","401 refresh, rotation and retention");
        mock.Add("""{"items":[{"id":"1","name":"own","owner":{"id":"a"},"items":{"total":2}}],"next":"https://example.invalid/token","total":2}""");
        mock.Add("""{"items":[{"id":"2","owner":{"id":"b"}}],"next":null}""");
        var lists=await api.Playlists("a");
        Check(lists.Count==2 && lists[1].Count==2 && mock.Calls.Last().Contains("offset=1"),"Pagination and ownership");
        Check(lists[0].IsLiked && OAuth.Scopes.Split(' ').Contains("user-library-read"),"Saved tracks pinned and read-only library permission");
        mock.Add("",403);
        try { await api.Songs(lists[0],default); throw new Exception("No library scope accepted"); }
        catch(LibraryAccessRequired) {Check(true,"Existing grant can request library access");}
        mock.Add("{\"items\":[{\"added_at\":\"2026-05-12T01:30:00Z\",\"track\":"+Track+"}],\"next\":\"page2\"}");
        mock.Add("{\"items\":[{\"track\":null},{\"track\":"+Track.Replace("\"x\"","\"y\"")+"}],\"next\":null}");
        var liked=await api.Songs(lists[0],default);
        Check(liked.Count==3 && liked[0].AddedAt?.Month==5 && !liked[1].Playable && liked[2].Id=="y" &&
              mock.Calls.Last().Contains("me/tracks?limit=50&offset=1"),"Liked tracks paging, timestamps and unavailable items");
        mock.Add("{\"items\":[{\"item\":null},{\"item\":"+Track+"}],\"next\":null}");
        var songs=await api.Songs(lists[1],default);
        Check(mock.Calls.Last().Contains("playlists/1/items?") && !songs[0].Playable && songs[1].Index==1 && songs[1].Artist=="林沐、夏天","Playlist items preserve original offsets");
        mock.Add("",204);
        Check(await api.State()==null,"204 idle state");
        mock.Add("""{"device":{"id":"phone","name":"Lilt","type":"Smartphone"},"is_playing":true}""");
        Check((await api.State())?.Device is {Mobile:true} phone && !phone.MatchesLocal("Lilt"),"Same-name phone remains distinct from Lilt");
        mock.Add("""{"devices":[{"id":"phone","name":"Lilt","type":"Smartphone"},{"name":"Lilt","id":"pc","is_restricted":true}]}""");
        Check(await api.ResolveLocal()==null,"No fallback to phone or restricted device");
        mock.Add("""{"devices":[{"id":"pc","name":"Lilt"},{"id":"other","name":"Lilt"}]}""");
        try { await api.ResolveLocal(); throw new Exception("Ambiguous device accepted"); }
        catch(UserError){ Check(true,"Ambiguous targets refused"); }
        mock.Add("""{"devices":[{"id":"pc","name":"Lilt","supports_volume":true},{"name":"unknown"}]}""");
        Check(await api.ResolveLocal()=="pc","Resolve local Soloist");
        int before=mock.Calls.Count;
        try { await api.Control("phone","pause"); throw new Exception("Remote control sent"); }
        catch(UserError) { Check(mock.Calls.Count==before,"Never send to an unrelated target"); }
        await ConnectContracts(mock,api);
        await LocalEvents(local);
        mock.Add("{\"device\":{\"id\":\"pc\",\"name\":\"Lilt\"},\"is_playing\":true,\"progress_ms\":1500,\"item\":"+Track+"}");
        Check(await api.State() is { Playing:true, Progress:1500, Song.Time:"3:41" },"Playback metadata");
        mock.Add("",204);
        await api.Play("pc",lists[1],songs[1].Index);
        Check(mock.Calls.Last().Contains("PUT /v1/me/player/play?device_id=pc") && mock.Calls.Last().Contains("\"position\":1"),"Play context offset");
        mock.Add("",204);
        await api.Play("pc",lists[0],0,liked);
        Check(mock.Calls.Last().Contains("\"uris\":[\"spotify:track:x\",\"spotify:track:y\"]") && !mock.Calls.Last().Contains("context_uri"),"Saved songs play without fake playlist context");
        var reverse=MainWindow.OrderedSongs([liked[0],liked[1],liked[2] with {AddedAt=liked[0].AddedAt?.AddDays(1)}],"Added",true);
        mock.Add("",204);
        await api.Play("pc",lists[1],2,reverse);
        Check(mock.Calls.Last().Contains("\"uris\":[\"spotify:track:y\",\"spotify:track:x\"]") && reverse[0].Number=="01" && reverse[0].Index==2,"Custom sort respects selection and original indexes");
        mock.Add("",204);
        await api.Play("pc",lists[0],0,reverse);
        Check(mock.Calls.Last().Contains("\"uris\":[\"spotify:track:x\"]"),"Start in middle of a sorted list");
        var sample=liked[0];
        var other=liked[2] with {Name="A",Album="A",Artist="A",Duration=100,AddedAt=sample.AddedAt?.AddDays(1)};
        foreach(var field in new[]{"Name","Artist","Album","Duration","Added"})
        {
            var first=sample with {Name="Z",Album="Z",Artist="Z"};
            Check(MainWindow.OrderedSongs([first,other],field,field=="Added")[0].Id=="y","Sort "+field);
        }
        Check(MainWindow.OrderedLists([lists[1],lists[0],new("2","A",6)],"Count",true) is [{IsLiked:true},{Count:6},_],"Keep likes pinned when sorting playlists");
        static Soloist.LoginState Login(string json) => Soloist.ReadLogin(JsonSerializer.Deserialize<JsonElement>(json),"Lilt");
        Check(Login("""{"type":"auth_state","device_name":"Lilt","logged_in":true,"is_active":false}""")==Soloist.LoginState.Inactive,"Paired idle is not a pairing failure");
        Check(Login("""{"type":"auth_state","device_name":"Lilt","logged_in":false}""")==Soloist.LoginState.NeedsPairing,"Explicit unpaired session");
        Check(Login("""{"type":"auth_state","device_name":"other","logged_in":true}""")==Soloist.LoginState.Unknown,"Unverified engine not activated");
        Check(Login("""{"type":"auth_state","device_name":"Lilt","logged_in":true}""")==Soloist.LoginState.Unknown,"Missing active flag cannot confirm playback status");
        foreach (var level in new[]{0,58,100})
        {
            mock.Add("",204);
            await api.SetVolume("pc",level);
            Check(mock.Calls.Last().StartsWith("PUT /v1/me/player/volume?device_id=pc&volume_percent="+level),"Local volume "+level);
        }
        foreach (var command in new[]{"pause","next","previous","seek","shuffle","repeat"})
        {
            mock.Add("",204);
            await api.Control("pc",command);
            Check(mock.Calls.Last().StartsWith((command is "next" or "previous" ? "POST" : "PUT")+" /v1/me/player/"+command+"?device_id=pc"),command);
        }
        mock.Add("",429);
        try { await api.State(); } catch (UserError) {}
        Check(api.RetryDelay.TotalSeconds>10,"Rate limit backoff");
    }
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]
    static extern IntPtr GetWindowLongPtr(IntPtr handle,int index);
    sealed class CoverFixture : HttpMessageHandler
    {
        public CancellationToken First;
        public int Requests;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            if (request.RequestUri?.Host!="i.scdn.co") throw new Exception("Unexpected test request");
            Requests++;
            if (request.RequestUri.AbsolutePath=="/slow")
            {
                First=ct;
                await Task.Delay(Timeout.Infinite,ct);
            }
            var image=new PngBitmapEncoder();
            image.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,
                new byte[]{50,150,60,255},4)));
            using var data=new MemoryStream();
            image.Save(data);
            return new(HttpStatusCode.OK){Content=new ByteArrayContent(data.ToArray())};
        }
    }
    static void Render(LocalStore store)
    {

        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        Check(new Settings().TransparencyPercent==0,"Default to opaque");
        var path=Path.Combine(store.Root,"settings.json");
        File.WriteAllText(path,"""{"GlassLevel":128,"DarkMode":true}""");
        Check(store.Load() is {TransparencyPercent:50,DarkMode:true},"Migrate custom opacity without changing the theme");
        File.WriteAllText(path,"""{"GlassLevel":255}""");
        Check(store.Load().TransparencyPercent==0,"Recover an unsafe legacy maximum");
        File.WriteAllText(path,"""{"GlassLevel":187,"AutoUpdate":false,"Device":"Lilt · Studio"}""");
        var covers=new CoverFixture();
        var w=new MainWindow(store,covers) { ShowInTaskbar=false };
        var hwnd=new WindowInteropHelper(w).EnsureHandle();
        Check(w.AllowsTransparency && (GetWindowLongPtr(hwnd,-20).ToInt64() & 0x80000)!=0,"Per-pixel layered window");
        Check(HwndSource.FromHwnd(hwnd)!.CompositionTarget.BackgroundColor.A==0,"Transparent composition surface");
        var panel=w.CanvasRoot;
        if (w.Glass.IsEnabled && !SystemParameters.HighContrast)
        {
            Check(w.Glass.Value==0 && w.GlassLabel.Text=="0%" && ((SolidColorBrush)panel.Background).Color.A==255,"Old 187 becomes opaque 0%");
            Check(w.GlassLight.Opacity>0 && !w.GlassLight.IsHitTestVisible &&
                ((SolidColorBrush)w.SongPane.Background).Color.A<255,"Glass light shows through the panes without intercepting input");
            Check(w.GlassLight.Background is ImageBrush { IsFrozen:true,ImageSource:BitmapSource } &&
                w.SongPane.Effect==null && w.ControlPane.Effect==null,"Frost is cached separately from list and playback content");
            Check(w.Glass.Minimum==0 && w.Glass.Maximum==100 && w.Glass.TickFrequency==1,"0 to 100 percent in whole steps");
            w.Glass.Value=100;
            Check(w.GlassLabel.Text=="100%" && ((SolidColorBrush)panel.Background).Color.A==0 && ((SolidColorBrush)w.InputSurface.Background).Color.A>0 && ((SolidColorBrush)w.SongPane.Background).Color.A>=170,"Clear tint keeps input layer and visible panels");
            Check(((SolidColorBrush)w.TitleTint.Background).Color.A==255,"Title bar remains opaque");
            Check(w.GlassLight.Opacity==0,"The backdrop light clears at maximum transparency");
            w.Glass.Value=50;
            Check(w.GlassLabel.Text=="50%" && ((SolidColorBrush)panel.Background).Color.A==128,"50% midpoint");
            w.Hex.Text="abc123";
            Check(((SolidColorBrush)panel.Background).Color.ToString()=="#80ABC123","Custom RGB tint");
            w.Hex.Text="invalid";
            Check(((SolidColorBrush)panel.Background).Color.ToString()=="#80ABC123","Reject invalid color");
            w.Hex.Text="#EFFAF9";
        }
        void Save(string name,int x,int y,double scale=1, string? wallpaper=null)
        {
            panel.Measure(new Size(x,y));
            panel.Arrange(new Rect(0,0,x,y));
            panel.UpdateLayout();
            w.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            Thread.Sleep(240);
            w.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            if (name is "Setup" or "Appearance" or "Player" or "AppearanceDark") Typography(panel,name);
            if (name is "Player" or "Compact" or "PlayerDark" or "Dark100" or "Mobile")
            {
                var panes=new[]{w.LibraryTint,w.SongPane,w.ControlPane};
                var tint=((SolidColorBrush)w.TitleTint.Background).Color;
                var face=((SolidColorBrush)w.SongPane.Background).Color;
                Check(panes.All(b=>b.Background==w.SongPane.Background && b.CornerRadius==new CornerRadius(8) &&
                    b.BorderThickness==default) && (face.R,face.G,face.B)==(tint.R,tint.G,tint.B),name+" shared rounded surfaces");
                var left=w.LibraryTint.TranslatePoint(default,panel);
                var right=w.SongPane.TranslatePoint(default,panel);
                var bottom=w.ControlPane.TranslatePoint(default,panel);
                Check(Math.Abs(right.X-left.X-w.LibraryTint.ActualWidth-10)<1 &&
                    Math.Abs(bottom.Y-right.Y-w.SongPane.ActualHeight-10)<1 &&
                    left.Y==right.Y && left.X==bottom.X,name+" aligned pane gutters");
            }
            var bmp=new RenderTargetBitmap((int)(x*scale),(int)(y*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            // High-frequency lines behind the WPF surface expose blur or unintended opacity.
            var surface=new DrawingVisual();
            using (var ctx=surface.RenderOpen())
            {
                bool dark=w.Night.IsChecked==true;
                ctx.DrawRectangle(new LinearGradientBrush(dark ? Color.FromRgb(15,42,53) : Color.FromRgb(189,221,223),
                    dark ? Color.FromRgb(64,46,83) : Color.FromRgb(238,232,211),28),null,new Rect(0,0,x,y));
                var pen=new Pen(new SolidColorBrush(Color.FromArgb(48,100,170,180)),1);
                for(int i=0;i<x+y;i+=48) ctx.DrawLine(pen,new Point(i,0),new Point(i-y,y));
            }
            if (wallpaper!=null)
            {
                using var ctx=surface.RenderOpen();
                var photo=new BitmapImage(new Uri(wallpaper));
                ctx.DrawRectangle(new ImageBrush(photo) {Stretch=Stretch.UniformToFill},null,new Rect(0,0,x,y));
            }
            bmp.Render(surface);
            bmp.Render(panel);
            using var output=File.Create(name+".png");
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            png.Save(output);
            Check(output.Length>6000,name+" layout");
        }
        w.PairName.Text="Lilt · Studio";
        w.EngineFile.Text="已就緒　·　2.1.1.22";
        w.Glass.Value=w.Glass.Maximum;
        Save("MaxTransparency",1120,740);
        w.ResetLook.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(w.Glass.Value==0 && w.GlassLabel.Text=="0%","Reset returns to opaque");
        Save("Setup",1120,740);
        Save("SetupCompact",910,620);
        w.EngineOptions.IsExpanded=true;
        w.Retry.Visibility=Visibility.Visible;
        w.SetupStatus.Text="無法連線至 Spotify，請確認網路。";
        Save("Expanded",910,620);
        w.EngineOptions.IsExpanded=false;
        w.Retry.Visibility=Visibility.Collapsed;
        w.SetupStatus.Text="";
        string photo=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Web","Wallpaper","ThemeA","img20.jpg");
        if (File.Exists(photo))
        {
            w.Glass.Value=100;
            Save("SetupPhoto",1120,740,1,photo);
            w.Glass.Value=0;
        }
        void SwitchTheme()
        {
            w.Night.IsChecked=!w.Night.IsChecked;
            w.Night.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        SwitchTheme();
        Check(((SolidColorBrush)w.Foreground).Color.R>220 && w.Hex.Text==Settings.Charcoal,"Dark theme and independent default tint");
        Save("SetupDark",1120,740);
        SwitchTheme();
        w.ShowPlayer();
        w.Account.Text="Lin";
        w.Library.ItemsSource=new [] {Playlist.Liked(),new Playlist("1","午後的唱片行",8),new Playlist("2","城市散步",20),new Playlist("3","專注時刻",12),new Playlist("4","日落之前",9)};
        w.Library.SelectedIndex=1;
        w.ListName.Text="午後的唱片行";
        var songs=new[]{"微光之間","藍色公路","Summer Letters","巷口的咖啡館","到海邊去","夜色裡的風","北方車站","漫長的旅途，這是一個特別長的歌曲名稱用來測試歌曲截斷"}.Select((t,i)=>
            new Song(i,"sample"+i,t,new[]{"林沐","季晴","Dayline","葉星宇"}[i%4],new[]{"海岸線","藍色公路","July","晴天午後"}[i%4],221000-i*3500,"",true,i==2,"track")).ToList();
        w.Display(songs);
        w.Songs.SelectedIndex=0;
        w.PreviewSong(songs[1] with {Image="https://i.scdn.co/slow"},null);
        Check(w.TrackName.Text==songs[1].Name && covers.First.CanBeCanceled,"Start fetching cover before device lookup");
        w.PreviewSong(songs[0] with {Image="https://i.scdn.co/new"},new Device("d","Lilt · Studio",true,false,58,true));
        w.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        Check(covers.First.IsCancellationRequested && w.Art.Source!=null && w.TrackName.Text==songs[0].Name &&
            w.Play.IsEnabled && w.Next.IsEnabled && w.Seek.IsEnabled && w.PlayGlyph.Data==w.FindResource("PauseSymbol"),
            "Replace slow cover and enable transport before any Web API response");
        w.PreviewSong(songs[1] with {Image="https://i.scdn.co/second"},null);
        w.PreviewSong(songs[0] with {Image="https://i.scdn.co/new"},null);
        Check(covers.Requests==3 && w.Art.Source!=null,"Returning to a recent cover needs no second network request");
        w.Apply(new(new Device("d","Lilt · Studio",true,false,58,true),songs[0],true,65000,true,"off",default));
        Save("Player",1120,740);
        var originalHover=((SolidColorBrush)w.FindResource("RowHover")).Color;
        var originalSelected=((SolidColorBrush)w.FindResource("RowSelected")).Color;
        Check(originalHover!=originalSelected,"Selected and hovered rows have different tones");
        w.Hex.Text="#C7ACE8";
        Check(((SolidColorBrush)w.FindResource("RowHover")).Color!=originalHover &&
            ((SolidColorBrush)w.FindResource("RowSelected")).Color!=originalSelected,"Custom tint updates playlist and track highlights");
        Save("Lavender",1120,740);
        w.Hex.Text="#EFFAF9";
        static bool Wheel(UIElement element,int delta)
        {
            var e=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){RoutedEvent=Mouse.PreviewMouseWheelEvent};
            element.RaiseEvent(e);
            return e.Handled;
        }
        Check(Wheel(w.Volume,120) && w.Volume.Value==63 && w.Loudness.Text=="63%","Wheel over slider raises volume by five");
        Check(Wheel(w.Loudness,-240) && w.Volume.Value==53,"Wheel over percentage handles multiple notches");
        Check(Wheel(w.Mute,60) && w.Volume.Value==53 && Wheel(w.Mute,60) && w.Volume.Value==58,"Precision wheel over speaker");
        Check(!Wheel(w.Songs,120) && w.Volume.Value==58,"Scrolling songs leaves volume alone");
        Wheel(w.Volume,2400);
        Check(w.Volume.Value==100,"Wheel upper bound");
        Wheel(w.Volume,-2400);
        Check(w.Volume.Value==0 && (string)w.Mute.ToolTip=="取消靜音","Wheel lower bound and mute indicator");
        w.Volume.Value=58;
        Check(w.PlayGlyph.Data==w.FindResource("PauseSymbol") && w.RepeatOne.Visibility==Visibility.Collapsed,
            "Playing shows solid pause with normal repeat");
        Check(w.FindName("Now") is System.Windows.Controls.Border {Tag:null,Focusable:false} &&
              (string?)w.SpotifyLink.Tag==songs[0].Link && !w.Now.ToolTip.ToString()!.Contains('↗'),"Cover and metadata are display only");
        void MuteClick() => w.Mute.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        MuteClick();
        Check(w.Volume.Value==0 && w.Loudness.Text=="0%" && (string)w.Mute.ToolTip=="取消靜音" &&
              (string)w.Mute.Content=="\uE74F","Mute reflects zero volume");
        Save("Muted",1120,740);
        MuteClick();
        Check(w.Volume.Value==58 && w.Loudness.Text=="58%" && (string)w.Mute.ToolTip=="靜音","Unmute restores 58%");
        w.Volume.Value=23;
        MuteClick();
        MuteClick();
        Check(w.Volume.Value==23,"Mute remembers a pending slider level");
        w.Apply(new(new Device("d","Lilt · Studio",true,false,0,true),songs[0],true,65000,true,"off",default));
        Check((string)w.Mute.ToolTip=="取消靜音","External zero synchronizes the icon");
        MuteClick();
        Check(w.Volume.Value==23,"Restore after synced zero");
        w.Apply(new(new Device("d","Lilt · Studio",true,false,58,true),songs[0],true,65000,true,"off",default));
        w.Library.SelectedIndex=0;
        w.ListName.Text="已按讚的歌曲";
        w.Display(songs);
        w.ChangeOrder(false,"Duration",false);
        Check(w.Songs.Items[0] is Song { Index:7 } && w.SortLabel.Text=="時長 ↑","WPF sorted view");
        Save("LikedSongs",1120,740);
        w.ChangeOrder(false,"Added",true);
        w.Library.SelectedIndex=1;
        w.ListName.Text="午後的唱片行";
        w.Display(songs);
        w.Songs.SelectedIndex=0;
        w.Gear.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(w.Appearance.Visibility==Visibility.Visible,"Open appearance from gear");
        w.ColorMode.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        ((System.Windows.Controls.Button)w.Swatches.Children[2]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(w.Hex.Text=="#DDF5FF","Preset color");
        Check(w.Hex.Visibility==Visibility.Collapsed && w.ColorPreview.Visibility==Visibility.Visible &&
            ((SolidColorBrush)w.ColorSample.Background).Color.ToString()=="#FFDDF5FF","Preset shown as color, not a hex string");
        Save("Appearance",1120,740);
        SwitchFrames(w.Orbit);
        SwitchTheme();
        w.Hex.Text="#0D2132";
        Save("AppearanceDark",1120,740);
        SwitchTheme();
        Check(w.Hex.Text=="#DDF5FF","Light tint restored after switching");
        w.Glass.Value=52;
        w.Gear.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(store.Load() is {TransparencyPercent:52,BackgroundColor:"#DDF5FF"} && !File.ReadAllText(path).Contains("GlassLevel"),"Percentage persists without legacy field");
        w.Hex.Text="#EFFAF9";
        w.Glass.Value=0;
        Save("Compact",910,620);
        w.Songs.ScrollIntoView(songs.Last());
        Save("LongTitle",910,620);
        SwitchTheme();
        Check(w.Hex.Text=="#0D2132","Custom dark tint restored");
        w.Songs.ScrollIntoView(songs.First());
        Save("PlayerDark",1120,740);
        w.Glass.Value=50;
        Save("Dark50",1120,740);
        w.Glass.Value=100;
        Save("Dark100",1120,740);
        if (File.Exists(photo)) Save("PlayerPhoto",1120,740,1,photo);
        w.Glass.Value=0;
        Save("Scale125",1120,740,1.25);
        Save("Scale150",1120,740,1.5);
        Save("Scale200",1120,740,2);
        Check((string?)w.Songs.Tag==songs[0].Id,"Playing row follows track id");
        w.Apply(new(new Device("d","Lilt · Studio",true,false,58,true),songs[0],false,65000,true,"track",default));
        Check(w.ShuffleGlyph.Visibility==Visibility.Visible && w.RepeatOne.Visibility==Visibility.Collapsed,
            "External mixed modes show one unambiguous shuffle icon");
        w.Apply(new(new Device("d","Lilt · Studio",true,false,58,true),songs[0],false,65000,false,"track",default));
        Check(w.PlayGlyph.Data==w.FindResource("PlaySymbol") && w.RepeatOne.Visibility==Visibility.Visible,
            "Paused shows solid play and single-track symbol");
        Save("PausedDark",1120,740);
        Check(w.Songs.Tag==null,"Paused row clears playing marker");
        Check(w.ReturnLocal.Visibility==Visibility.Collapsed && w.DeviceName.Text=="Lilt（這部電腦）","Local player identified");
        var mobile=new Device("phone","我的手機",true,false,0,false,"Smartphone");
        w.Apply(new(mobile,songs[0],true,67000,false,"off",default));
        Check(w.ReturnLocal.Visibility==Visibility.Visible && !w.Mute.IsEnabled && w.Play.IsEnabled,"Phone handoff button available even without volume API");
        Save("Mobile",910,620);
        var previous=w.Volume.Value;
        Check(!Wheel(w.Loudness,120) && w.Volume.Value==previous,"Wheel respects unsupported mobile volume");
        w.Apply(new(mobile with { SupportsVolume=true,Volume=17 },songs[0],true,67000,false,"context",default));
        Check(Wheel(w.Volume,120) && w.Volume.Value==22 && Wheel(w.Volume,-120) && w.Volume.Value==17,"Supported remote volume wheel");
        MuteClick();
        MuteClick();
        Check(w.Volume.Value==17 && w.LoopGlyph.Visibility==Visibility.Visible,"Remote mute and loop icon");
        w.Apply(new(new Device("d","Lilt · Studio",true,false,0,true),songs[0],true,67000,false,"off",default));
        MuteClick();
        Check(w.Volume.Value==58 && w.OrderedGlyph.Visibility==Visibility.Visible,"Switching back restores local volume independently");
        w.Apply(new(new Device("none","受限制裝置",true,true,0,false),null,false,0,false,"off",default));
        Check(!w.Mute.IsEnabled && !w.Volume.IsEnabled && !w.Play.IsEnabled && !w.Seek.IsEnabled,"Restricted controls");
        w.Apply(null);
        Check(w.Volume.IsEnabled && w.Mute.IsEnabled && (string)w.SpotifyLink.Tag=="https://open.spotify.com/","Idle clears now-playing link and enables local volume");
        w.Volume.Value=27;
        MuteClick();
        Check(w.Volume.Value==0 && w.Loudness.Text=="0%","Idle mute before playback");
        MuteClick();
        w.Apply(null);
        Check(w.Volume.Value==27 && w.Loudness.Text=="27%","Idle volume survives empty playback refresh");
        Save("Ready",910,620);
        w.Display([]);
        Check(w.Empty.IsVisible==false && w.Empty.Visibility==Visibility.Visible && !w.StartList.IsEnabled,"Empty list");
        w.Close();
        Check(store.Load().DarkMode && store.Load().DarkBackgroundColor=="#0D2132","Dark mode persisted");
        app.Shutdown();
    }
    sealed class Mock : HttpMessageHandler
    {
        readonly Queue<HttpResponseMessage> queue=[];
        public List<string> Calls=[];
        public void Add(string body,int code=200) => queue.Enqueue(new HttpResponseMessage((HttpStatusCode)code) { Content=new StringContent(body) });
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken ct)
        {
            if (r.RequestUri!.Host is not ("api.spotify.com" or "accounts.spotify.com")) throw new Exception("Unexpected host");
            if (r.RequestUri.Host=="api.spotify.com" && r.Headers.Authorization?.Scheme!="Bearer") throw new Exception("Missing bearer");
            Calls.Add(r.Method+" "+r.RequestUri.PathAndQuery+" "+(r.Content==null ? "" : await r.Content.ReadAsStringAsync(ct)));
            return queue.Dequeue();
        }
    }
}
