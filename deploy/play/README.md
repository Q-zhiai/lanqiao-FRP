# deploy/play —— 联机服务端（playd）反穿部署

`install-play-behind-frp.sh`：给**没有公网 IP 的家里 / 内网 Ubuntu** 一键装 `playd` + `frpc`，把用户端域名反穿到云上 `frps`（7000）。

```bash
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/deploy/play/install-play-behind-frp.sh | sudo bash -s -- \
  --domain play.example.com --panel https://panel.example.com \
  --token '<LQ_FRPS_TOKEN>' --admin-password '<联机管理密码>'
```

脚本完成后会打印**云服务器上还要做的 2 步**（Caddy 的 play 站点块上游改 `127.0.0.1:18080` + `LQ_PLAY_ADMIN_URL` 改 `https://play.example.com`）。

有公网 IP 的机器请用仓库根目录的 `install-play.sh`（同一台或独立服务器都行）。

完整说明见 [docs/DEPLOY.md](../../docs/DEPLOY.md) 第 2、3 节。
