# 运维手册（OPERATIONS）

## 1. 服务与端口

```bash
systemctl status lanqiao lanqiao-frps caddy --no-pager
systemctl restart lanqiao-frps lanqiao caddy      # 重启顺序：数据面 → 控制面 → TLS
journalctl -u lanqiao -f                           # 控制面日志
journalctl -u lanqiao-frps -f                      # frps 日志（登录/代理注册/转发错误）
journalctl -u caddy -f                             # 证书签发 / 续期 / 握手
```

| 服务 | 监听 | 备注 |
| --- | --- | --- |
| `lanqiao` | `0.0.0.0:8088` | 控制面 + 静态前端 |
| `lanqiao-frps` | `0.0.0.0:7000`、`0.0.0.0:18080`、`127.0.0.1:17500` | 数据面 |
| `caddy` | `0.0.0.0:443`（80 空闲时另有 80） | 域名模式 |

## 2. 配置与密钥

- `/etc/lanqiao/lanqiao.env`：控制面环境变量（0600 root）。改完 `systemctl restart lanqiao`。
- `/etc/lanqiao/secrets.env`：`FRPS_TOKEN`、`FRPS_ADMIN_USER`、`FRPS_ADMIN_PASSWORD`（0600 root）。
- `/etc/lanqiao/frps.toml`：frps 配置（0640 root:lanqiao），由模板渲染；改完 `frps verify` + `systemctl restart lanqiao-frps`。
- `/etc/caddy/Caddyfile`：Caddy 配置（由 `setup-https.sh` 渲染）；`caddy validate --config /etc/caddy/Caddyfile` → `systemctl reload caddy`。
- 数据库：`/opt/lanqiao/data/lanqiao.db`（SQLite WAL）。**settings 表里的值优先于环境变量**：改域名/公开地址优先走面板「设置」，或同时改 env 与 settings。

重启 `lanqiao` 后内存会话失效，需要重新登录。

## 3. 备份与恢复

```bash
# 在线一致性备份（推荐）
sqlite3 /opt/lanqiao/data/lanqiao.db ".backup '/opt/lanqiao-backups/lanqiao-$(date +%F).db'"

# 恢复
systemctl stop lanqiao
cp /opt/lanqiao-backups/lanqiao-YYYY-MM-DD.db /opt/lanqiao/data/lanqiao.db
chown lanqiao:lanqiao /opt/lanqiao/data/lanqiao.db*
rm -f /opt/lanqiao/data/lanqiao.db-wal /opt/lanqiao/data/lanqiao.db-shm
systemctl start lanqiao
```

安装/升级前会自动打包 `/opt/lanqiao`、`/etc/lanqiao` 到 `/opt/lanqiao-backups/<时间戳>/`。
保留策略（建议）：样本 90 天、审计与事件各保留最近 2000 条（可在 `backend/internal/store` 调整）。

## 4. 管理员密码

```bash
# 重置（v1.1.0+；用 stdin 传密码，避免进入历史/ps）
systemctl stop lanqiao
printf '%s' '新密码' | runuser -u lanqiao -- /opt/lanqiao/bin/lanqiao \
    -data-dir /opt/lanqiao/data -reset-password
systemctl start lanqiao
# 同步 env 文件中的记录（可选）
sed -i 's|^LQ_ADMIN_PASSWORD=.*|LQ_ADMIN_PASSWORD=新密码|' /etc/lanqiao/lanqiao.env
```

- 密码长度限制 8–128；重置会写一条 `reset_password` 审计。
- 必须以 `lanqiao` 用户运行重置，避免数据库文件属主变成 root。
- 登录失败 5 次锁 60 秒（逐次退避）；重启控制面可清空限流状态。

## 5. 域名 / HTTPS 变更

- 启用：`bash /opt/lanqiao/deploy/setup-https.sh --email you@example.com --panel-domain frp.example.com --tunnel-domain example.com --force`。
- 它在 80 被占用时自动退化为 443-only；并在 DB settings 里把 `panel_url`、`domain`、`domain_ready` 写好。
- 平台子域后缀 = `LQ_DOMAIN`（settings.domain）= frps 的 `subDomainHost`。换域名时三处要一致（可用 setup-https）。
- 根域名列表（映射下拉用）在「设置 → 可选根域名」维护，存 `settings.root_domains`（JSON 数组，默认 `[domain]`）。
- 新域名需要 DNS A 记录指向本机；Caddy 首次访问按需签发证书；续期自动。

## 6. 观测与告警（无外部依赖）

- 面板「总览」每 10 秒刷新：在线隧道/映射、连接数、今日流量、24h/7d/30d 曲线、主机 CPU/内存/磁盘、最近动态。
- 状态判定：控制面每 5 秒轮询 frps Admin API；超过 10 秒未成功 → 显示「数据延迟」（unknown）而不是误报离线。
- 流量统计：每 5 秒采集一次规则级 `todayTrafficIn/Out` 增量，写入 SQLite 小时桶；frps 重启/跨天时计数回退按当前值处理。
- 事件：节点/映射上下线写入 `events`；管理员操作写 `audit`。

主机指标：`/proc/loadavg`、`/proc/meminfo`、`/proc/stat`、`statfs`；Windows 开发环境降级为 0。

## 7. 资源

| 进程 | 常驻 RSS（实测 2C2G） | systemd 限额 |
| --- | --- | --- |
| `lanqiao` | ~10–20 MB | MemoryMax 160M，CPUQuota 100% |
| `frps` | ~20 MB | MemoryMax 120M，CPUQuota 120% |
| `caddy` | ~47–70 MB | — |

均以 `lanqiao` 低权限用户运行（控制面/frps），开启 `NoNewPrivileges`、`ProtectSystem=strict` 等加固。
`LimitNOFILE=65536`；`log` 输出到 journald。用 `journalctl --vacuum-size=100M` 控制日志体积。

## 8. 常见事件与处理

| 事件 | 处理 |
| --- | --- |
| frps 被升级/重装覆盖 `subDomainHost` | `install.sh` 会沿用已有 `LQ_DOMAIN`；确认 `/etc/lanqiao/frps.toml` 的 `subDomainHost` 与 settings.domain 一致 |
| 证书到期/续期失败 | `journalctl -u caddy \| grep -i error`；确认 443 可达、DNS 仍指向本机；`systemctl restart caddy` |
| 修改 `LQ_ADDR` 为 127.0.0.1 | 面板只能通过 Caddy 访问；必要时改回 `0.0.0.0:8088` |
| 新增端口冲突 7000/17500/18080/8088 | `ss -lntp \| grep :端口`；`deploy/install.sh` 会拒绝并提示 |
| 想迁移服务器 | 备份 DB + `/etc/lanqiao` + `/opt/lanqiao/bin`、`web`；新机上 `install.sh` 后替换 data 并重启 |

## 9. 日志与审计

- `/api/activity` 返回审计（类别 `tunnel|node|gateway|auth|system`，按时间倒序）。
- 事件在 `events` 表；样本在 `samples` 表（小时桶，按规则 ID）。
- 前端「动态」页支持分类筛选、搜索、自动刷新（15 秒）。

## 10. 回滚与卸载

见 [DEPLOY.md](DEPLOY.md) 第 5 节：`deploy/rollback.sh`、`upgrade.sh`、`uninstall.sh`。
