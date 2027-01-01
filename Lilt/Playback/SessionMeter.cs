using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Lilt;

// Query only the player's render session. No capture stream or endpoint-wide meter.
internal sealed class SessionMeter : IDisposable
{
    readonly IAudioSessionControl2 session;
    readonly IAudioMeterInformation meter;

    SessionMeter(IAudioSessionControl2 control)
    {
        session=control;
        meter=(IAudioMeterInformation)control;
    }

    public void Dispose() => Marshal.ReleaseComObject(session);
    internal float Peak() => meter.GetPeakValue();
    internal bool Active => session.GetState()==1;

    // Runs on the thread pool. Combine adjacent samples so short attacks survive
    // the lower UI frame rate, and rebind if the player changes output devices.
    internal static async Task Watch(int processId,Func<float?,Task> report,CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var meter=Open(processId);
                    if (meter!=null)
                    {
                        using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(16));
                        int frames=0;
                        while (await timer.WaitForNextTickAsync(token))
                        {
                            float first=meter.Peak();
                            if (!await timer.WaitForNextTickAsync(token)) break;
                            if (++frames%15==0 && !meter.Active) break;
                            await report(Math.Max(first,meter.Peak()));
                        }
                    }
                }
                catch (Exception e) when (e is COMException or InvalidCastException or UnauthorizedAccessException) { }
                await report(null);
                await Task.Delay(1000,token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    // Soloist can send audio from a child process with the same executable name.
    // Restrict matches to this instance even when multiple players are running.
    static HashSet<int> PlayerIds(int processId)
    {
        HashSet<int> ids=[processId];
        using var snapshot=CreateToolhelp32Snapshot(2,0); // TH32CS_SNAPPROCESS
        var entry=new ProcessEntry { Size=Marshal.SizeOf<ProcessEntry>() };
        if (!snapshot.IsInvalid && Process32FirstW(snapshot,ref entry))
        {
            do
            {
                if (entry.Parent==processId && string.Equals(entry.Name,"soloist.exe",StringComparison.OrdinalIgnoreCase))
                    ids.Add(entry.Id);
            } while (Process32NextW(snapshot,ref entry));
        }
        return ids;
    }

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct ProcessEntry
    {
        public int Size,Usage,Id;
        public IntPtr Heap;
        public int Module,Threads,Parent,Priority,Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
    }
    [DllImport("kernel32.dll")] static extern SafeFileHandle CreateToolhelp32Snapshot(int flags,int processId);
    [DllImport("kernel32.dll")] static extern bool Process32FirstW(SafeFileHandle snapshot,ref ProcessEntry entry);
    [DllImport("kernel32.dll")] static extern bool Process32NextW(SafeFileHandle snapshot,ref ProcessEntry entry);

    internal static SessionMeter? Open(int processId)
    {
        var ids=PlayerIds(processId);
        var devices=(IMMDeviceEnumerator)new DeviceEnumerator();
        try
        {
            var outputs=devices.EnumAudioEndpoints(0,1); // eRender, DEVICE_STATE_ACTIVE
            try
            {
                int count=outputs.GetCount();
                for (int i=0;i<count;i++)
                {
                    var output=outputs.Item(i);
                    try
                    {
                        if (Find(output,ids) is { } found) return found;
                    }
                    catch (COMException) { } // An output can disappear during enumeration.
                    finally { Marshal.ReleaseComObject(output); }
                }
            }
            finally { Marshal.ReleaseComObject(outputs); }
        }
        finally { Marshal.ReleaseComObject(devices); }
        return null;
    }

    static SessionMeter? Find(IMMDevice output,HashSet<int> ids)
    {
        var id=typeof(IAudioSessionManager2).GUID;
        var manager=output.Activate(ref id,23,IntPtr.Zero);
        try
        {
            var sessions=manager.GetSessionEnumerator();
            try
            {
                int count=sessions.GetCount();
                for (int i=0;i<count;i++)
                {
                    var control=sessions.GetSession(i);
                    bool keep=false;
                    try
                    {
                        var session=(IAudioSessionControl2)control;
                        if (session.GetProcessId(out int pid)!=0 || !ids.Contains(pid) || session.GetState()!=1) continue;
                        var result=new SessionMeter(session);
                        keep=true;
                        return result;
                    }
                    finally { if (!keep) Marshal.ReleaseComObject(control); }
                }
            }
            finally { Marshal.ReleaseComObject(sessions); }
        }
        finally { Marshal.ReleaseComObject(manager); }
        return null;
    }

    // Unused methods reserve the preceding slots in each Windows Core Audio vtable.
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class DeviceEnumerator { }
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { IMMDeviceCollection EnumAudioEndpoints(int flow,int mask); }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { int GetCount(); IMMDevice Item(int index); }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { IAudioSessionManager2 Activate(ref Guid id,int context,IntPtr parameters); }
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume();
        IAudioSessionEnumerator GetSessionEnumerator();
    }
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        int GetCount();
        [return:MarshalAs(UnmanagedType.IUnknown)] object GetSession(int index);
    }
    [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        int GetState();
        void GetDisplayName();
        void SetDisplayName();
        void GetIconPath();
        void SetIconPath();
        void GetGroupingParam();
        void SetGroupingParam();
        void RegisterAudioSessionNotification();
        void UnregisterAudioSessionNotification();
        void GetSessionIdentifier();
        void GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out int processId);
    }
    [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation { float GetPeakValue(); }
}
