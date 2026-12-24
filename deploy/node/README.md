# deploy/node —— FRP 节点接入

节点**不在本地跑安装脚本**：在后台管理端「节点管理 → 添加节点」填公网 IP/端口，后台会生成一条命令，复制到新节点服务器上以 root 运行即可：

```bash
curl -fsSL 'https://panel.example.com/api/node/install.sh?token=<一次性token>' | sudo bash
```

脚本模板（独立可读、可改）在 **`backend/internal/api/node_install.sh.tmpl`**：

- Go 侧：`backend/internal/api/nodes.go` 用 `//go:embed node_install.sh.tmpl` 嵌入，按节点参数替换 `{{ID}} {{TOKEN}} {{CONTROL}} {{FRPS_TOKEN}} {{BIND_PORT}} …` 后下发
- 脚本内容：装 frps v0.72.1（GitHub / ghproxy 兜底）→ 写 `/etc/lanqiao-node/frps.toml` → systemd `lanqiao-frps-node` → ufw 放行 → 回调 `/api/node/register` → 打印云安全组放行清单
- 改模板后重新编译 lanqiao：`cd backend && GOOS=linux GOARCH=amd64 CGO_ENABLED=0 go build -o lanqiao ./cmd/lanqiao`

节点上线后由后台每 15s / 前台每 4s 探测 `bind_port`。详见 [docs/MANUAL-NODE.md](../../docs/MANUAL-NODE.md)。
