using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Lilt;

public partial class MainWindow
{
    readonly SoloistInstaller installer;
    readonly DispatcherTimer maintenance=new() { Interval=TimeSpan.FromHours(3) };
    CancellationTokenSource? download;
    Soloist.Build? available;

    void PrepareResume(object sender,RoutedEventArgs e)
    {
        Loaded-=PrepareResume;
        RestoreFullPosition();
        if (settings.Maximized) WindowState=WindowState.Maximized;
        if (views.Preferred==PlayerView.Full || !Setup.IsVisible || !connection.CanResume) return;
        // Use the saved size during automatic connection, before the first frame is painted.
        Setup.Visibility=Visibility.Collapsed;
        Connecting.Visibility=Visibility.Visible;
        RestoreView();
    }

    async void FirstLaunch(object? sender,EventArgs e)
    {
        ContentRendered-=FirstLaunch;
        maintenance.Start();
        if (settings.AutoUpdate) await CheckBuild();
        if (closed) return;
        if (connection.CanResume) await Start(false,true);
        else if (Connecting.IsVisible) PrepareSetup();
    }

    void ShowBuild()
    {
        var path=settings.EnginePath;
        EngineFile.ToolTip=path;
        EngineFile.Text=available!=null && available.Path==path
            ? $"已就緒　·　{available.Version}"
            : File.Exists(path) ? Path.GetFileName(path) : settings.AutoUpdate ? "等待下載" : "請選取檔案";
        if (available!=null) EngineFile.ToolTip=$"有效至 {available.Expiry.LocalDateTime:yyyy/MM/dd}\n{path}";
    }

    async void AutoChanged(object sender,RoutedEventArgs e)
    {
        settings.AutoUpdate=Automatic.IsChecked==true;
        if (!settings.AutoUpdate)
        {
            download?.Cancel();
            Retry.Visibility=Visibility.Collapsed;
            notices.Update="";
            ShowBuild();
        }
        else await CheckBuild();
    }
    async void RetryDownload(object sender,RoutedEventArgs e)
    {
        settings.LastCheck=default;
        await CheckBuild();
    }

    async Task CheckBuild()
    {
        if (closed || busy || download!=null || !settings.AutoUpdate) return;
        using var stop=new CancellationTokenSource();
        download=stop;
        var ct=stop.Token;
        Connect.IsEnabled=Reauth.IsEnabled=BrowseFile.IsEnabled=Logout.IsEnabled=false;
        Retry.Visibility=Visibility.Collapsed;
        try
        {
            if (available?.Path!=settings.EnginePath || !File.Exists(settings.EnginePath)) available=null;
            if (available==null && File.Exists(settings.EnginePath))
            {
                try { available=await Soloist.Inspect(settings.EnginePath,ct); }
                catch (Exception) when (!ct.IsCancellationRequested) { /* Recover from a damaged installation. */ }
            }
            ct.ThrowIfCancellationRequested();
            var now=DateTimeOffset.UtcNow;
            if (!SoloistInstaller.Due(available,settings.LastCheck,now)) { ShowBuild(); return; }
            EngineFile.Text="下載中…";
            if (available!=null && available.Expiry>now) settings.LastCheck=now;
            var candidate=await installer.Download(available,ct);
            ct.ThrowIfCancellationRequested();
            if (candidate!=available)
            {
                settings.EnginePath=candidate.Path;
                if (soloist.Running) notices.Update="已備妥 Soloist 新版，重新啟動播放器時會自動套用。";
                available=candidate;
            }
            else notices.Update="";
            settings.LastCheck=now;
            store.Save(settings);
            ShowBuild();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { ShowBuild(); }
        catch (Exception ex)
        {
            notices.Update=ex is UserError ? ex.Message : "Soloist 下載或驗證失敗。請重試或手動選取。";
            EngineFile.Text=notices.Update;
            EngineFile.ToolTip=notices.Update;
            Retry.Visibility=Visibility.Visible;
            EngineOptions.IsExpanded=true;
            if (available!=null && available.Expiry>DateTimeOffset.UtcNow)
                notices.Update="Soloist 更新失敗，仍可使用原版。請至設定重試。";
        }
        finally
        {
            download=null;
            Connect.IsEnabled=Reauth.IsEnabled=BrowseFile.IsEnabled=Logout.IsEnabled=true;
            Status();
        }
    }
}
