using System.Text.Json;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Lilt;

static partial class Program
{
    static async Task LocalEvents(LocalStore store)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var ct=deadline.Token;
        using var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        using var app=new TcpClient();
        await app.ConnectAsync(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port,ct);
        using var peer=await listener.AcceptTcpClientAsync(ct);
        using var client=WebSocket.CreateFromStream(app.GetStream(),false,null,TimeSpan.Zero);
        using var server=WebSocket.CreateFromStream(peer.GetStream(),true,null,TimeSpan.Zero);
        using var engine=new Soloist(store);
        var received=new TaskCompletionSource<Soloist.Snapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.Changed+=s=>received.TrySetResult(s);
        var read=engine.ReadUpdates(client,"Lilt",ct);
        async Task Emit(string s)=>await server.SendAsync(Encoding.UTF8.GetBytes(s).AsMemory(),WebSocketMessageType.Text,true,ct);
        await Emit("""{"type":"auth_state","device_name":"Lilt","logged_in":true,"is_active":true}""");
        await Emit("""{"type":"playback_state","is_active":true,"status":"playing","item":{"uri":"spotify:track:t","decorations":{"identity":{"name":"Local"},"playback":{"duration_ms":190000}}},"position":{"position_ms":21500}}""");
        var now=await received.Task.WaitAsync(ct);
        Check(now.Track?.Name=="Local" && now.TrackId=="t" && now.PositionMs==21500,"Live local notification supplies current track before Web API");
        foreach (var command in new[]{"pause","play","skip_next","skip_prev"})
        {
            var data=new byte[1024];
            bool sent=await engine.TryTransport(command,ct);
            var packet=await server.ReceiveAsync(data.AsMemory(),ct);
            Check(sent && JsonSerializer.Deserialize<JsonElement>(data.AsSpan(0,packet.Count)).Text("command")==command,
                "Persistent local control "+command);
        }
        await server.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"",ct);
        await read.WaitAsync(ct);
        Check(!await engine.TryTransport("play",ct),"Closed local connection stops accepting controls");
    }
    static async Task StartupContracts(Mock mock,SpotifyApi api,string both,string paused,string phonePlaying)
    {
        static Task<string> NoActivation()=>throw new Exception("Unexpected activation");
        static Task<SpotifyApi.Selection> NoList()=>throw new Exception("Unexpected replacement");
        static Soloist.Snapshot Snapshot(string json)=>Soloist.ReadSnapshot(Soloist.LoginState.Active,JsonSerializer.Deserialize<JsonElement>(json));
        var empty=Snapshot("""{"type":"playback_state","is_active":true,"status":"idle","item":{"uri":""}}""");
        Check(empty.Empty && !Snapshot("""{"type":"playback_state","is_active":false,"status":"idle"}""").Empty &&
            !Snapshot("""{"type":"playback_state","is_active":true,"status":"buffering"}""").Empty,
            "Idle requires a consistent authenticated engine snapshot");
        var buffering=Snapshot("""{"type":"playback_state","is_active":true,"status":"buffering","item":{"uri":"spotify:track:x"}}""");
        var song=new Song(4,"y","sample","","",2000,"",true,false,"track");
        var list=new SpotifyApi.Selection(new("chosen","sample",3),[song with {Index=0,Playable=false},song,song with {Index=1,Id="x"}]);
        var playback=PlaybackState.Parse(JsonSerializer.Deserialize<JsonElement>(paused))!;
        var goal=new PlaybackGoal(true,"y",10);
        var signal=Snapshot("""{"type":"playback_state","is_active":true,"status":"playing","item":{"uri":"spotify:track:y"},"position":{"position_ms":1250}}""");
        var updated=api.ReconcileLocal(playback,null,signal,song);
        Check(goal.Waiting(playback,120) && goal.Matches(updated) && updated?.Progress==1250 && !goal.Waiting(playback,4100),
            "Late old track cannot undo click preview; local confirmation wins and wait is bounded");
        var remote=PlaybackState.Parse(JsonSerializer.Deserialize<JsonElement>(phonePlaying))!;
        Check(!(goal with {DeviceId="pc"}).Waiting(remote,125),"New active phone supersedes a local song preview");
        Check(api.ReconcileLocal(remote,null,signal,song)==remote,"Local updates cannot replace phone playback");
        var session=new PlaybackSession();
        session.Apply(playback);
        session.Apply(updated,preview:true);
        Check(session.Current==updated && session.Confirmed==playback,"Preview retains a confirmed state for rollback");
        Check(PlaybackSession.PreferLocal(playback,signal,2399) && !PlaybackSession.PreferLocal(playback,signal,2400),
            "Local state overrides a conflicting Web API response only while recent");
        var version=session.BeginCommand(false,true,"y");
        Check(!session.TryBeginSync(true) && session.Pending?.SongId=="y","Suspend polling during a command");
        session.EndCommand();
        var pending=session.Pending!;
        Check(session.Resolve(pending,null,pending.Started+899,out _)==TimeSpan.FromMilliseconds(300) &&
            session.Resolve(pending,null,pending.Started+900,out _)==TimeSpan.FromMilliseconds(750),
            "Keep the two confirmation polling intervals");
        Check(session.Resolve(pending,updated,pending.Started+950,out var failed)==null && !failed && session.Pending==null,
            "Matching response settles a preview");
        Check(session.TryBeginSync(false) && !session.TryBeginSync(true) && !session.TryBeginSync(true) && session.EndSync() &&
            session.TryBeginSync(false) && !session.EndSync(),"Coalesce manual refreshes during polling");
        session.Expect(true,"y");
        session.Invalidate();
        Check(session.Revision!=version && session.Pending==null,"Disconnect invalidates outstanding playback requests");
        Check(list.First.Index==4,"Skip unplayable songs in current display order");
        int Attempt()
        {
            int start=mock.Calls.Count;
            mock.Add("",204);
            mock.Add(both);
            mock.Add("",204);
            return start;
        }
        var start=Attempt();
        mock.Add("",204);
        mock.Add(paused);
        mock.Add("",204);
        await api.Resume(NoActivation,()=>Task.FromResult(empty),NoList);
        Check(mock.Calls.Last().Trim()=="PUT /v1/me/player/play?device_id=pc","Late paused track resumes without resetting playlist");
        start=Attempt();
        for(int i=0;i<3;i++) mock.Add("",204);
        await api.Resume(NoActivation,()=>Task.FromResult(buffering),()=>Task.FromResult(list));
        Check(mock.Calls.Skip(start).Count(c=>c.StartsWith("PUT"))==1,"Buffering is not an empty player");
        var dormant=Soloist.ReadSnapshot(Soloist.LoginState.Inactive,JsonSerializer.Deserialize<JsonElement>(
            """{"type":"playback_state","is_active":false,"status":"paused","item":{"uri":"spotify:track:x"},"available_actions":{"play":{}}}"""));
        start=Attempt();
        for(int i=0;i<3;i++) mock.Add("",204);
        mock.Add(both);
        mock.Add("",204);
        mock.Add("",204);
        await api.Resume(NoActivation,()=>Task.FromResult(dormant),NoList);
        Check(mock.Calls.Last().Trim()=="PUT /v1/me/player/play?device_id=pc",
            "No Web player but inactive Soloist has a resumable item: preserve it");
        start=Attempt();
        for(int i=0;i<3;i++) mock.Add("",204);
        mock.Add(both);
        mock.Add("",204);
        var order=new List<string>();
        await api.Resume(()=>{order.Add("activate");return Task.FromResult("pc");},()=>Task.FromResult(dormant),NoList,
            ()=>{order.Add("play");return Task.FromResult(true);});
        Check(order.SequenceEqual(new[]{"activate","play"}) && mock.Calls.Skip(start).Count(c=>c.StartsWith("PUT"))==1,
            "Cold start wakes dormant paired player then resumes without replacing the queue");
        start=Attempt();
        for(int i=0;i<3;i++) mock.Add("",204);
        mock.Add(both);
        mock.Add(phonePlaying);
        await api.Resume(NoActivation,()=>Task.FromResult(empty),()=>Task.FromResult(list));
        Check(mock.Calls.Skip(start).Count(c=>c.StartsWith("PUT"))==1,"Phone started during list load, no queue replacement");
        start=Attempt();
        for(int i=0;i<3;i++) mock.Add("",204);
        mock.Add(both);
        mock.Add("",204);
        mock.Add("",204);
        await api.Resume(NoActivation,()=>Task.FromResult(empty),()=>Task.FromResult(list));
        Check(mock.Calls.Skip(start).Count(c=>c.Contains("player/play?device_id=pc"))==1 &&
            mock.Calls.Last().Contains("\"uris\":[\"spotify:track:y\",\"spotify:track:x\"]"),
            "Empty cold start uses first playable song in selected sorted playlist once");
        Check(api.ReconcileLocal(null,null,signal,song) is {Device.Id:"pc",Playing:true,Song.Id:"y"},
            "First local notification enables controls before the replacement device list arrives");
    }
    static async Task ConnectContracts(Mock mock,SpotifyApi api)
    {
        const string both="""{"devices":[{"id":"pc","name":"Lilt","type":"Speaker"},{"id":"phone","name":"My phone","type":"Smartphone"}]}""";
        const string phonePlaying="""{"device":{"id":"phone","name":"My phone","is_active":true,"type":"Smartphone"},"is_playing":true,"progress_ms":65000}""";
        const string localPlaying="""{"device":{"id":"pc","name":"Lilt","is_active":true},"is_playing":true,"progress_ms":65200}""";
        const string paused="""{"device":{"id":"pc","name":"Lilt","is_active":true},"is_playing":false,"progress_ms":65200,"item":{"id":"saved","type":"track"}}""";
        const string blockedPhone="""{"device":{"id":"phone","name":"My phone","is_active":true,"type":"Smartphone"},"is_playing":false,"actions":{"disallows":{"transferring_playback":true}}}""";
        var pausedPhone=phonePlaying.Replace("\"is_playing\":true","\"is_playing\":false");
        static Task<string> NoActivation()=>throw new Exception("Unexpected local activation");
        static Task<Soloist.Snapshot> NoInspection()=>throw new Exception("Unexpected inspection");
        static Task<SpotifyApi.Selection> NoFallback()=>throw new Exception("Unexpected playlist fallback");
        mock.Add(both);
        var phone=(await api.Devices()).Single(d=>d.Mobile);
        var start=mock.Calls.Count;
        mock.Add(blockedPhone);
        mock.Add(both);
        mock.Add("",204);
        mock.Add(blockedPhone);
        mock.Add(paused);
        mock.Add(paused);
        var fromMobile=await api.Transfer(null,NoActivation);
        Check(fromMobile.Device.Id=="pc" && !fromMobile.Playing &&
            mock.Calls.Skip(start).Where(c=>c.StartsWith("PUT")).SequenceEqual(new[]{"""PUT /v1/me/player {"device_ids":["pc"],"play":false}"""}),
            "Explicit transfer from paused phone: one request despite action flag and stale confirmation");
        var flaggedPc=localPlaying.Replace("\"progress_ms\":65200","\"actions\":{\"disallows\":{\"transferring_playback\":true}}");
        start=mock.Calls.Count;
        mock.Add(flaggedPc);
        mock.Add(both);
        mock.Add("",204);
        mock.Add(phonePlaying);
        Check((await api.Transfer(phone,NoActivation)).Device.Mobile &&
            mock.Calls.Skip(start).Where(c=>c.StartsWith("PUT")).SequenceEqual(new[]{"""PUT /v1/me/player {"device_ids":["phone"],"play":true}"""}),
            "Explicit transfer from playing desktop: one request, no forced restart");
        start=mock.Calls.Count;
        mock.Add(flaggedPc);
        mock.Add(both);
        mock.Add("",403);
        try { await api.Transfer(phone,NoActivation); throw new Exception("Forbidden transfer accepted"); }
        catch (UserError ex) { Check(ex.Message.Contains("拒絕這次播放轉移") && mock.Calls.Count==start+3,"Specific Spotify rejection, no retry"); }
        start=mock.Calls.Count;
        mock.Add(flaggedPc);
        mock.Add(both);
        Check((await api.Transfer(null,NoActivation)).Device.Id=="pc" && mock.Calls.Count==start+2,
            "Already active device does not send a redundant transfer");
        start=mock.Calls.Count;
        mock.Add(blockedPhone.Replace("\"is_active\":true","\"is_active\":true,\"is_restricted\":true"));
        try { await api.Transfer(null,NoActivation); throw new Exception("Restricted source accepted"); }
        catch (UserError) { Check(mock.Calls.Count==start+1,"No transfer from restricted source"); }
        start=mock.Calls.Count;
        mock.Add(phonePlaying);
        mock.Add(both);
        mock.Add("",204);
        mock.Add(phonePlaying);
        mock.Add(localPlaying);
        var here=await api.Transfer(null,NoActivation);
        Check(here.Device.Id=="pc" && here.Playing && here.Progress==65200 &&
            mock.Calls[start+2]=="""PUT /v1/me/player {"device_ids":["pc"],"play":true}""" &&
            mock.Calls.Skip(start).Count(x=>x.StartsWith("PUT"))==1,"Phone to Lilt preserves context and ignores stale previous device");
        mock.Add(paused);
        mock.Add(both);
        mock.Add("",204);
        mock.Add(phonePlaying.Replace("\"is_playing\":true","\"is_playing\":false"));
        mock.Add(phonePlaying);
        var there=await api.Transfer(phone,NoActivation);
        Check(there.Playing && there.Device.Mobile && mock.Calls[^3]=="""PUT /v1/me/player {"device_ids":["phone"],"play":false}""",
            "Phone takes over, transient pause reconciled");
        mock.Add("",204);
        await api.Control("phone","pause");
        Check(mock.Calls.Last().Contains("pause?device_id=phone"),"Pause targets only confirmed phone");
        mock.Add(pausedPhone);
        mock.Add(both);
        mock.Add("",204);
        mock.Add(paused);
        mock.Add(paused);
        Check(!(await api.Transfer(null,NoActivation)).Playing,"Paused stays paused during transfer");
        start=mock.Calls.Count;
        mock.Add(pausedPhone);
        mock.Add(both);
        mock.Add("",500);
        mock.Add(phonePlaying.Replace("\"is_playing\":true","\"is_playing\":false"));
        mock.Add(paused);
        mock.Add(paused);
        var recovered=await api.Transfer(null,NoActivation);
        Check(recovered.Device.Id=="pc" && !recovered.Playing && recovered.Progress==65200 &&
              mock.Calls.Skip(start).Count(c=>c.StartsWith("PUT"))==1,
              "HTTP 500 then stale phone then active Lilt: confirm once without replaying transfer");
        start=mock.Calls.Count;
        mock.Add(paused);
        mock.Add(both);
        mock.Add("",502);
        mock.Add("",204);
        mock.Add("""{"devices":[{"id":"phone","name":"My phone","is_active":true,"type":"Smartphone"}]}""");
        Check((await api.Transfer(phone,NoActivation)).Device.Mobile &&
              mock.Calls.Skip(start).Count(c=>c.StartsWith("PUT"))==1,
              "Lost response, no track: confirm paused phone by exact active device ID");
        start=mock.Calls.Count;
        mock.Add(localPlaying);
        mock.Add(both);
        mock.Add("",500);
        for(int i=0;i<5;i++) mock.Add(localPlaying);
        try { await api.Transfer(phone,NoActivation); throw new Exception("Unconfirmed transfer accepted"); }
        catch (UserError ex)
        {
            Check(ex.Message.Contains("尚未確認") && mock.Calls.Skip(start).Count(c=>c.StartsWith("PUT"))==1,
                "Persistent old device after 500 never shows false success or repeats PUT");
        }
        start=mock.Calls.Count;
        mock.Add(paused);
        mock.Add(both);
        mock.Add("",403);
        try { await api.Transfer(phone,NoActivation); throw new Exception("Denied transfer accepted"); }
        catch (UserError ex) { Check(ex.Message.Contains("拒絕") && mock.Calls.Count==start+3,"Explicit denial is not retried"); }
        foreach (var list in new[]{"""{"devices":[]}""",both.Replace("\"id\":\"phone\"","\"id\":\"phone\",\"is_restricted\":true")})
        {
            start=mock.Calls.Count;
            mock.Add(paused);
            mock.Add(list);
            try { await api.Transfer(phone,NoActivation); throw new Exception("Invalid transfer accepted"); }
            catch (UserError) { Check(mock.Calls.Count==start+2,"No transfer to stale or restricted device"); }
        }
        mock.Add(phonePlaying);
        mock.Add("""{"devices":[]}""");
        mock.Add(localPlaying);
        Check((await api.Transfer(null,()=>Task.FromResult("pc"))).Device.Id=="pc","Wake dormant Soloist when not listed");
        start=mock.Calls.Count;
        mock.Add(phonePlaying);
        mock.Add(both);
        mock.Add("",500);
        for(int i=0;i<3;i++) mock.Add(phonePlaying);
        mock.Add(localPlaying);
        var returned=await api.Transfer(null,NoActivation);
        Check(returned.Playing && mock.Calls.Skip(start).Count(c=>c.StartsWith("PUT"))==1,
            "Slow transfer confirmation never reactivates Lilt or repeats PUT");
        start=mock.Calls.Count;
        mock.Add(phonePlaying);
        mock.Add(both);
        mock.Add("",204);
        mock.Add(localPlaying.Replace("\"pc\"","\"another\""));
        try { await api.Transfer(null,NoActivation); throw new Exception("Unrelated device reported as local"); }
        catch (UserError ex) { Check(ex.Message.Contains("已變更") && mock.Calls.Skip(start).Count(c=>c.StartsWith("PUT"))==1,
            "New receiver takes precedence without a second local activation"); }
        start=mock.Calls.Count;
        mock.Add(phonePlaying);
        mock.Add(both.Replace("\"devices\":[","\"devices\":[{\"id\":\"third\",\"is_active\":true},"));
        try { await api.Transfer(null,NoActivation); throw new Exception("Changed source ignored"); }
        catch (UserError) { Check(mock.Calls.Count==start+2,"Source changed before transfer: no PUT"); }
        start=mock.Calls.Count;
        mock.Add(phonePlaying);
        await api.Resume(NoActivation,NoInspection,NoFallback);
        Check(mock.Calls.Count==start+1 && mock.Calls.Last().StartsWith("GET"),"Playing session is not restarted on stale UI");
        mock.Add(paused);
        mock.Add("",204);
        await api.Resume(NoActivation,NoInspection,NoFallback);
        Check(mock.Calls.Last().Trim()=="PUT /v1/me/player/play?device_id=pc","Resume sends no URI, offset, or seek");
        mock.Add("",204);
        mock.Add("""{"devices":[{"id":"phone","name":"Mobile","is_active":true}]}""");
        mock.Add("",204);
        await api.Resume(NoActivation,NoInspection,NoFallback);
        Check(mock.Calls.Last().Trim()=="PUT /v1/me/player/play?device_id=phone","Transient 204 resumes active session, never starts playlist");
        mock.Add("",204);
        mock.Add("""{"devices":[]}""");
        mock.Add("",204);
        mock.Add(localPlaying);
        await api.Resume(()=>Task.FromResult("pc"),NoInspection,NoFallback);
        Check(mock.Calls[^2].Trim()=="PUT /v1/me/player/play?device_id=pc","Without a device wake Lilt and resume only");
        var mode=here;
        start=mock.Calls.Count;
        foreach (var next in new[]{PlayMode.Loop,PlayMode.Random,PlayMode.Ordered})
        {
            var changed=mode.NextMode()!;
            Check(changed.Mode==next && !(changed.Shuffle && changed.Repeat!="off"),"Mode cycle "+next);
            mock.Add("",204);
            if (next==PlayMode.Random) mock.Add("",204);
            await api.SetMode(mode,changed);
            mode=changed;
        }
        Check(mock.Calls.Skip(start).Select(c=>c.Split("player/")[1].Trim()).SequenceEqual(new[]{
            "repeat?device_id=pc&state=context","repeat?device_id=pc&state=off","shuffle?device_id=pc&state=true",
            "shuffle?device_id=pc&state=false"}),"Sequential mode writes disable conflicting mode first");
        var blocked=JsonSerializer.Deserialize<JsonElement>("""{"toggling_repeat_context":true,"toggling_shuffle":true}""");
        Check((mode with { Disallows=blocked }).NextMode()==null,"Unavailable playback modes disabled");
        mock.Add(both);
        await api.WarmDevices();
        start=mock.Calls.Count;
        mock.Add("",204);
        await api.Play(await api.LocalForSong(NoActivation),new Playlist("p","sample",4),2);
        Check(mock.Calls.Count==start+1 && mock.Calls.Last().StartsWith("PUT /v1/me/player/play?device_id=pc"),
            "Warm first song goes directly to play without device lookup");
        mock.Add("",204);
        mock.Add(both);
        Check(await api.State(includeIdle:true)==null,"No active device before resume");
        start=mock.Calls.Count;
        mock.Add("",204);
        mock.Add(both);
        mock.Add("",204);
        mock.Add(localPlaying);
        await api.Resume(NoActivation,NoInspection,NoFallback);
        Check(mock.Calls.Count==start+4 && mock.Calls[^2]=="""PUT /v1/me/player {"device_ids":["pc"],"play":true}""","Registered idle receiver starts in one verified transfer");
        await StartupContracts(mock,api,both,paused,phonePlaying);
        mock.Add("",204);
        mock.Add("""{"devices":[{"id":"pc","name":"Lilt","is_active":true}]}""");
        Check((await api.State(includeIdle:true))?.Device.Id=="pc","No metadata retains the active receiver");
        Check(Soloist.CanSend(Soloist.LoginState.Inactive,"set_volume") &&
              !Soloist.CanSend(Soloist.LoginState.Inactive,"play") &&
              !Soloist.CanSend(Soloist.LoginState.NeedsPairing,"set_volume") &&
              Soloist.CanSend(Soloist.LoginState.Active,"play"),"Only volume may be prepared locally before activation");
    }
}
