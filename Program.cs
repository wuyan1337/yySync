using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MusicRpc.Ui;
using MusicRpc.Utils;
namespace MusicRpc;
internal static class Program
{
    private static RpcManager? _rpcManager;
    private static SteamStatusManager? _steamManager;
    private static SteamSessionManager? _sessionManager;
    private static MainForm? _mainForm;
    private static NotifyIcon? TrayIcon { get; set; }
    public static RpcManager? GetRpcManager() => _rpcManager;
    public static SteamStatusManager? GetSteamManager() => _steamManager;
    public static SteamSessionManager? GetSessionManager() => _sessionManager;
    [STAThread]
    private static void Main()
    {
        MemoryProfiler.LogMemorySnapshot("程序启动前");
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var mutex = new Mutex(true, "yySyncMutex", out var isNewInstance);
        if (!isNewInstance)
        {
            MessageBox.Show("yySync 已在运行，见右下角托盘。", "yySync", MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }
        Application.ThreadException += (_, e) =>
            Logger.Event($"界面出错：{e.Exception.GetType().Name}: {e.Exception.Message}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Logger.Event($"程序出错：{e.ExceptionObject}");
        Logger.Event($"yySync {Application.ProductVersion} 启动");
        Win32Api.AutoStart.MigrateLegacyRegistration();
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        var session = new SteamSessionManager();
        _sessionManager = session;
        _steamManager = new SteamStatusManager(session);
        _rpcManager = new RpcManager(_steamManager);
        _mainForm = new MainForm(Configurations.Instance.Settings);
        _ = _mainForm.Handle;
        TrayIcon = CreateTrayIcon();
        TrayIcon.Visible = true;
        session.Start();
        Task.Run(_rpcManager.Start, token);
        Task.Run(() => GlobalMemoryMonitor(token), token);
        Task.Run(async () =>
        {
            try
            {
                await Task.Delay(5000, token);
                await MemoryOptimizer.PerformAggressiveOptimizationAsync();
            }
            catch (OperationCanceledException) { }
        }, token);
        using var loginPromptTimer = new System.Windows.Forms.Timer { Interval = 500 };
        loginPromptTimer.Tick += (_, _) =>
        {
            if (session.ConsumeLoginPrompt()) ShowLoginForm();
        };
        loginPromptTimer.Start();
        MemoryProfiler.ForceGcAndLog();
        if (!Configurations.Instance.Settings.StartInTray)
            _mainForm.ShowPage();
        else
            ShowMinimizeToTrayNotification();
        Application.Run();
        loginPromptTimer.Stop();
        cts.Cancel();
        TrayIcon.Visible = false;
        TrayIcon.Dispose();
        _steamManager.ClearStatus();
        session.Dispose();
        Logger.Event("yySync 退出");
    }
    public static void ShowLoginForm() => _mainForm?.ShowPage(MainForm.PageId.Account);
    private static NotifyIcon CreateTrayIcon()
    {
        var showSettingsItem = new ToolStripMenuItem("设置");
        var showMainWindowItem = new ToolStripMenuItem("显示主窗口");
        var exitMenuItem = new ToolStripMenuItem("退出");
        var contextMenu = new ContextMenuStrip();
        contextMenu.Items.AddRange(
            showMainWindowItem, showSettingsItem, new ToolStripSeparator(),
            exitMenuItem);
        DarkMenuRenderer.Apply(contextMenu);
        showSettingsItem.Click += (_, _) => _mainForm?.ShowPage(MainForm.PageId.Settings);
        showMainWindowItem.Click += (_, _) => _mainForm?.ShowPage();
        exitMenuItem.Click += (_, _) => Application.Exit();
        var notifyIcon = new NotifyIcon
        {
            Icon = AppResource.Icon,
            Text = "yySync",
            ContextMenuStrip = contextMenu
        };
        notifyIcon.DoubleClick += (_, _) => _mainForm?.ShowPage();
        return notifyIcon;
    }
    private static async Task GlobalMemoryMonitor(CancellationToken token)
    {
        var lastCleanupTime = DateTime.MinValue;
        var lastImageCleanupTime = DateTime.MinValue;
        while (!token.IsCancellationRequested)
        {
            try
            {
                var now = DateTime.Now;
                if ((now - lastImageCleanupTime).TotalMinutes >= 2)
                {
                    ImageCacheManager.PerformCleanup();
                    lastImageCleanupTime = now;
                }
                using var process = Process.GetCurrentProcess();
                var workingSet = process.WorkingSet64;
                var privateMemory = process.PrivateMemorySize64;
                switch (workingSet)
                {
                    case > 50 * 1024 * 1024:
                    {
                        Logger.Memory(
                            $"High memory usage detected - Working Set: {workingSet / 1024 / 1024:F1}MB, Private: {privateMemory / 1024 / 1024:F1}MB");
                        ImageCacheManager.PerformAggressiveCleanup();
                        await MemoryOptimizer.PerformAggressiveOptimizationAsync();
                        lastCleanupTime = now;
                        break;
                    }
                    case > 30 * 1024 * 1024 when (now - lastCleanupTime).TotalSeconds >= 30:
                        ImageCacheManager.PerformAggressiveCleanup();
                        lastCleanupTime = now;
                        break;
                }
                await Task.Delay(TimeSpan.FromSeconds(10), token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Logger.Error($"Memory monitor error: {ex.Message}");
                try { await Task.Delay(TimeSpan.FromSeconds(30), token); }
                catch (OperationCanceledException) { break; }
            }
        }
    }
    public static void ShowMinimizeToTrayNotification()
    {
        TrayIcon?.ShowBalloonTip(1000, "yySync", "已隐藏到托盘", ToolTipIcon.Info);
    }
}
