using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace Lilt;

// Verify the Authenticode trust chain and obtain the publisher from the verified signer.
internal static class Publisher
{
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct FileInfoNative
    {
        public uint Size;
        public string Path;
        public IntPtr File, KnownSubject;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData
    {
        public uint Size;
        public IntPtr Policy, Client;
        public uint Ui, Revocation, Choice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr State, Url;
        public uint Flags, Context;
        public IntPtr Signature;
    }
    [DllImport("wintrust.dll", ExactSpelling=true)]
    static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);
    [DllImport("wintrust.dll", ExactSpelling=true)]
    static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
    [DllImport("wintrust.dll", ExactSpelling=true)]
    static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr data, uint index, bool counter, uint counterIndex);
    [DllImport("wintrust.dll", ExactSpelling=true)]
    static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signer, uint index);

    public static bool IsSpotify(string path)
    {
        var file = new FileInfoNative { Size=(uint)Marshal.SizeOf<FileInfoNative>(), Path=path };
        var ptr = Marshal.AllocHGlobal((int)file.Size);
        Marshal.StructureToPtr(file, ptr, false);
        var data = new TrustData { Size=(uint)Marshal.SizeOf<TrustData>(), Ui=2, Choice=1, File=ptr, StateAction=1, Flags=0x1000 };
        Guid verify = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        try
        {
            if (WinVerifyTrust(new IntPtr(-1),ref verify,ref data) != 0) return false;
            var provider = WTHelperProvDataFromStateData(data.State);
            if (provider == IntPtr.Zero) return false;
            var signer = WTHelperGetProvSignerFromChain(provider,0,false,0);
            if (signer == IntPtr.Zero) return false;
            var cert = WTHelperGetProvCertFromChain(signer,0);
            if (cert == IntPtr.Zero) return false;
            using var publisher = new X509Certificate2(Marshal.ReadIntPtr(cert,IntPtr.Size));
            return publisher.GetNameInfo(X509NameType.SimpleName,false) == "Spotify AB";
        }
        finally
        {
            data.StateAction = 2;
            WinVerifyTrust(new IntPtr(-1),ref verify,ref data);
            Marshal.DestroyStructure<FileInfoNative>(ptr);
            Marshal.FreeHGlobal(ptr);
        }
    }
}
