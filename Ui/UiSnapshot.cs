using MusicRpc.Models;
namespace MusicRpc.Ui;
internal readonly record struct PlayerView(
    string Name, PlayerInfo? Info, bool Attached, RpcManager.ErrorCode Error);
internal readonly record struct AccountRow(
    SteamSessionManager Session, string Key, string Name, SteamSessionState State, string Text, bool Enabled,
    bool Blocked);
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
    public AccountRow[] Accounts { get; private set; } = [];
    public int Active { get; private set; }
    public int Online { get; private set; }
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
        if (Program.GetAccounts() is { } accounts)
        {
            var sessions = accounts.Sessions;
            var rows = new AccountRow[sessions.Length];
            for (var i = 0; i < rows.Length; i++)
            {
                var session = sessions[i];
                rows[i] = new AccountRow(session, session.AccountName, session.Label, session.State,
                    session.DescribeState(), session.Account.Enabled, session.PlayingBlocked);
            }
            snapshot.SetAccounts(rows, settings.EnableSteamSync);
        }
        return snapshot;
    }
    public void SetAccounts(AccountRow[] rows, bool syncEnabled)
    {
        Accounts = rows;
        Active = 0;
        Online = 0;
        AccountRow? worst = null;
        foreach (var row in rows)
        {
            if (!row.Enabled) continue;
            Active++;
            if (row.State == SteamSessionState.LoggedOn) Online++;
            else if (worst is not { } other || Severity(row.State) > Severity(other.State)) worst = row;
        }
        if (!syncEnabled || (rows.Length > 0 && Active == 0))
        {
            Steam = SteamSessionState.Disabled;
            SteamText = "同步已关闭";
        }
        else if (rows.Length == 0)
        {
            Steam = SteamSessionState.NotLoggedIn;
            SteamText = SteamSessionManager.NotLoggedInText;
        }
        else if (Online > 0)
        {
            Steam = SteamSessionState.LoggedOn;
            SteamText = "已连接";
        }
        else if (worst is { } row)
        {
            Steam = row.State;
            SteamText = row.Text;
        }
    }
    private static int Severity(SteamSessionState state) => state switch
    {
        SteamSessionState.NotLoggedIn => 4,
        SteamSessionState.Replaced => 3,
        SteamSessionState.Reconnecting => 2,
        SteamSessionState.Connecting => 1,
        _ => 0
    };
    public static string Mask(string? account)
    {
        if (string.IsNullOrEmpty(account)) return "";
        return account.Length <= 3 ? account[..1] + "***" : account[..2] + "***" + account[^1..];
    }
}
