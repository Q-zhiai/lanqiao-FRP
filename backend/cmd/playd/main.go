// 岚桥联机（lanqiao-play）服务端：账号（邮箱注册）/ 好友 / 房间 / WebSocket 信令 / 房间流量中转 /
// 客户端更新分发与推送 / 内嵌 Web 管理端。
//
// 默认监听 127.0.0.1:18090，由 Caddy（play.example.com）反向代理提供 HTTPS 与 WSS。
package main

import (
	"context"
	"errors"
	"flag"
	"log/slog"
	"net/http"
	"os"
	"os/signal"
	"strconv"
	"syscall"
	"time"

	"lanqiao/internal/play"
)

func envOr(key, def string) string {
	if v := os.Getenv(key); v != "" {
		return v
	}
	return def
}

func envInt(key string, def int) int {
	if v := envOr(key, ""); v != "" {
		if n, err := strconv.Atoi(v); err == nil {
			return n
		}
	}
	return def
}

func main() {
	addr := flag.String("addr", envOr("PLAY_ADDR", "127.0.0.1:18090"), "监听地址（覆盖 PLAY_ADDR）")
	dataDir := flag.String("data-dir", envOr("PLAY_DATA_DIR", "./play-data"), "数据目录（覆盖 PLAY_DATA_DIR）")
	flag.Parse()

	port, _ := strconv.Atoi(envOr("PLAY_SMTP_PORT", "465"))
	logger := slog.New(slog.NewTextHandler(os.Stdout, &slog.HandlerOptions{Level: slog.LevelInfo}))
	cfg := play.Config{
		Addr:          *addr,
		DataDir:       *dataDir,
		PublicURL:     envOr("PLAY_PUBLIC_URL", "https://play.example.com"),
		AdminPassword: envOr("PLAY_ADMIN_PASSWORD", ""),
		AdminPath:     envOr("PLAY_ADMIN_PATH", ""),
		PanelURL:      envOr("PLAY_PANEL_URL", ""),
		InviteCode:     envOr("PLAY_INVITE_CODE", ""),
		FrpToken:       envOr("PLAY_FRP_TOKEN", ""),
		FrpServerAddr:  envOr("PLAY_FRP_SERVER_ADDR", "frp.example.com"),
		FrpServerPort:  envInt("PLAY_FRP_SERVER_PORT", 7000),
		FrpRootDomain:  envOr("PLAY_FRP_ROOT_DOMAIN", ""),
		FrpNodeName:    envOr("PLAY_FRP_NODE_NAME", "主节点"),
		PanelInternalURL: envOr("PLAY_PANEL_INTERNAL_URL", ""),
		FrpAdminURL:    envOr("PLAY_FRP_ADMIN_URL", ""),
		FrpAdminUser:   envOr("PLAY_FRP_ADMIN_USER", ""),
		FrpAdminPass:   envOr("PLAY_FRP_ADMIN_PASS", ""),
		GitHubURL:       envOr("PLAY_GITHUB_URL", ""),
		GitHubMirrorURL: envOr("PLAY_GITHUB_MIRROR_URL", ""),
		QQCookie:       envOr("PLAY_QQ_COOKIE", ""),
		SMTP: play.SMTPConfig{
			Host: envOr("PLAY_SMTP_HOST", ""),
			Port: port,
			User: envOr("PLAY_SMTP_USER", ""),
			Pass: envOr("PLAY_SMTP_PASS", ""),
			From: envOr("PLAY_SMTP_FROM", ""),
			Mode: envOr("PLAY_SMTP_MODE", "ssl"),
		},
		Logger: logger,
	}
	srv, err := play.New(cfg)
	if err != nil {
		logger.Error("初始化失败", "err", err)
		os.Exit(1)
	}
	defer srv.Close()
	httpSrv := &http.Server{Addr: cfg.Addr, Handler: srv.Handler(), ReadHeaderTimeout: 10 * time.Second}

	go func() {
		logger.Info("lanqiao-play 启动", "addr", cfg.Addr, "data", cfg.DataDir, "smtp", cfg.SMTP.Enabled())
		if err := httpSrv.ListenAndServe(); err != nil && !errors.Is(err, http.ErrServerClosed) {
			logger.Error("HTTP 服务退出", "err", err)
			os.Exit(1)
		}
	}()

	ch := make(chan os.Signal, 1)
	signal.Notify(ch, syscall.SIGINT, syscall.SIGTERM)
	<-ch
	ctx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
	defer cancel()
	_ = httpSrv.Shutdown(ctx)
}
