using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Lilt;

public partial class MainWindow
{
    const string LocalLabel="Lilt（這部電腦）";
    readonly Dictionary<string,int> remoteVolume=[];

    static string DeviceGlyph(Device? d) => d?.Type.ToLowerInvariant() switch {
        "smartphone" or "tablet"=>"\uE8EA",
        "computer"=>"\uE7F4",
        _=>"\uE772"
    };

    void ShowDevice(Device? device)
    {
        bool local=device?.MatchesLocal(settings.Device)==true;
        DeviceName.Text=local ? LocalLabel : device?.Name is {Length:>0} name ? name : "播放裝置";
        DeviceIcon.Text=local ? "\uE7F4" : DeviceGlyph(device);
        Devices.ToolTip=device==null ? "選擇播放裝置" : $"播放裝置 · {device.Name}";
        System.Windows.Automation.AutomationProperties.SetName(Devices,(string)Devices.ToolTip);
        ReturnLocal.Visibility=device!=null && !local ? Visibility.Visible : Visibility.Collapsed;
    }

    async void OpenDevices(object sender,RoutedEventArgs e)
    {
        CloseMiniPanel();
        var current=api;
        if (current==null || !ControlPane.IsEnabled) return;
        var menu=DeviceMenu();
        menu.Items.Add(new MenuItem { Header="正在尋找裝置…",Style=(Style)FindResource("SortOption"),IsEnabled=false });
        menu.IsOpen=true;
        try
        {
            List<Device>? previous=null;
            var button=(Button)menu.PlacementTarget;
            while (current==api && menu.IsOpen && button.ContextMenu==menu)
            {
                var devices=await current.Devices();
                if (current!=api || !menu.IsOpen || button.ContextMenu!=menu) return;
                if (previous==null || !previous.SequenceEqual(devices))
                {
                    var focused=menu.Items.OfType<MenuItem>().FirstOrDefault(i=>i.IsKeyboardFocusWithin)?.Tag;
                    PopulateDevices(menu,devices);
                    if (focused!=null)
                        menu.Items.OfType<MenuItem>().FirstOrDefault(i=>Equals(i.Tag,focused))?.Focus();
                }
                previous=devices;
                await Task.Delay(4000,session.Token);
            }
        }
        catch (Exception ex)
        {
            if (current!=api || !menu.IsOpen) return;
            menu.IsOpen=false;
            notices.Message=Explain(ex);
            Status();
        }
    }

    internal ContextMenu DeviceMenu()
    {
        var menu=CreateMenu(mini ? MiniDevices : Devices,mini ? 234 : 254,PlacementMode.Top);
        menu.MaxHeight=350;
        return menu;
    }

    internal void PopulateDevices(ContextMenu menu,List<Device> devices)
    {
        menu.Items.Clear();
        if (mini) menu.Items.Add(new MenuItem {Header="播放裝置",IsHitTestVisible=false,Focusable=false,
            Style=(Style)FindResource("SortOption"),FontWeight=FontWeights.SemiBold,FontSize=16});
        var local=devices.Where(d=>d.MatchesLocal(settings.Device)).ToList();
        var itemStyle=(Style)FindResource("SortOption");
        void Add(Device? device,bool isLocal)
        {
            bool ambiguous=isLocal && local.Count>1;
            bool blocked=ambiguous || device?.Restricted==true;
            string label=isLocal ? LocalLabel : device!.Name;
            if (string.IsNullOrWhiteSpace(label)) label="未命名裝置";
            string suffix=ambiguous ? "同名裝置" : device?.Id=="" ? "缺少識別碼" : blocked ? "控制受限" : "";
            var row=new DockPanel();
            row.Children.Add(new TextBlock {Text=isLocal ? "\uE7F4" : DeviceGlyph(device),
                FontFamily=(System.Windows.Media.FontFamily)FindResource("Icons"),
                FontSize=16,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center});
            if (blocked)
            {
                var reason=new TextBlock {Text=suffix,FontSize=12,Margin=new Thickness(6,0,0,0),VerticalAlignment=VerticalAlignment.Center};
                DockPanel.SetDock(reason,Dock.Right);
                row.Children.Add(reason);
            }
            row.Children.Add(new TextBlock {Text=label,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center});
            var item=new MenuItem {Header=row,Style=itemStyle,Tag=isLocal ? (object)true : device!.Id,IsChecked=!ambiguous && device?.Active==true,
                IsEnabled=!blocked,ToolTip=device?.Name ?? settings.Device};
            System.Windows.Automation.AutomationProperties.SetName(item,label+" "+suffix);
            item.Click+=async (_,_)=>await SwitchDevice(isLocal ? null : device);
            menu.Items.Add(item);
        }
        Add(local.FirstOrDefault(),true);
        var others=devices.Where(d=>!d.MatchesLocal(settings.Device)).OrderByDescending(d=>d.Active).ToList();
        if (others.Count>0) menu.Items.Add(new Separator {Style=(Style)FindResource("SortDivider")});
        foreach (var device in others) Add(device,false);
    }

    async void ReturnToLilt(object sender,RoutedEventArgs e) => await SwitchDevice(null);

    async Task SwitchDevice(Device? selected)
    {
        if (!ControlPane.IsEnabled || api==null || !soloist.Running) return;
        StopSliders();
        ControlPane.IsEnabled=false;
        DeviceName.Text="切換中…";
        try
        {
            await Act(async current=>{
                var confirmed=await current.Transfer(selected,()=>ActivateLocal(current));
                if (current!=api) return;
                notices.SyncError="";
                Apply(confirmed);
            },transfer:true);
        }
        finally
        {
            ControlPane.IsEnabled=true;
            ShowDevice(state?.Device);
            RefreshVolume();
        }
    }
}
