using System.IO.Compression;

namespace Lilt;

// Fetch directly from Spotify. Keep the current engine and all account data untouched.
internal sealed class SoloistInstaller(LocalStore store)
{
    internal const string Url = "https://soloist-builds.spotifycdn.com/soloist_release_windows_x86_64.zip";
    const int MaxDownload = 96 * 1024 * 1024, MaxFile = 192 * 1024 * 1024;
    static readonly string[] Files = ["soloist.exe","THIRD_PARTY_LICENSES.txt","CHANGELOG.md"];
    string Builds => Path.Combine(store.Root,"Builds");

    internal static bool Due(Soloist.Build? installed,DateTimeOffset last,DateTimeOffset now)
    {
        if (installed==null || installed.Expiry<=now) return true;
        return installed.Expiry<=now.AddDays(14) && (last>now || now-last>=TimeSpan.FromDays(1));
    }

    internal async Task<Soloist.Build> Download(Soloist.Build? installed,CancellationToken ct,HttpMessageHandler? handler=null)
    {
        using var client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false });
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        using var response=await client.GetAsync(Url,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength>MaxDownload) throw new UserError("官方壓縮檔超出大小限制。");
        Directory.CreateDirectory(Builds);
        var staging=Path.Combine(Builds,"staging-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var zip=Path.Combine(staging,"release.zip");
            await using (var source=await response.Content.ReadAsStreamAsync(timeout.Token))
                await CopyBounded(source,zip,MaxDownload,timeout.Token);
            await Task.Run(()=>Extract(zip,staging,timeout.Token),timeout.Token);
            File.Delete(zip);
            var candidate=await Soloist.Inspect(Path.Combine(staging,Files[0]),timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            if (candidate.Expiry<=DateTimeOffset.UtcNow) throw new UserError("官網提供的 Soloist 已過期，請稍後再試。");
            if (installed!=null && candidate.Created<=installed.Created) return installed;

            // A rename on the same volume publishes a complete verified build, never partial files.
            var destination=Path.Combine(Builds,"release-"+Guid.NewGuid().ToString("N"));
            Directory.Move(staging,destination);
            return candidate with { Path=Path.Combine(destination,Files[0]) };
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging,true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    static async Task CopyBounded(Stream input,string path,int max,CancellationToken ct)
    {
        using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true);
        var buffer=new byte[81920];
        int total=0, n;
        while ((n=await input.ReadAsync(buffer,ct).ConfigureAwait(false))>0)
        {
            total+=n;
            if (total>max) throw new InvalidDataException();
            await output.WriteAsync(buffer.AsMemory(0,n),ct).ConfigureAwait(false);
        }
    }

    static async Task Extract(string zip,string staging,CancellationToken ct)
    {
        using var archive=ZipFile.OpenRead(zip);
        if (archive.Entries.Count>64) throw new InvalidDataException();
        foreach (var name in Files)
        {
            // Never interpret archive-supplied paths or extract DLLs next to the executable.
            var entry=archive.GetEntry(name);
            if (entry==null && name=="CHANGELOG.md") continue;
            if (entry==null || entry.Length is <=0 or >MaxFile) throw new InvalidDataException();
            using var stream=entry.Open();
            await CopyBounded(stream,Path.Combine(staging,name),MaxFile,ct);
        }
    }

    // Only retire our own old builds after a replacement successfully starts.
    public void RetireOld(string current)
    {
        if (!Directory.Exists(Builds)) return;
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(Builds,"release-*"))
            {
                var name=Path.GetFileName(dir);
                if (!Guid.TryParseExact(name[8..],"N",out _) || File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)
                    || string.Equals(Path.GetDirectoryName(current),dir,StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var file in Files) File.Delete(Path.Combine(dir,file));
                Directory.Delete(dir);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
