# yySync

把正在听的歌显示到 Steam 状态里。

### ✨ 主要功能

- 🎵 **多平台支持**: 网易云音乐、QQ 音乐、洛雪音乐 PC 客户端
- 📡 **Steam 同步**: 通过 SteamKit2 连接 Steam 网络，将播放状态显示为非 Steam 游戏
- 🎨 **高度自定义**:
  - 图形化设置界面，支持实时预览
  - 可选显示歌手名、进度条、自定义前缀文本
  - 支持开机自启、最小化到托盘
  
---

### 📥 安装与使用

1. 确保系统已安装 **[.NET 9](https://dotnet.microsoft.com/download/dotnet/9.0)** 运行库  
2. 下载最新版 `yySync.exe` 运行  
3. 首次运行时需登录 Steam 帐号（支持 Steam Guard / 手机验证）  
4. 登录成功后，打开音乐播放器即可自动同步状态到 Steam
5. 洛雪音乐用户请注意 请在洛雪音乐 - 设置 - 开放API - 启用开放API服务（没开的话主窗口会提示，开了之后不用重启 yySync）

---

### ❓ 状态没同步过去？

- 主窗口左下角会显示运行状态：绿色是正常运行，黄色是正在重连，红色是需要重新登录。断线和临时失败会自动重连，不用重开程序
- 只有 Steam 明确拒绝了保存的登录（比如改了密码）才需要重新登录，这时窗口会自动弹出到“账号”页，也可以随时在“账号”页手动登录 / 退出
- 运行记录在 `%LocalAppData%\yySync\yySync.log`，反馈问题时带上它（里面不含密码和令牌）

---

### 🙏 致谢

本项目在开发过程中参考了以下优秀开源项目的设计思路与实现方式：

- [ArchiSteamFarm](https://github.com/JustArchiNET/ArchiSteamFarm)
- [Music-DiscordRPC](https://github.com/kriYamiHikari/Music-DiscordRPC)
- [NetEase-Cloud-Music-DiscordRPC](https://github.com/Kxnrl/NetEase-Cloud-Music-DiscordRPC)

感谢原作者们对开源社区的贡献 ❤️
