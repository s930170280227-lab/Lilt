using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Lilt;

public partial class MainWindow
{
    static readonly Dictionary<string,string> TrackOrders=new() {
        ["Name"]="標題",["Artist"]="藝人",
        ["Album"]="專輯",["Added"]="新增日期",["Duration"]="時長"
    };
    static readonly Dictionary<string,string> ListOrders=new() {
        ["Original"]="原始順序",["Name"]="歌單名稱",["Count"]="歌曲數量"
    };
    List<Song> originalSongs=[];
    List<Playlist> originalLists=[];
    bool sortingLibrary;

    static string Label(string key,bool descending,Dictionary<string,string> options) =>
        options[key]+(descending ? " ↓" : key=="Original" ? "" : " ↑");

    void UpdateSortLabels()
    {
        // Older versions saved "Original" with either direction.
        if (settings.SongOrder==null || !TrackOrders.ContainsKey(settings.SongOrder))
        {
            settings.SongOrder="Added";
            settings.SongDescending=true;
        }
        if (settings.PlaylistOrder==null || !ListOrders.ContainsKey(settings.PlaylistOrder)) settings.PlaylistOrder="Original";
        SortLabel.Text=Label(settings.SongOrder,settings.SongDescending,TrackOrders);
        SortTracks.ToolTip="歌曲排序 · "+SortLabel.Text;
        SortLibrary.ToolTip="歌單排序 · "+Label(settings.PlaylistOrder,settings.PlaylistDescending,ListOrders);
    }

    void OpenSort(object sender,RoutedEventArgs e)
    {
        bool library=sender==SortLibrary || sender==MiniSort;
        var options=library ? ListOrders : TrackOrders;
        var key=library ? settings.PlaylistOrder : settings.SongOrder;
        bool desc=library ? settings.PlaylistDescending : settings.SongDescending;
        var button=(Button)sender;
        if (sender==MiniSortTracks) CloseMiniPanel();
        var menu=CreateMenu(button,178,sender==MiniSortTracks ? PlacementMode.Top : PlacementMode.Bottom);
        if (sender==MiniSortTracks) menu.HorizontalOffset=-12; // align left, allowing for the menu shadow
        var optionStyle=(Style)FindResource("SortOption");
        void Add(string label,bool active,Action select)
        {
            var item=new MenuItem { Style=optionStyle,Header=label,IsChecked=active };
            item.Click+=(_,_)=>select();
            menu.Items.Add(item);
        }
        foreach (var option in options)
        {
            bool active=option.Key==key;
            // Date added starts newest first. Re-selecting an active field reverses it.
            bool nextDescending=!library && (active ? !desc : option.Key=="Added");
            string label=active && !library ? SortLabel.Text : option.Value;
            Add(label,active,()=>ChangeOrder(library,option.Key,nextDescending));
        }
        if (library)
        {
            menu.Items.Add(new Separator { Style=(Style)FindResource("SortDivider") });
            Add("升冪",!desc,()=>ChangeOrder(true,key,false));
            Add("降冪",desc,()=>ChangeOrder(true,key,true));
        }
        menu.IsOpen=true;
    }

    ContextMenu CreateMenu(Button button,double surfaceWidth,PlacementMode placement)
    {
        const double shadow=12;
        var menu=new ContextMenu {
            Style=(Style)FindResource("SortMenu"),Width=surfaceWidth+shadow*2,
            PlacementTarget=button,Placement=placement,
            HorizontalOffset=button.ActualWidth-surfaceWidth-shadow,
            FontFamily=FontFamily,FontSize=14,Foreground=Foreground,
            Background=(Brush)FindResource("PopupSurface"),BorderBrush=(Brush)FindResource("Line")
        };
        // The popup has its own visual tree. Use the active Lilt palette there too.
        menu.Resources.MergedDictionaries.Add(Resources.MergedDictionaries[1]);
        button.ContextMenu=menu;
        menu.Closed+=(_,_)=>{
            if (button.ContextMenu==menu) button.ContextMenu=null;
        };
        return menu;
    }

    internal void ChangeOrder(bool library,string key,bool descending)
    {
        if (library)
        {
            settings.PlaylistOrder=key;
            settings.PlaylistDescending=descending;
            sortingLibrary=true;
            try { ShowLibrary((Library.SelectedItem as Playlist)?.Id); }
            finally { sortingLibrary=false; }
        }
        else
        {
            settings.SongOrder=key;
            settings.SongDescending=descending;
            ShowSortedSongs();
        }
        UpdateSortLabels();
    }

    static IEnumerable<T> Order<T,K>(IEnumerable<T> items,Func<T,K> field,bool desc,IComparer<K>? comparer=null)
        => desc ? items.OrderByDescending(field,comparer) : items.OrderBy(field,comparer);

    internal static List<Playlist> OrderedLists(List<Playlist> lists,string key,bool desc)
    {
        var owned=lists.Where(p=>!p.IsLiked);
        var ordered=key switch {
            "Name"=>Order(owned,p=>p.Name,desc,StringComparer.CurrentCultureIgnoreCase),
            "Count"=>Order(owned.Where(p=>p.Count>=0),p=>p.Count,desc).Concat(owned.Where(p=>p.Count<0)),
            _=>desc ? owned.Reverse() : owned
        };
        return [..lists.Where(p=>p.IsLiked),..ordered];
    }

    void ShowLibrary(string? selectedId)
    {
        var lists=OrderedLists(originalLists,settings.PlaylistOrder,settings.PlaylistDescending);
        Library.ItemsSource=lists;
        Library.SelectedItem=lists.Find(p=>p.Id==selectedId) ?? lists.Find(p=>!p.IsLiked) ?? lists.FirstOrDefault();
        if (MiniOverlay.IsVisible) MiniLists.SelectedItem=Library.SelectedItem;
    }

    internal static List<Song> OrderedSongs(List<Song> songs,string key,bool desc)
    {
        var comparer=StringComparer.CurrentCultureIgnoreCase;
        IEnumerable<Song> sorted=key switch {
            "Name"=>Order(songs,s=>s.Name,desc,comparer),
            "Artist"=>Order(songs,s=>s.Artist,desc,comparer),
            "Album"=>Order(songs,s=>s.Album,desc,comparer),
            "Duration"=>Order(songs,s=>s.Duration,desc),
            "Added"=>Order(songs.Where(s=>s.AddedAt!=null),s=>s.AddedAt,desc)
                .Concat(songs.Where(s=>s.AddedAt==null)),
            _=>throw new ArgumentOutOfRangeException(nameof(key))
        };
        return sorted.Select((song,i)=>song with { Row=i }).ToList();
    }

    void ShowSortedSongs()
    {
        int? selected=(Songs.SelectedItem as Song)?.Index;
        var songs=OrderedSongs(originalSongs,settings.SongOrder,settings.SongDescending);
        Songs.ItemsSource=songs;
        if (selected!=null) Songs.SelectedItem=songs.Find(s=>s.Index==selected);
        if (songs.Count>0) Songs.ScrollIntoView(songs[0]);
    }
}
