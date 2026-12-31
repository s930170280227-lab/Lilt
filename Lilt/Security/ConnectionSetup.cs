namespace Lilt;

// Recheck on each use: the installer and sign-in can change these during startup.
internal sealed class ConnectionSetup(LocalStore store,Settings settings)
{
    public bool HasGrant => !string.IsNullOrWhiteSpace(settings.ClientId) && store.Read(settings.ClientId)!=null;
    public bool HasEngineData => Directory.Exists(store.EngineData);
    public bool CanResume => HasGrant && HasEngineData && File.Exists(settings.EnginePath);

    public void Validate(string id,bool hasKey)
    {
        if (id.Length==0 || id.Any(char.IsWhiteSpace)) throw new UserError("請貼上開發者後台的 Client ID，請勿使用 Client Secret。");
        if (!HasEngineData && !hasKey) throw new UserError("請貼上個人 Soloist API Key。");
        if (id!=settings.ClientId && HasGrant) throw new UserError("更換 Client ID 前請先中斷連結。");
    }
}
