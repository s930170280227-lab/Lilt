using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace Lilt;

internal sealed class SwatchPalette
{
    public string[] Colors { get; set; } = [];
    public int Next { get; set; }
}

internal enum PlayerView { Full=0, Mini=1, Tiny=2, Micro=3 }
internal sealed record WindowPosition(int X,int Y);

internal sealed class Settings
{
    public string ClientId { get; set; } = "";
    public string EnginePath { get; set; } = "";
    public bool AutoUpdate { get; set; } = true;
    public DateTimeOffset LastCheck { get; set; }
    public int TransparencyPercent { get; set; } = 0;
    public string BackgroundColor { get; set; } = "#EFFAF9";
    public bool DarkMode { get; set; }
    public const string Charcoal="#17181A";
    public string DarkBackgroundColor { get; set; } = Charcoal;
    public string AccentColor { get; set; } = "#087D79";
    public string DarkAccentColor { get; set; } = "#68DED0";
    public SwatchPalette LightAccents { get; set; } = new();
    public SwatchPalette DarkAccents { get; set; } = new();
    public SwatchPalette LightPalette { get; set; } = new();
    public SwatchPalette DarkPalette { get; set; } = new();
    public string Device { get; set; } = "Lilt · " + Environment.MachineName;
    public double Width { get; set; } = 1120;
    public double Height { get; set; } = 740;
    public bool Maximized { get; set; }
    public WindowPosition? FullPosition { get; set; }
    public WindowPosition? CompactPosition { get; set; }
    public PlayerView LastView { get; set; } = PlayerView.Full;
    public int Volume { get; set; } = 40;
    public int LastAudibleVolume { get; set; } = 40;
    public string SongOrder { get; set; } = "Added";
    public bool SongDescending { get; set; } = true;
    public string PlaylistOrder { get; set; } = "Original";
    public bool PlaylistDescending { get; set; }
}

internal sealed class LocalStore
{
    public string Root { get; }
    public string EngineData => Path.Combine(Root, "Soloist");
    string Preferences => Path.Combine(Root, "settings.json");
    string Grant => Path.Combine(Root, "session.dpapi");

    public LocalStore(string? directory = null)
    {
        Root = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lilt");
        var folder = Directory.CreateDirectory(Root);
        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("無法使用重新導向的資料夾。");
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        using var user = WindowsIdentity.GetCurrent();
        acl.AddAccessRule(new FileSystemAccessRule(user.User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(acl);
    }

    public Settings Load()
    {
        try
        {
            if (!File.Exists(Preferences)) return new();
            using var json=JsonDocument.Parse(File.ReadAllBytes(Preferences));
            var root=json.RootElement;
            var prefs=root.Deserialize<Settings>() ?? new();
            // Only migrate the former built-in blue on first upgrade. A later
            // explicit selection of the same color must survive a restart.
            if (root.ValueKind==JsonValueKind.Object && !root.TryGetProperty("DarkAccentColor",out _) &&
                prefs.DarkBackgroundColor=="#0C1925")
            {
                prefs.DarkBackgroundColor=Settings.Charcoal;
                if (prefs.DarkPalette?.Colors is ["#0C1925",..] colors && !colors.Contains(Settings.Charcoal))
                    colors[0]=Settings.Charcoal;
            }
            // The legacy default was unintended. Preserve other custom alpha choices.
            if (root.ValueKind==JsonValueKind.Object && !root.TryGetProperty("TransparencyPercent",out _)
                && root.TryGetProperty("GlassLevel",out var legacy) && legacy.ValueKind==JsonValueKind.Number
                && legacy.TryGetInt32(out int old) && old is >=0 and <=210 and not 187)
                prefs.TransparencyPercent=(int)Math.Round(old*100d/255);
            if (prefs.TransparencyPercent is <0 or >100) prefs.TransparencyPercent=0;
            if (!Enum.IsDefined(prefs.LastView)) prefs.LastView=PlayerView.Full;
            return prefs;
        }
        catch (JsonException) { return new(); }
    }

    static void Write(string path, byte[] data)
    {
        File.WriteAllBytes(path + ".tmp", data);
        File.Move(path + ".tmp", path, true);
    }
    public void Save(Settings value) => Write(Preferences, JsonSerializer.SerializeToUtf8Bytes(value));
    public void Protect(string client, string refresh)
    {
        var bytes = Encoding.UTF8.GetBytes(refresh);
        try { Write(Grant, ProtectedData.Protect(bytes, Encoding.UTF8.GetBytes(client), DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public string? Read(string client)
    {
        if (!File.Exists(Grant)) return null;
        try
        {
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(Grant), Encoding.UTF8.GetBytes(client), DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(bytes); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        catch (CryptographicException) { return null; }
    }
    public void Disconnect()
    {
        File.Delete(Grant);
        File.Delete(Grant + ".tmp");
        if (Directory.Exists(EngineData)) Directory.Delete(EngineData, true);
    }
}
