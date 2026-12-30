using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;

namespace Lilt;

internal sealed class UserError(string message) : Exception(message);

internal sealed class OAuth(HttpClient http, LocalStore store, string client)
{
    internal const string Redirect = "http://127.0.0.1:43829/callback";
    internal const string Scopes = "playlist-read-private playlist-read-collaborative user-library-read user-read-private user-read-playback-state user-modify-playback-state";
    readonly SemaphoreSlim gate = new(1, 1);
    string? access;
    DateTimeOffset expiry;
    static string Encode(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+','-').Replace('/','_');
    internal static string Challenge(string verifier) => Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public async Task Login(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        string verifier = Encode(RandomNumberGenerator.GetBytes(64));
        string state = Encode(RandomNumberGenerator.GetBytes(32));
        using var server = new TcpListener(IPAddress.Loopback, new Uri(Redirect).Port) { ExclusiveAddressUse = true };
        try { server.Start(4); }
        catch (SocketException) { throw new UserError("本機連接埠 43829 已被使用，請稍後再試。"); }
        var url = "https://accounts.spotify.com/authorize?response_type=code&client_id=" + Uri.EscapeDataString(client)
            + "&redirect_uri=" + Uri.EscapeDataString(Redirect) + "&scope=" + Uri.EscapeDataString(Scopes)
            + "&state=" + state + "&code_challenge_method=S256&code_challenge=" + Challenge(verifier);
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        var code = await Receive(server, state, timeout.Token);
        server.Stop();
        await Exchange(new() { ["grant_type"]="authorization_code", ["code"]=code,
            ["redirect_uri"]=Redirect, ["code_verifier"]=verifier }, ct);
    }

    internal static async Task<string> Receive(TcpListener server, string state, CancellationToken ct)
    {
        while (true)
        {
            using var socket = await server.AcceptTcpClientAsync(ct);
            using var stream = socket.GetStream();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(3000);
            try
            {
                byte[] buf = new byte[16384];
                int used = 0;
                while (used < buf.Length && buf.AsSpan(0,used).IndexOf("\r\n\r\n"u8) < 0)
                {
                    int n = await stream.ReadAsync(buf.AsMemory(used), limit.Token);
                    if (n == 0) break;
                    used += n;
                }
                var lines = Encoding.ASCII.GetString(buf,0,used).Split("\r\n");
                var parts = lines[0].Split(' ');
                if (parts.Length != 3 || parts[0] != "GET" || !parts[1].StartsWith("/callback?", StringComparison.Ordinal)
                    || !lines.Contains("Host: " + ((IPEndPoint)server.LocalEndpoint), StringComparer.OrdinalIgnoreCase)) continue;
                var q = HttpUtility.ParseQueryString(parts[1].Split('?',2)[1]);
                if (q["state"] != state) continue;
                string? code = q["code"];
                bool ok = q["error"] == null && !string.IsNullOrEmpty(code);
                var body = ok ? "已收到授權回應，請回到 Lilt 確認登入結果。" : "未完成授權，請回到 Lilt。";
                await stream.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n" + body), limit.Token);
                return ok ? code! : throw new UserError("你已取消 Spotify 授權。");
            }
            catch (IOException) { }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        }
    }

    public async Task<string> Token(CancellationToken ct, string? rejected = null)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (access != null && access != rejected && expiry > DateTimeOffset.UtcNow.AddMinutes(1)) return access;
            string refresh = store.Read(client) ?? throw new UserError("請在設定中登入 Spotify。");
            await Exchange(new() { ["grant_type"]="refresh_token", ["refresh_token"]=refresh }, ct);
            return access!;
        }
        finally { gate.Release(); }
    }

    async Task Exchange(Dictionary<string,string> fields, CancellationToken ct)
    {
        fields["client_id"] = client;
        using var response = await http.PostAsync("https://accounts.spotify.com/api/token", new FormUrlEncodedContent(fields), ct);
        if (!response.IsSuccessStatusCode)
            throw new UserError(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized
                ? "授權失效或設定有誤。請檢查 Client ID、重新導向網址並重新登入。" : "Spotify 授權服務暫時無法使用，請稍後再試。");
        var json = await response.Content.ReadAsByteArrayAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        ct.ThrowIfCancellationRequested();
        if (root.TryGetProperty("refresh_token", out var token) && !string.IsNullOrEmpty(token.GetString()))
            store.Protect(client, token.GetString()!);
        else if (!fields.ContainsKey("refresh_token")) throw new UserError("無法保存授權，請重新登入。");
        access = root.GetProperty("access_token").GetString() ?? throw new UserError("請重新登入。");
        expiry = DateTimeOffset.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32());
    }
}
