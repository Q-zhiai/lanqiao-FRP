# FRP 节点接入 · 使用说明

> 云服务器（1c1g / 2c2g）只跑 **frps**，就是一个「节点」。可以在后台「节点管理」里自助添加、生成安装命令、自动探测上线。
> 节点管理只属于**后台管理端**（`panel.example.com` 的 `/nodes`）。

## 1. 三步接入

**① 后台添加节点**

后台 → 左侧「节点管理」→ 右上「添加节点」→ 填：

| 字段 | 默认 | 说明 |
|---|---|---|
| 节点名称 | 必填 | 如 `node2 · 华东` |
| 公网 IP | 必填 | 新服务器的公网 IPv4 |
| 节点域名 | 选填 | 如 `node2.example.com`（当前仅展示；自动加 DNS 未接入） |
| FRP 控制端口 `bind_port` | 7000 | frpc 连它 |
| HTTP 隧道端口 `vhost_port` | 18080 | HTTP 映射入口（本机反代用） |
| 管理 API 端口 `admin_port` | 17500 | frps 管理 API（只监听 127.0.0.1） |
| Relay 端口 `relay_port` | 18091 | 预留（联机中继拆到节点，尚未接入） |
| 远程端口段 `port_start–port_end` | 20000–29999 | TCP/UDP 隧道远程端口 |

点「**生成安装命令**」→ 面板返回一条（一次性 token，绑定该节点）：

```bash
curl -fsSL 'https://panel.example.com/api/node/install.sh?token=<一次性token>' | sudo bash
```

**② 新服务器上 root 运行这条命令**

脚本自动做这些：
- 安装 `frps` v0.72.1（GitHub 直连失败自动走 ghproxy 镜像）→ `/usr/local/bin/frps`
- 写 `/etc/lanqiao-node/frps.toml`（bindPort / vhostHTTPPort / subDomainHost / token / TLS / allowPorts / 管理 API）
- 注册并启动 systemd 服务 `lanqiao-frps-node`
- 用 `ufw` 自动放行系统防火墙（7000 / 18080 / 端口段 TCP+UDP）
- 回调面板 `/api/node/register` 登记「已安装」

**③ 去云厂商控制台 → 安全组 → 入方向放行：**

```
TCP 7000               FRP 控制连接（frpc → frps）
TCP 18080              HTTP 隧道入口（/ 后续 Caddy 反代）
TCP 20000-29999        TCP 隧道远程端口
UDP 20000-29999        UDP 隧道远程端口
```

**放行后不用点任何按钮**：后台每 4 秒自动探测（TCP 连 7000），通了自动变「**在线**」；节点卡片会显示最后探测时间与失败原因（`connection refused` = 服务没起/系统防火墙；`timeout` = 云安全组没放行）。也可点「立即探测」。

## 2. 状态含义

| 状态 | 含义 |
|---|---|
| 待放行（pending） | 节点已创建；还没探测通 7000（没跑脚本 或 安全组未放行） |
| 已安装 · 待探测（installed） | 脚本已回调登记，正在探测 |
| 在线（online） | 7000 可连；节点可用 |
| 离线（offline） | 曾经装过，现在探测不通（机器关了 / 安全组改了 / frps 挂了） |

## 3. 删除节点

后台节点卡片右侧 🗑 → 只是从平台记录里删除；不会关掉云服务器。要彻底移除：在那台机器上 `systemctl disable --now lanqiao-frps-node && rm -rf /etc/lanqiao-node /usr/local/bin/frps /etc/systemd/system/lanqiao-frps-node.service && systemctl daemon-reload`。

## 4. 脚本模板在哪

- 节点安装脚本是独立模板：`backend/internal/api/node_install.sh.tmpl`（Go `//go:embed` 打包，`nodes.go` 里替换 `{{ID}} {{TOKEN}} {{CONTROL}} {{FRPS_TOKEN}} …` 后下发）
- 需要改端口提示 / 文案时改这个模板，重新编译 `lanqiao` 即可

## 5. 当前边界（截至 v2.20.0）

| 已支持 | 尚未接入（规划中） |
|---|---|
| 节点表 `frp_nodes`、添加/删除/探测 | 用户建的隧道自动分配到指定节点（目前仍固定走主节点 frps） |
| 后台生成安装命令、frps+ufw+register | 节点故障时自动迁移隧道 / 切换 |
| 15s 后台探测 + 前端 4s 自动刷新 | 节点域名自动加 DNS、泛域名证书自动分发 |
| 节点卡片显示端口配置与最后探测结果 | relay 拆分到节点（玩家中继直连节点） |

> 说明书如实标注：目前节点主要用于「FRP 节点预留 + 管理登记 + 在线探测」，用户端隧道的多节点分配还没接通。
