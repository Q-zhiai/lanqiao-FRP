# 运维手册（OPERATIONS）

## 1. 服务与端口

| systemd 服务 | 进程 | 监听 | 配置文件 |
|---|---|---|---|
| `lanqiao` | `/opt/lanqiao/bin/lanqiao` | `127.0.0.1:8088`（Caddy 反代） | `/etc/lanqiao/lanqiao.env` |
| `lanqiao-frps` | `/opt/lanqiao/bin/frps` | `0.0.0.0:7000`、`0.0.0.0:18080`、`127.0.0.1:17500`、`20000–29999` | `/etc/lanqiao/frps.toml` |
| `caddy` | `caddy` | `0.0.0.0:443`（可选 80） | `/etc/caddy/Caddyfile` |
| `lanqiao-play` | `/opt/lanqiao-play/bin/playd` | `127.0.0.1:18090` | `/etc/lanqiao-play/play.env` |
| `lanqiao-frpc`（家里/反穿） | `/usr/local/bin/frpc` 或 `frpc-lanqiao` | 出站 → 云 frps:7000 | `/etc/lanqiao-client/frpc*.toml` |
| `lanqiao-frps-node`（节点机） | `/usr/local/bin/frps` | 7000 / 18080 / 127.0.0.1:17500 / 端口段 | `/etc/lanqiao-node/frps.toml` |

常用命令：`systemctl status|restart|reload <服务>`；`journalctl -u <服务> -n 50 --no-pager`；`caddy validate --config /etc/caddy/Caddyfile && systemctl reload caddy`。

## 2. 配置与密钥（都不入库、不入文档）

| 文件 | 内容 |
|---|---|
| `/etc/lanqiao/lanqiao.env`（600） | `LQ_FRPS_TOKEN`、`LQ_FRPS_API_USER/PASSWORD`、`LQ_PLAY_ADMIN_URL/PASSWORD`、面板域名/公网 IP 等 |
| `/etc/lanqiao/frps.toml` | frps 的 token / 端口 / allowPorts |
| `/etc/lanqiao-play/play.env`（600） | playd 全部配置 + SMTP 密码 + `PLAY_FRP_TOKEN` |
| `/etc/lanqiao-client/frpc*.toml`（600） | 反穿的 frpc token 与 proxy 定义 |
| `/opt/lanqiao/data/lanqiao.db` | 管理端 SQLite（隧道 / 规则 / 设置 / 节点 `frp_nodes`） |
| `/opt/lanqiao-play/data/play.db` | 用户端 SQLite（users / sessions / rooms / usage / updates / auth_codes …） |

> 备份、日志里都可能带出这些内容，**不要把备份或日志提交到 Git 仓库 / 贴到公开群**。

## 3. 备份与恢复

```bash
# 管理端在线一致性备份（SQLite 在线备份 API，不用停服务）
sqlite3 /opt/lanqiao/data/lanqiao.db ".backup '/root/backup-lanqiao-$(date +%F).db'"
# 用户端（playd）备份数据库 + 更新包
sqlite3 /opt/lanqiao-play/data/play.db ".backup '/root/backup-play-$(date +%F).db'"
tar czf /root/backup-play-updates-$(date +%F).tgz -C /opt/lanqiao-play/data updates
```
恢复：停服务 → 把备份 db 放回原路径（属主 `lanqiao:lanqiao`，play 数据目录 700）→ 启动。
配置文件（`/etc/lanqiao*`）随备份一起打包：`tar czf /root/backup-etc-$(date +%F).tgz /etc/lanqiao /etc/lanqiao-play /etc/lanqiao-client /etc/caddy/Caddyfile`。

## 4. 管理员密码 / 忘记密码

- 后台管理端密码：登录后台 → 设置 → 修改密码。
- 忘了：在服务器上调用 lanqiao 的密码重置命令（`install.sh` 安装时写的管理 CLI，或 `grep -R "LQ_ADMIN_PASSWORD" /etc/lanqiao /opt/lanqiao/deploy` 看安装脚本提示），改完 `systemctl restart lanqiao`。
- 联机管理密码：改 `play.env` 的 `PLAY_ADMIN_PASSWORD` 与 `lanqiao.env` 的 `LQ_PLAY_ADMIN_PASSWORD` 为同一值后 `systemctl restart lanqiao-play lanqiao`。
- 老用户忘记网页密码：用户端网页登录卡片「忘记密码？」自助用邮箱验证码重置。

## 5. 域名 / HTTPS 变更

- 新域名：DNS A 记录指向服务器公网 IP（Cloudflare 需「灰云」直达，否则 TLS-ALPN 校验失败）→ 安全组放行 443 → Caddy 按需签证书
- Caddyfile 改完必须 `caddy validate` 再 `systemctl reload caddy`
- 用户 HTTP 映射的域名：由 lanqiao 的 `/api/tls/ask` 白名单决定（本机隧道规则 + playd 的 `/api/internal/tls-ask`）

## 6. 升级 / 回退 / 卸载

- 管理端：`install.sh`（同版本或新版本）→ 保留配置数据；`deploy/upgrade.sh` / `deploy/rollback.sh` / `deploy/uninstall.sh`（默认 dry-run，`--purge` 才删数据）
- playd：替换 `/opt/lanqiao-play/bin/playd`（保留一份 `.bak.时间戳`）→ `systemctl restart lanqiao-play` → `curl http://127.0.0.1:18090/api/health`
- 计划任务：建议每天 `sqlite3 .backup` + 每周把备份拉到别处

## 7. 观测与排查

- 健康：`GET https://panel.example.com/api/health`、`GET https://play.example.com/api/health`（含 `uptime_sec` / `started_at`）
- 页面运行时间来自 playd `/api/health`；重启 playd 会重置
- 常见 502：`journalctl -u lanqiao -n 30`；`journalctl -u caddy -n 30`；`journalctl -u lanqiao-play -n 30`；`journalctl -u lanqiao-frpc-play -n 30`
- 机器资源：`lanqiao` / `frps` 各 10–30MB 内存；`playd` 约 20–60MB；主要开销是带宽（反穿模式所有网页/联机流量过家里上行）

## 8. 日志轮转

`systemd-journald` 默认管理；如磁盘紧张：`journalctl --vacuum-size=200M`。
