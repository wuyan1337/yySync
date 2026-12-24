using MusicRpc.Models;
namespace MusicRpc.Ui;
internal readonly record struct PlayerView(
    string Name, PlayerInfo? Info, bool Attached, RpcManager.ErrorCode Error);
internal sealed class UiSnapshot
{
    public static readonly string[] Names = ["网易云音乐", "QQ 音乐", "洛雪音乐"];
    public PlayerView[] Players { get; } =
    [
        new(Names[0], null, false, RpcManager.ErrorCode.None),
        new(Names[1], null, false, RpcManager.ErrorCode.None),
        new(Names[2], null, false, RpcManager.ErrorCode.None)
    ];
    public int ActiveIndex { get; set; } = -1;
    public string FriendText { get; set; } = "";
    public SteamSessionState Steam { get; set; } = SteamSessionState.Disabled;
    public string SteamText { get; set; } = "";
    public bool HasLogin { get; set; }
    public string Account { get; set; } = "";
    public static UiSnapshot Capture(ConfigData settings)
    {
        var snapshot = new UiSnapshot();
        if (Program.GetRpcManager() is { } rpc)
        {
            var all = rpc.GetAllPlayersStatus();
            var (activeInfo, activeName) = rpc.GetCurrentPlayerInfo();
            for (var i = 0; i < snapshot.Players.Length && i < all.Length; i++)
            {
                snapshot.Players[i] = new PlayerView(Names[i], all[i].PlayerInfo, all[i].IsActive,
                    all[i].LastError);
                if (activeInfo is not null && all[i].PlayerName == activeName) snapshot.ActiveIndex = i;
            }
            if (snapshot.ActiveIndex >= 0)
            {
                snapshot.FriendText = SteamStatusManager.GetStatusPreview(activeInfo, activeName, settings);
            }
        }
        if (Program.GetSessionManager() is { } session)
        {
            snapshot.Steam = session.State;
            snapshot.SteamText = session.DescribeState();
            snapshot.HasLogin = session.HasSavedOrActiveLogin;
            snapshot.Account = Mask(session.AccountName);
        }
        return snapshot;
    }
    public static string Mask(string? account)
    {
        if (string.IsNullOrEmpty(account)) return "";
        return account.Length <= 3 ? account[..1] + "***" : account[..2] + "***" + account[^1..];
    }
}
