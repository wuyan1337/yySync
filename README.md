# yySync

把你正在听的歌显示到 Steam 上，好友在好友列表里就能看到你在听什么。

支持电脑版的网易云音乐、QQ 音乐和洛雪音乐。

![好友在 Steam 上看到的样子](docs/steam-card.png)

![好友列表里的样子](docs/steam-friends.png)

## 能做什么

- 放歌时，Steam 上自动显示歌名、歌手和播放进度，换歌、暂停都会跟着变
- 可以同时登录多个 Steam 账号，一起显示
- 显示的内容可以自己调：歌手名、进度条、播放时间都能单独开关，还能在前面加一句话，比如“正在听：”
- 不需要开着 Steam，关掉窗口后它会留在右下角托盘里继续工作
- 断网后会自己重新连上，也可以设置开机自动启动

![主页](docs/home.png)

## 怎么用

1. 到 [Releases](https://github.com/wuyan1337/yySync/releases/latest) 下载最新的 `yySync.exe`，双击打开。不用安装，也不用另外装别的东西
2. 点左边的“账号”，登录你的 Steam 账号
3. 打开音乐软件放歌，Steam 上就会显示了

需要 Windows 10 或 Windows 11。

## 登录 Steam

两种方式，用哪种都行：

- **账号密码**：输入账号和密码，然后按提示输入验证码，或者在手机 Steam 上点确认
- **扫码**：点“扫码登录”，用手机上的 Steam App 扫一下。如果手机上问你在哪里登录，选 **Steam 客户端（Steam Client）**

密码不会被保存。登录状态只记在你自己的电脑上，下次打开不用再登录。

想加更多账号，在“账号”页点“添加账号”再登录一次就行。每个账号后面有个开关，可以单独暂停；点 × 可以把它移除。

![账号页](docs/accounts.png)

## 常见问题

**洛雪音乐放着歌，但 Steam 上没显示**

打开洛雪音乐的 设置 → 开放 API，勾上“启用开放 API 服务”和“允许来自局域网的访问”。

**玩游戏的时候歌名不见了**

Steam 上一个账号同一时间只会显示一个“正在玩”。开着游戏时显示的是游戏，游戏关掉后歌名会自己回来。这时“账号”页里那个账号会写着“游戏中，暂不显示”。

**怎么知道它有没有正常工作**

看窗口左下角的小圆点：绿色是正常，黄色或红色是有问题，点一下就会带你去看是哪里的问题。

**怎么彻底关掉**

在屏幕右下角的托盘里找到 yySync 的图标，右键点“退出”。

## 致谢

本项目在开发过程中参考了以下优秀开源项目的设计思路与实现方式：

- [ArchiSteamFarm](https://github.com/JustArchiNET/ArchiSteamFarm)
- [Music-DiscordRPC](https://github.com/kriYamiHikari/Music-DiscordRPC)
- [NetEase-Cloud-Music-DiscordRPC](https://github.com/Kxnrl/NetEase-Cloud-Music-DiscordRPC)

感谢原作者们对开源社区的贡献 ❤️
