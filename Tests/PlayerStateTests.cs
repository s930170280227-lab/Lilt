using Lilt;

static partial class Program
{
    static void PlayerStateTests(LocalStore local)
    {
        var prefs=new Settings();
        var views=new PlayerViews(prefs);
        foreach (var next in new[]{PlayerView.Mini,PlayerView.Tiny,PlayerView.Micro,PlayerView.Full})
        {
            Check(views.Next==next,"Cycle to "+next);
            views.Choose(next);
            views.Display(views.Preferred);
        }
        views.Choose(PlayerView.Tiny);
        views.Display(PlayerView.Full);
        Check(!views.Compact && views.Preferred==PlayerView.Tiny,"Setup keeps the preferred view");
        views.Display(views.Preferred);
        Check(views.Compact && views.Tiny,"Restore compact bar from setup");

        var notices=new PlayerNotices { EngineError="engine",Message="action",SyncError="sync",Update="update" };
        var now=DateTime.Today;
        string Text() => notices.Text(now.AddDays(1),true,now);
        Check(Text()=="engine","Engine failure takes priority");
        notices.EngineError="";
        Check(Text()=="action","Action notice precedes sync failures");
        notices.Message="";
        Check(Text()=="sync","Sync failure precedes updates");
        notices.ClearSession();
        Check(Text()=="update","Engine update survives disconnect");
        notices.Update="";
        Check(Text().Length>0 && notices.Text(now.AddDays(10),true,now)=="" && notices.Text(null,true,now)=="",
            "Show expiry notices only within ten days");

        var setup=new ConnectionSetup(local,prefs);
        bool Rejected(string id,bool key)
        {
            try { setup.Validate(id,key); return false; }
            catch (UserError) { return true; }
        }
        Check(!setup.CanResume && Rejected("",true) && Rejected("a b",true) && Rejected("test",false) &&
            !Rejected("test",true),"First launch requires a valid client ID and a key");
    }
}
