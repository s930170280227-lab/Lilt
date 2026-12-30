using System.Windows;

namespace Lilt;
public partial class App : Application
{
    Mutex? instance;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = new Mutex(true,@"Local\Lilt.Desktop.Personal",out var first);
        if (!first) { MessageBox.Show("Lilt 已在執行中。","Lilt"); Shutdown(); return; }
        try { new MainWindow(new LocalStore()).Show(); }
        catch (Exception)
        {
            MessageBox.Show("無法開啟 Lilt，請確認本機使用者資料夾可寫入。","Lilt");
            Shutdown(1);
        }
    }
    protected override void OnExit(ExitEventArgs e) { instance?.Dispose(); base.OnExit(e); }
}
