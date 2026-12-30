using System.Text.Json;

namespace Lilt;

internal record Playlist(string Id, string Name, int Count)
{
    // Spotify playlist IDs are alphanumeric. This local key never goes to /playlists.
    public static Playlist Liked(int count=-1) => new("local:liked","已按讚的歌曲",count);
    public bool IsLiked => Id=="local:liked";
    public string Description => Count < 0 ? (IsLiked ? "" : "Spotify 歌單") : $"{Count:N0} 首";
    public string Link => IsLiked ? "https://open.spotify.com/collection/tracks"
                                  : "https://open.spotify.com/playlist/"+Uri.EscapeDataString(Id);
}
internal record Song(int Index, string Id, string Name, string Artist, string Album, int Duration, string Image, bool Playable, bool Explicit, string Type)
{
    public DateTimeOffset? AddedAt { get; init; }
    public int Row { get; init; } = Index;
    public string Number => (Row + 1).ToString("00");
    public string Time => Clock(Duration);
    public string Badge => Explicit ? "🅴  " : "";
    public string Link => Id == "" ? "" : $"https://open.spotify.com/{Type}/{Uri.EscapeDataString(Id)}";
    public static string Clock(int ms) => $"{ms/60000}:{ms/1000%60:00}";

    public static Song Parse(JsonElement item, int index)
    {
        var album = item.Field("album");
        string artist = string.Join("、",item.Field("artists").Rows().Select(a => a.Text("name")));
        bool episode = item.Text("type") == "episode";
        if (episode) artist = item.Field("show").Text("name", "Podcast");
        var images = (episode ? item : album).Field("images").Rows().ToList();
        var image = images.OrderBy(x => Math.Abs(200 - x.Num("width"))).FirstOrDefault().Text("url");
        string id = item.Text("id");
        bool playable = id != "" && item.Text("type") == "track" && !item.Yes("is_local")
            && item.Field("is_playable").ValueKind != JsonValueKind.False;
        return new(index, id, item.Text("name","無法取得歌曲"), artist, album.Text("name"),
            item.Num("duration_ms"), image, playable, item.Yes("explicit"), episode ? "episode" : "track");
    }
}
internal record Device(string Id, string Name, bool Active, bool Restricted, int Volume, bool SupportsVolume, string Type="")
{
    public bool Mobile => Type.ToLowerInvariant() is "smartphone" or "tablet";
    public bool MatchesLocal(string localName) => !Mobile && !string.IsNullOrWhiteSpace(localName) && Name==localName;
    public static Device Parse(JsonElement d) => new(d.Text("id"),d.Text("name"),d.Yes("is_active"),
        d.Yes("is_restricted") || string.IsNullOrWhiteSpace(d.Text("id")),d.Num("volume_percent"),d.Yes("supports_volume"),d.Text("type"));
}
internal enum PlayMode { Ordered, Loop, Random }
internal record PlaybackState(Device Device, Song? Song, bool Playing, int Progress, bool Shuffle, string Repeat, JsonElement Disallows)
{
    public PlayMode Mode => Shuffle ? PlayMode.Random : Repeat is "context" or "track" ? PlayMode.Loop : PlayMode.Ordered;
    public PlaybackState? NextMode()
    {
        if (Device.Restricted) return null;
        for (int step=1;step<=2;step++)
        {
            var mode=(PlayMode)(((int)Mode+step)%3);
            bool random=mode==PlayMode.Random;
            string repeat=mode==PlayMode.Loop ? "context" : "off";
            if (random!=Shuffle && Disallows.Yes("toggling_shuffle")) continue;
            if (repeat!=Repeat && Disallows.Yes(Repeat=="track" && repeat=="off"
                ? "toggling_repeat_track" : "toggling_repeat_context")) continue;
            return this with { Shuffle=random,Repeat=repeat };
        }
        return null;
    }

    public static PlaybackState? Parse(JsonElement root)
    {
        if (root.Field("device").ValueKind != JsonValueKind.Object) return null;
        var item = root.Field("item");
        return new(Device.Parse(root.Field("device")),item.ValueKind == JsonValueKind.Object ? Song.Parse(item,0) : null,
            root.Yes("is_playing"),root.Num("progress_ms"),root.Yes("shuffle_state"),root.Text("repeat_state","off"),
            root.Field("actions").Field("disallows"));
    }
}
internal static class JsonFields
{
    public static JsonElement Field(this JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) ? v : default;
    public static string Text(this JsonElement e, string key, string fallback="") =>
        e.Field(key) is {ValueKind:JsonValueKind.String} v ? v.GetString()! : fallback;
    public static bool Yes(this JsonElement e,string key) => e.Field(key).ValueKind == JsonValueKind.True;
    public static int Num(this JsonElement e,string key,int fallback=0) =>
        e.Field(key) is {ValueKind:JsonValueKind.Number} v && v.TryGetInt32(out int n) ? n : fallback;
    public static IEnumerable<JsonElement> Rows(this JsonElement e) =>
        e.ValueKind == JsonValueKind.Array ? e.EnumerateArray() : [];
}
