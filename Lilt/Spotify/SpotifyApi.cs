using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Lilt;

internal sealed class LibraryAccessRequired : Exception;

internal sealed class SpotifyApi(HttpClient http, OAuth auth, CancellationToken session,string localName)
{
    const string Root = "https://api.spotify.com/v1/";
    DateTimeOffset retryAt;
    public TimeSpan RetryDelay => retryAt - DateTimeOffset.UtcNow;

    async Task<JsonElement> Send(string path, HttpMethod? verb=null, object? data=null, CancellationToken cancel=default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(session,cancel);
        var ct = linked.Token;
        if (RetryDelay.TotalSeconds > 0) throw LimitError();
        string? rejected = null;
        while (true)
        {
            string access = await auth.Token(ct,rejected);
            using var request = new HttpRequestMessage(verb ?? HttpMethod.Get, Root + path);
            request.Headers.Authorization = new("Bearer", access);
            if (data != null) request.Content = JsonContent.Create(data);
            using var response = await http.SendAsync(request,ct);
            bool transfer=path=="me/player" && verb==HttpMethod.Put;
            if (!transfer && response.StatusCode == HttpStatusCode.Unauthorized && rejected == null)
            {
                rejected = access;
                continue;
            }
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter;
                retryAt = retry?.Date ?? DateTimeOffset.UtcNow.Add(retry?.Delta ?? TimeSpan.FromMinutes(1));
                throw LimitError();
            }
            if (response.StatusCode==HttpStatusCode.Forbidden && path.StartsWith("me/tracks?",StringComparison.Ordinal))
                throw new LibraryAccessRequired();
            if (transfer && response.StatusCode==HttpStatusCode.Forbidden)
                throw new UserError("Spotify 拒絕這次播放轉移。請在 Spotify App 的「連接裝置」選擇播放裝置。");
            if (transfer && response.StatusCode==HttpStatusCode.NotFound)
                throw new UserError("Spotify 找不到播放裝置。請先在目標裝置開啟 Spotify，再重新選擇。");
            if (transfer && (int)response.StatusCode>=500)
                throw new HttpRequestException("Spotify transfer response unavailable",null,response.StatusCode);
            if (response.StatusCode==HttpStatusCode.NotFound && data==null && path.StartsWith("me/player/play?",StringComparison.Ordinal))
                throw new UserError(NoResume);
            if (!response.IsSuccessStatusCode) throw new UserError(response.StatusCode switch {
                HttpStatusCode.Forbidden => "Spotify 拒絕存取。請確認 Premium、歌單權限或裝置限制。",
                HttpStatusCode.Unauthorized => "授權已失效，請在設定中重新登入。",
                HttpStatusCode.NotFound => "找不到歌單或播放裝置，請重新整理並確認 Connect 已配對。",
                _ => $"Spotify 回應錯誤（{(int)response.StatusCode}），請稍後再試。"
            });
            if (response.StatusCode == HttpStatusCode.NoContent || verb != null) return default;
            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            return bytes.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(bytes);
        }
    }
    UserError LimitError() => new($"Spotify 暫時限制請求，請在 {Math.Max(1,Math.Ceiling(RetryDelay.TotalSeconds))} 秒後再試。");

    public async Task<(string Id,string Name)> Profile()
    {
        var me = await Send("me");
        return (me.Text("id"),me.Text("display_name","我的帳號"));
    }

    // Only construct requests to the fixed API origin, never forward credentials to a pagination URL.
    async IAsyncEnumerable<JsonElement> Pages(string path, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct=default)
    {
        int offset = 0;
        while (true)
        {
            var page = await Send($"{path}?limit=50&offset={offset}",cancel:ct);
            int previous = offset;
            foreach (var entry in page.Field("items").Rows())
            {
                ct.ThrowIfCancellationRequested();
                offset++;
                yield return entry;
            }
            if (previous == offset || page.Text("next") == "" || offset >= page.Num("total",int.MaxValue)) break;
        }
    }

    public async Task<List<Playlist>> Playlists(string owner)
    {
        List<Playlist> list = [Playlist.Liked()];
        await foreach (var p in Pages("me/playlists"))
            if (owner != "" && p.Field("owner").Text("id") == owner && p.Text("id") != "")
                list.Add(new(p.Text("id"), p.Text("name"), p.Field("items").Num("total",-1)));
        return list;
    }
    public async Task<List<Song>> Songs(Playlist playlist, CancellationToken ct)
    {
        List<Song> result = [];
        string path=playlist.IsLiked ? "me/tracks" : $"playlists/{Uri.EscapeDataString(playlist.Id)}/items";
        await foreach (var entry in Pages(path,ct))
        {
            var song=Song.Parse(entry.Field(playlist.IsLiked ? "track" : "item"),result.Count);
            result.Add(song with { AddedAt=DateTimeOffset.TryParse(entry.Text("added_at"),out var date) ? date : null });
        }
        return result;
    }
    string? targetId;
    long stateRequest;
    List<Device>? lastDevices;
    Device? recentReceiver;
    long listedAt;
    Task<List<Device>>? listing;

    public async Task<List<Device>> Devices()
    {
        if (listing!=null) return await listing;
        try
        {
            listing=FetchDevices();
            return await listing;
        }
        finally { listing=null; }
    }
    async Task<List<Device>> FetchDevices()
    {
        var rows=(await Send("me/player/devices")).Field("devices").Rows().Select(Device.Parse).ToList();
        // A transfer invalidates active flags, but an authenticated local event can arrive
        // before the replacement device list. Keep only an unambiguous receiver identity.
        var matches=rows.Where(d=>d.MatchesLocal(localName)).Take(2).ToArray();
        recentReceiver=matches is [{ Restricted:false } receiver] ? receiver : null;
        listedAt=Environment.TickCount64;
        return lastDevices=rows;
    }
    public async Task WarmDevices()
    {
        try { await Devices(); }
        catch (Exception ex) when (ex is HttpRequestException or UserError or OperationCanceledException or JsonException) { }
    }
    List<Device>? RecentDevices => Environment.TickCount64-listedAt<12000 ? lastDevices : null;
    internal Device? PreviewDevice(string id) => RecentDevices?.FirstOrDefault(d=>d.Id==id && !d.Restricted);
    internal PlaybackState? ReconcileLocal(PlaybackState? web,PlaybackState? preview,Soloist.Snapshot local,Song? song)
    {
        if (local.Login!=Soloist.LoginState.Active || local.Status is not ("playing" or "paused") ||
            song==null || song.Id!=local.TrackId || web?.Device.Restricted==true ||
            (web!=null && !web.Device.MatchesLocal(localName))) return web;
        var d=web?.Device ?? preview?.Device ?? (Environment.TickCount64-listedAt<12000 ? recentReceiver : null);
        if (d==null || d.Restricted || !d.MatchesLocal(localName)) return web;
        targetId=d.Id;
        var basis=web?.Song?.Id==song.Id ? web : preview?.Song?.Id==song.Id ? preview : Idle(d);
        return basis with {Device=d with {Active=true},Song=song,Playing=local.Status=="playing",
            Progress=local.PositionMs,Disallows=basis.Playing==(local.Status=="playing") ? basis.Disallows : default};
    }

    Device? LocalDevice(List<Device> devices)
    {
        var matches=devices.Where(d=>d.MatchesLocal(localName)).ToList();
        if (matches.Count>1) throw new UserError("找到多個同名裝置，無法確認本機播放器。");
        return matches.SingleOrDefault();
    }
    public async Task<string?> ResolveLocal()
    {
        stateRequest++;
        var local=LocalDevice(await Devices());
        return targetId=local is {Restricted:false} ? local.Id : null;
    }
    public async Task<PlaybackState?> State(bool includeIdle=false)
    {
        var version=++stateRequest;
        var playback=PlaybackState.Parse(await Send("me/player"));
        if (version==stateRequest && playback!=null && RecentDevices is { } listed &&
            !listed.Any(d=>d.Active && d.Id==playback.Device.Id)) lastDevices=null;
        if (includeIdle && playback==null)
        {
            // A paused receiver can remain active even when Spotify omits the track.
            var devices=RecentDevices ?? await Devices();
            if (devices.FirstOrDefault(d=>d.Active) is { } idle) playback=Idle(idle);
        }
        if (version==stateRequest)
        {
            targetId=playback?.Device is {Restricted:false} d ? d.Id : null;
        }
        return playback;
    }
    static PlaybackState Idle(Device d) => new(d,null,false,0,false,"off",default);

    public async Task<string> LocalForSong(Func<Task<string>> activateLocal)
    {
        var local=LocalDevice(RecentDevices ?? await Devices());
        if (local==null) return await activateLocal();
        if (local.Restricted) throw new UserError("Spotify 目前不允許控制本機播放器。");
        stateRequest++;
        return targetId=local.Id;
    }

    // On an explicit device choice, let the transfer endpoint decide. The action flags
    // in a playback snapshot can outlive the state that produced them.
    public async Task<PlaybackState> Transfer(Device? selected,Func<Task<string>> activateLocal)
    {
        var source=await State();
        if (source?.Device.Restricted==true) throw new UserError("目前的播放裝置限制控制。");
        bool wasPlaying=source?.Playing==true;
        var devices=await Devices();
        Device? target;
        if (selected==null) target=LocalDevice(devices);
        else
        {
            target=devices.FirstOrDefault(d=>d.Id==selected.Id && d.Name==selected.Name && d.Type==selected.Type);
            if (target==null || selected.Restricted) throw new UserError("這個裝置已無法使用，請重新選擇。");
        }
        if (target?.Restricted==true) throw new UserError("Spotify 目前不允許控制這個裝置。");
        if (source!=null && devices.FirstOrDefault(d=>d.Active) is { } active &&
            active.Id!=source.Device.Id && active.Id!=target?.Id)
            throw new UserError("播放裝置已變更，請重新選擇。");
        // A paired, dormant Soloist may be missing from the Web API device list.
        string id=target?.Id ?? await activateLocal();
        if (string.IsNullOrWhiteSpace(id)) throw new UserError("找不到播放裝置，請重新選擇。");
        if (source?.Device.Id==id && source.Device.Active) return source;
        if (target is {Active:false}) await RequestTransfer(id,wasPlaying);
        return await ConfirmTransfer(id,wasPlaying,source?.Device.Id);
    }

    // A 5xx or lost response can arrive after Connect has applied the change.
    // Never replay the PUT. Read the resulting active ID before reporting a failure.
    async Task RequestTransfer(string id,bool play)
    {
        lastDevices=null;
        try
        {
            await Send("me/player",HttpMethod.Put,new { device_ids=new[]{id},play });
        }
        catch (HttpRequestException) { }
        catch (OperationCanceledException) when (!session.IsCancellationRequested) { }
    }

    async Task<PlaybackState> ConfirmTransfer(string id,bool wasPlaying,string? sourceId)
    {
        PlaybackState? confirmed=null;
        foreach (int delay in new[]{120,320,680,1200,1900})
        {
            await Task.Delay(delay,session);
            PlaybackState? playback;
            try { playback=await State(); }
            catch (HttpRequestException) when (delay<1900) { continue; }
            if (playback?.Device is {Active:true} active && active.Id==id)
            {
                // Connect can report a transient pause immediately after a successful transfer.
                if (playback.Playing || (!wasPlaying && confirmed!=null)) return playback;
                confirmed=playback;
                continue;
            }
            if (playback!=null && playback.Device.Id!=id)
            {
                if (sourceId!=null && playback.Device.Id!=sourceId)
                    throw new UserError("播放裝置已變更，請重新選擇。");
                if (playback.Device.Restricted) throw new UserError("目前的播放裝置限制控制。");
                // Confirmation only observes. A late activation could take playback back
                // after the listener has already chosen a different receiver.
            }
            confirmed=null;
            if (playback==null && !wasPlaying && (await Devices()).FirstOrDefault(d=>d.Id==id && d.Active) is { } idle)
            {
                targetId=idle.Restricted ? null : id;
                return Idle(idle);
            }
        }
        return confirmed ?? throw new UserError("Spotify 尚未確認切換，請稍後查看播放裝置。");
    }

    string Target(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || targetId!=id) throw new UserError("播放裝置已變更，請稍後再試。");
        return "?device_id="+Uri.EscapeDataString(id);
    }
    const string NoResume="Spotify 找不到可續播的歌曲或裝置。";
    internal record Selection(Playlist List,List<Song> Rows)
    {
        public Song First => Rows.FirstOrDefault(s=>s.Playable && s.Id!="") ??
            throw new UserError("目前歌單沒有可播放的歌曲。");
    }
    public async Task Resume(Func<Task<string>> activateLocal,Func<Task<Soloist.Snapshot>> inspect,
        Func<Task<Selection>> getSelection,Func<Task<bool>>? resumeLocal=null)
    {
        var fresh=await State();
        if (fresh?.Playing==true) return;
        var device=fresh?.Device;
        List<Device> devices=[];
        if (device==null)
        {
            devices=await Devices();
            device=devices.FirstOrDefault(d=>d.Active);
        }
        if (device?.Restricted==true) throw new UserError("目前的裝置無法控制，請先選擇播放裝置。");
        bool blocked=fresh?.Disallows.Yes("resuming")==true;
        var local=device==null ? LocalDevice(devices) : null;
        if (local?.Restricted==true) throw new UserError("Spotify 目前不允許控制本機播放器。");
        string id=device?.Id ?? local?.Id ?? await activateLocal();
        targetId=id;
        if (fresh?.Song!=null || (device!=null && !device.MatchesLocal(localName)))
        {
            if (blocked) throw new UserError("Spotify 目前不允許續播。");
            await Play(id);
            return;
        }

        if (local!=null) await RequestTransfer(id,true);
        else if (!blocked)
        {
            try { await Play(id); }
            catch (UserError ex) when (ex.Message==NoResume) { /* verify an empty player below */ }
        }
        // 204 acknowledges a request, not playback. Never replace a delayed or remote session.
        foreach (int delay in new[]{120,270,460})
        {
            await Task.Delay(delay,session);
            var now=await State();
            if (now?.Playing==true) return;
            if (now!=null && (now.Device.Id!=id || now.Device.Restricted || now.Disallows.Yes("interrupting_playback")))
                throw new UserError("播放裝置或權限已變更，請重新確認。");
            if (now?.Song!=null)
            {
                if (now.Disallows.Yes("resuming")) throw new UserError("Spotify 目前不允許續播。");
                await Play(id);
                return;
            }
        }
        var snapshot=await inspect();
        if (snapshot.Status is "playing" or "buffering") return;
        var selection=snapshot.Empty ? await getSelection() : null;
        if (selection!=null) snapshot=await inspect();
        if (snapshot.Status is "playing" or "buffering") return;
        if (!snapshot.Empty && !snapshot.CanPlay)
            throw new UserError("尚未確認本機播放狀態，請稍後再試。");
        var available=await Devices();
        if (LocalDevice(available) is not { Restricted:false } here || here.Id!=id ||
            available.Any(d=>d.Active && d.Id!=id)) throw new UserError("播放裝置已變更，請重新確認。");
        var latest=await State();
        if (latest?.Playing==true) return;
        if (latest!=null && (latest.Device.Id!=id || latest.Device.Restricted ||
            latest.Disallows.Yes("interrupting_playback")))
            throw new UserError("播放狀態已變更，請重新確認。");
        targetId=id;
        // Soloist may still hold the paused item even after Web API stops returning a player.
        if (snapshot.HasItem && snapshot.CanPlay || latest?.Song!=null)
        {
            if (latest?.Disallows.Yes("resuming")==true) throw new UserError("Spotify 目前不允許續播。");
            if (snapshot.CanPlay && resumeLocal!=null && latest?.Song==null)
            {
                if (snapshot.Login==Soloist.LoginState.Inactive && !here.Active)
                    id=await activateLocal();
                if (await resumeLocal()) return;
            }
            await Play(id);
            return;
        }
        if (selection==null || !snapshot.Empty) throw new UserError(NoResume);
        await Play(id,selection.List,selection.First.Index,selection.Rows);
    }

    public Task Play(string id, Playlist? playlist=null, int index=0,IEnumerable<Song>? songs=null)
    {
        object? data=null;
        if (playlist is {IsLiked:true} || songs!=null)
        {
            // Saved tracks aren't a playlist context. Begin the URI list with the selected track.
            var uris=(songs ?? []).SkipWhile(s=>s.Index!=index).Where(s=>s.Playable && s.Id!="")
                .Select(s=>"spotify:track:"+s.Id).ToArray();
            if (uris.Length==0) throw new UserError("找不到可播放的歌曲。");
            data=new { uris,position_ms=0 };
        }
        else if (playlist!=null)
            data=new { context_uri="spotify:playlist:"+playlist.Id,offset=new { position=index },position_ms=0 };
        // Starting on a dormant receiver can change the active ID before metadata is available.
        lastDevices=null;
        return Send("me/player/play"+Target(id),HttpMethod.Put,data);
    }
    public async Task SetMode(PlaybackState from,PlaybackState to)
    {
        var id=from.Device.Id;
        if (from.Shuffle && !to.Shuffle) await Control(id,"shuffle","state=false");
        if (from.Repeat!=to.Repeat) await Control(id,"repeat","state="+to.Repeat);
        if (!from.Shuffle && to.Shuffle) await Control(id,"shuffle","state=true");
    }
    public Task SetVolume(string id,int percent) =>
        Control(id,"volume","volume_percent="+Math.Clamp(percent,0,100));
    public Task Control(string id, string action, string? extra=null) =>
        Send("me/player/" + action + Target(id) + (extra == null ? "" : "&" + extra),
            action is "next" or "previous" ? HttpMethod.Post : HttpMethod.Put);
}
