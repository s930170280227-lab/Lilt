namespace Lilt;

internal sealed class PlayerNotices
{
    public string EngineError { get; set; } = "";
    public string Message { get; set; } = "";
    public string SyncError { get; set; } = "";
    public string Update { get; set; } = "";

    // An available engine update survives opening a new playback session.
    public void ClearSession() => EngineError=Message=SyncError="";

    public string Text(DateTime? expires,bool autoUpdate,DateTime now)
    {
        if (EngineError.Length>0) return EngineError;
        if (Message.Length>0) return Message;
        if (SyncError.Length>0) return SyncError;
        if (Update.Length>0) return Update;
        if (expires<now.AddDays(10))
            return autoUpdate ? "Soloist 即將到期，等待官方新版。" : "Soloist 即將到期，請至設定更新。";
        return "";
    }
}
