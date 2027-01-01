namespace Lilt;

// Setup can use the full window without changing the listener's saved view.
internal sealed class PlayerViews(Settings settings)
{
    public PlayerView Current { get; private set; } = PlayerView.Full;
    public PlayerView Preferred => settings.LastView;
    public bool Compact => Current!=PlayerView.Full;
    public bool Tiny => Current==PlayerView.Tiny;
    public PlayerView Next => Current switch
    {
        PlayerView.Full => PlayerView.Mini,
        PlayerView.Mini => PlayerView.Tiny,
        PlayerView.Tiny => PlayerView.Micro,
        _ => PlayerView.Full
    };

    public void Choose(PlayerView view) => settings.LastView=view;
    public void Display(PlayerView view) => Current=view;
}
