# Windows 客户端 LanqiaoPlay.exe · 使用与构建

> 源码：`apps/play-client/`（C# WinForms，.NET Framework 4.8，x64，单文件 exe，无 WebView / 无外部依赖）。
> 当前版本以 `apps/play-client/PlayClient.csproj` 的 `<Version>` 为准（v0.1.6）。

## 1. 拿到客户端

- 用户端网页顶栏「下载游戏客户端」或 `https://play.example.com/download`
  - 单文件 `LanqiaoPlay.exe`（当你的站点域名就是 exe 内置默认地址时）
  - 或 `LanqiaoPlay-Windows-x64-<版本>.zip`（内含 `LanqiaoPlay.exe` + `server.txt`，**解压后运行**，`server.txt` 第一行就是服务器地址）
- 或后台「联机管理 → 更新」里上传/推送新版本（客户端启动时检查 `/api/client/update/latest` 自动更新）

## 2. 服务器地址怎么定（优先级高→低）

1. 命令行参数 `--server https://play.example.com`
2. 环境变量 `LQ_PLAY_SERVER`
3. 客户端界面里「切换服务器」/ `%LOCALAPPDATA%\lanqiao-play-client\server.txt`
4. exe 同目录 `server.txt`
5. 编译时的 `DefaultBase`（`Program.cs` 的 `ServerConfig.DefaultBase`，仓库里是占位 `https://play.example.com`）

> 改了 `DefaultBase` 重新编译，就是你自己的「专属版 exe」。

## 3. 功能

- **登录 / 注册**（邮箱 + 密码；与网页端同一账号）
- **服务器切换**：输入地址后自动检测 `/api/health`
- **好友**：好友码添加 / 同意 / 删除
- **游戏房间**：创建房间（6 位码，显示本机要共享的端口）、加入别人的房间码、离开、关闭
- **中继联机**：房主 / 成员各一条 WebSocket 连到 `/relay?room=…&role=…`，与本机 TCP 端口互转（房主把自己的存档端口共享出去，朋友本机 `127.0.0.1:<端口>` 连入）——不需要任何一方有公网 IP
- **在线状态 / 通知**：`/ws` WebSocket（上下线、好友、房间变化、更新推送）
- **自动更新**：启动检查最新版本，有则下载替换

## 4. 联机怎么用（给玩家的一句话版）

1. 打开 `LanqiaoPlay.exe` → 登录 → 建房 → 把房间码发给朋友
2. 朋友登录 → 输入房间码加入 → 两人各点「开始中继」
3. 在 Minecraft 里多人游戏：房主用本机端口，朋友连 `127.0.0.1:<显示的端口>`（具体看 [GAME-SERVERS.md](GAME-SERVERS.md)）

## 5. 从源码构建

```powershell
# 需要：Windows + .NET Framework 4.8 + dotnet SDK（包含 net48 引用程序集包）
pwsh -File scripts/build-client.ps1
# 产物：apps/play-client/bin/Release/net48/LanqiaoPlay.exe（x64 单文件）
```

`scripts/build-client.ps1` 做两件事：`dotnet build apps/play-client/PlayClient.csproj -c Release`；把产物复制到 `dist/LanqiaoPlay.exe`。想改默认服务器：编辑 `apps/play-client/Program.cs` 的 `ServerConfig.DefaultBase` 后再构建。

## 6. 客户端更新推送（站长）

- 后台「联机管理」→ 更新：上传新的 `LanqiaoPlay.exe` / zip，设为最新版；客户端下次启动自动提示/下载
- 或把文件放进 `/opt/lanqiao-play/data/updates/`（`LanqiaoPlay.exe` 为默认直下文件）
