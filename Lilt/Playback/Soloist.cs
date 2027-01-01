using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Lilt;

internal sealed class Soloist(LocalStore store) : IDisposable
{
    Process? engine;
    public event Action<string>? Stopped;
    public DateTime? Expires { get; private set; }
    public string Version { get; private set; } = "";
    public bool Running => engine is { HasExited:false };
    internal int ProcessId => engine?.Id ?? 0;

    internal static ProcessStartInfo Command(string path, params string[] args)
    {
        var info = new ProcessStartInfo(path) {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true,
            WorkingDirectory=Path.GetDirectoryName(path)!
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return info;
    }

    static async Task<string> Run(ProcessStartInfo info, string? input, CancellationToken ct)
    {
        info.RedirectStandardInput = input != null;
        if (input != null) info.StandardInputEncoding = new UTF8Encoding(false);
        using var p = Process.Start(info) ?? throw new UserError("無法啟動 Soloist。");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            var output = p.StandardOutput.ReadToEndAsync(limit.Token);
            var errors = p.StandardError.ReadToEndAsync(limit.Token);
            if (input != null)
            {
                await p.StandardInput.WriteLineAsync(input.AsMemory(),limit.Token);
                p.StandardInput.Close();
            }
            await p.WaitForExitAsync(limit.Token);
            if (p.ExitCode != 0) throw new UserError(ExitReason(p.ExitCode));
            return await output + await errors;
        }
        finally { if (!p.HasExited) p.Kill(); }
    }

    internal static string ExitReason(int code) => code == 10
        ? "Soloist 已到期。請從 Spotify 官網下載新版，再到設定選取。"
        : $"Soloist 已停止（{code}）。請檢查金鑰、網路及音訊輸出，再到設定重啟。";

    internal record Build(string Path, string Version, DateTimeOffset Created)
    {
        internal DateTimeOffset Expiry => Created.AddDays(90);
    }

    internal static async Task<Build> Inspect(string path,CancellationToken ct)
    {
        if (!Path.IsPathFullyQualified(path) || new Uri(path).IsUnc || !File.Exists(path) ||
            !Path.GetFileName(path).Equals("soloist.exe",StringComparison.OrdinalIgnoreCase))
            throw new UserError("請先解壓縮官方 Windows 版本，再選取本機 soloist.exe。");
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!await Task.Run(() => Publisher.IsSpotify(path),ct))
            throw new UserError("無法驗證 Spotify AB 的數位簽章。請重新下載官方 Soloist。");
        string version = await Run(Command(path,"--version"),null,ct);
        var match = Regex.Match(version,@"soloist ([\d.]+) build (\d+).*windows/x86_64", RegexOptions.IgnoreCase);
        if (!match.Success) throw new UserError("請確認選取的是官方 Windows x64 版 Soloist。");
        return new(path,match.Groups[1].Value,DateTimeOffset.FromUnixTimeSeconds(long.Parse(match.Groups[2].Value)));
    }

    public async Task Start(Settings options, string key, CancellationToken ct)
    {
        var path = options.EnginePath;
        if (!File.Exists(path)) throw new UserError("請開啟自動下載，或手動選取官方 soloist.exe。");
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var build=await Inspect(path,ct);
        Version=build.Version;
        Expires=build.Expiry.LocalDateTime;
        if (Expires <= DateTime.Now) throw new UserError(ExitReason(10));
        ct.ThrowIfCancellationRequested();
        Dispose();
        var data = Path.Combine(store.EngineData,"data");
        var cache = Path.Combine(store.EngineData,"cache");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(cache);
        if (key.Length > 0)
        {
            if (key.Any(char.IsWhiteSpace)) throw new UserError("金鑰中含空白或換行，請重新貼上。");
            await Run(Command(path,"setup-api-key","--data-dir",data),key,ct);
        }
        ct.ThrowIfCancellationRequested();
        var start = Command(path,"--data-dir",data,"--cache-dir",cache,"--cache-size","128",
            "--device-name",options.Device,"--initial-volume",Math.Clamp(options.Volume,0,100).ToString(),
            "--ws","127.0.0.1:0");
        var p = Process.Start(start) ?? throw new UserError("Soloist 啟動失敗。");
        engine = p;
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        _ = Watch(p);
        // Keep the existing engine-exit check, but return as soon as the control endpoint is ready.
        for (int i=0;i<9 && !p.HasExited;i++)
        {
            await Task.Delay(50,ct);
            if (File.Exists(Path.Combine(data,"ws.port")) && File.Exists(Path.Combine(data,"ws.addr"))) break;
        }
        if (engine != p || p.HasExited) throw new UserError("Soloist 啟動失敗，請重新設定個人金鑰並檢查音訊裝置。");
    }

    internal enum LoginState { Unknown, NeedsPairing, Inactive, Active }
    internal readonly record struct Snapshot(LoginState Login,string Status="",bool HasItem=false,bool CanPlay=false)
    {
        public string? TrackId { get; init; }
        public int PositionMs { get; init; }
        public Song? Track { get; init; }
        public bool Empty => Login is LoginState.Active or LoginState.Inactive &&
            Status is "idle" or "paused" && !HasItem;
    }
    internal static Snapshot ReadSnapshot(LoginState login,JsonElement state)
    {
        if (state.Text("type")!="playback_state" || login is not (LoginState.Active or LoginState.Inactive)
            || state.Field("is_active").ValueKind!=(login==LoginState.Active ? JsonValueKind.True : JsonValueKind.False))
            return new(login);
        var item=state.Field("item");
        var uri=item.Text("uri");
        var id=uri.StartsWith("spotify:track:",StringComparison.Ordinal) ? uri["spotify:track:".Length..] : null;
        var info=item.Field("decorations");
        var title=info.Field("identity").Text("name");
        static string Name(JsonElement v)=>v.Field("entity").Field("decorations").Field("identity").Text("name");
        var cover=info.Field("visual_identity").Field("cover").Rows();
        var image=cover.FirstOrDefault(c=>c.Text("size")=="small").Text("url",cover.FirstOrDefault().Text("url"));
        return new(login,state.Text("status"),uri!="" || item.Text("entity_type")!="",
            state.Field("available_actions").Field("play").ValueKind==JsonValueKind.Object)
        {
            TrackId=id,
            Track=id!=null && title!="" ? new Song(0,id,title,
                string.Join("、",info.Field("creators").Rows().Select(Name).Where(n=>n!="")),Name(info.Field("parent")),
                info.Field("playback").Num("duration_ms"),image,true,
                info.Field("playback").Field("content_ratings").Rows().Any(c=>c.ToString()=="explicit"),"track") : null,
            PositionMs=state.Field("position").Num("position_ms")
        };
    }

    // Login and the initial playback snapshot are sent automatically. Do not send a control command.
    public async Task<Snapshot> InspectPlayback(string name,CancellationToken ct)
    {
        Snapshot snapshot=default;
        var login=await Request(name,"",0,ct,value=>snapshot=value);
        return snapshot.Login==LoginState.Unknown ? new(login) : snapshot;
    }
    internal static LoginState ReadLogin(JsonElement reply,string name)
    {
        if (reply.Text("type")!="auth_state" || reply.Text("device_name")!=name) return LoginState.Unknown;
        if (reply.Field("logged_in").ValueKind==JsonValueKind.False) return LoginState.NeedsPairing;
        if (!reply.Yes("logged_in")) return LoginState.Unknown;
        return reply.Field("is_active").ValueKind switch {
            JsonValueKind.True => LoginState.Active,
            JsonValueKind.False => LoginState.Inactive,
            _ => LoginState.Unknown
        };
    }

    // Opening a session or adjusting volume must never activate an idle receiver.
    public Task<LoginState> Activate(string name,CancellationToken ct) => Request(name,"activate",0,ct);
    public async Task<bool> SetVolume(string name,int level,CancellationToken ct) =>
        await Request(name,"set_volume",Math.Clamp(level,0,100),ct) is LoginState.Active or LoginState.Inactive;
    public async Task<bool> TogglePlayback(string name,bool play,CancellationToken ct) =>
        await Request(name,play ? "play" : "pause",0,ct)==LoginState.Active;

    internal static bool CanSend(LoginState login,string command) => command switch
    {
        "activate" => login==LoginState.Inactive,
        "set_volume" => login is LoginState.Active or LoginState.Inactive,
        "play" or "pause" => login==LoginState.Active,
        _ => false
    };

    async Task<bool> Connect(ClientWebSocket ws,CancellationToken token)
    {
        var dir=Path.Combine(store.EngineData,"data");
        var portText=await File.ReadAllTextAsync(Path.Combine(dir,"ws.port"),token);
        if (!ushort.TryParse(portText.Trim(),out var port) || port==0) return false;
        if ((await File.ReadAllTextAsync(Path.Combine(dir,"ws.addr"),token)).Trim()!="127.0.0.1") return false;
        ws.Options.Proxy=null;
        await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/"),token);
        return true;
    }
    static async Task<JsonElement> Receive(WebSocket ws,byte[] buffer,CancellationToken token)
    {
        int length=0;
        while (length<buffer.Length)
        {
            var part=await ws.ReceiveAsync(buffer.AsMemory(length),token);
            if (part.MessageType!=WebSocketMessageType.Text) return default;
            length+=part.Count;
            if (part.EndOfMessage) return JsonSerializer.Deserialize<JsonElement>(buffer.AsSpan(0,length));
        }
        return default;
    }

    WebSocket? live;
    public long LastUpdate { get; private set; }
    public Snapshot Latest { get; private set; }
    public event Action<Snapshot>? Changed;
    public async Task Listen(string name,CancellationToken ct)
    {
        var process=engine;
        while (Running && engine==process && !ct.IsCancellationRequested)
        {
            using var ws=new ClientWebSocket();
            try
            {
                if (!await Connect(ws,ct)) throw new IOException();
                await ReadUpdates(ws,name,ct);
            }
            catch (Exception ex) when (ex is IOException or WebSocketException or JsonException or UnauthorizedAccessException or OperationCanceledException) { }
            if (ct.IsCancellationRequested) break;
            try { await Task.Delay(1500,ct); } catch (OperationCanceledException) { break; }
        }
    }

    internal async Task ReadUpdates(WebSocket ws,string name,CancellationToken ct)
    {
        var buffer=new byte[65536];
        try
        {
            var login=ReadLogin(await Receive(ws,buffer,ct),name);
            if (login==LoginState.Unknown) throw new IOException();
            ct.ThrowIfCancellationRequested();
            live=ws;
            while (!ct.IsCancellationRequested)
            {
                var e=await Receive(ws,buffer,ct);
                if (live!=ws || ct.IsCancellationRequested) return;
                switch (e.Text("type"))
                {
                    case "": return;
                    case "auth_state":
                        login=ReadLogin(e,name);
                        Latest=new(login);
                        break;
                    case "device_changed":
                        if (e.Text("device_name")!=name) throw new IOException();
                        Latest=new(LoginState.Inactive);
                        break;
                    case "playback_state" when login is LoginState.Active or LoginState.Inactive:
                        login=e.Yes("is_active") ? LoginState.Active : LoginState.Inactive;
                        Latest=ReadSnapshot(login,e);
                        LastUpdate=Environment.TickCount64;
                        if (Latest.Login==LoginState.Active) Changed?.Invoke(Latest);
                        break;
                }
            }
        }
        finally { if (live==ws) { live=null; Latest=default; } }
    }

    // Transport commands are serialized by the window. Never replay a skip after a lost reply.
    public async Task<bool> TryTransport(string command,CancellationToken ct)
    {
        if (live is not {State:WebSocketState.Open} ws || Latest.Login!=LoginState.Active ||
            command is not ("play" or "pause" or "skip_next" or "skip_prev")) return false;
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new {type="command",command});
        await ws.SendAsync(bytes.AsMemory(),WebSocketMessageType.Text,true,ct);
        return true;
    }

    async Task<LoginState> Request(string name,string command,int level,CancellationToken ct,Action<Snapshot>? inspect=null)
    {
        if (!Running && inspect==null) throw new UserError("本機播放器已停止，請在設定中重新啟動。");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(command=="activate" ? 2400 : 650));
        try
        {
            var token=timeout.Token;
            using var ws=new ClientWebSocket();
            if (!await Connect(ws,token)) return LoginState.Unknown;
            var buffer=new byte[65536];
            var login=ReadLogin(await Receive(ws,buffer,token),name);
            if (inspect!=null)
            {
                inspect(new(login));
                if (login is LoginState.Active or LoginState.Inactive) inspect(ReadSnapshot(login,await Receive(ws,buffer,token)));
                return login;
            }
            if (!CanSend(login,command)) return login;
            var bytes=command=="set_volume"
                ? JsonSerializer.SerializeToUtf8Bytes(new { type="command",command,volume=level })
                : JsonSerializer.SerializeToUtf8Bytes(new { type="command",command });
            await ws.SendAsync(bytes.AsMemory(),WebSocketMessageType.Text,true,token);
            for(int i=0;i<12;i++)
            {
                var reply=await Receive(ws,buffer,token);
                if (reply.Text("type")=="command_result" && reply.Text("command")==command) return login;
                if (command=="activate" && ReadLogin(reply,name)==LoginState.Active) return LoginState.Active;
                if (reply.Text("type") is "" or "error") break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WebSocketException or JsonException
            || (ex is OperationCanceledException && !ct.IsCancellationRequested)) { }
        return LoginState.Unknown;
    }

    async Task Watch(Process p)
    {
        try
        {
            await p.WaitForExitAsync();
            if (engine == p)
            {
                engine = null;
                Stopped?.Invoke(ExitReason(p.ExitCode));
                p.Dispose();
            }
        }
        catch (InvalidOperationException) when (engine != p) { }
    }

    public void Dispose()
    {
        live?.Abort();
        live=null;
        Latest=default;
        var p = engine;
        engine = null;
        if (p == null) return;
        using (p)
        {
            if (!p.HasExited)
            {
                try { p.Kill(); p.WaitForExit(2000); }
                catch (InvalidOperationException) { }
            }
        }
    }
}
