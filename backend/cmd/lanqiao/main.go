package main

import (
	"context"
	"crypto/rand"
	"flag"
	"fmt"
	"io"
	"log/slog"
	"net/http"
	"os"
	"os/signal"
	"path/filepath"
	"strconv"
	"strings"
	"syscall"
	"time"

	"golang.org/x/crypto/bcrypt"

	"lanqiao/internal/api"
	"lanqiao/internal/frps"
	"lanqiao/internal/host"
	"lanqiao/internal/store"
)

func main() {
	if err := run(); err != nil {
		fmt.Fprintln(os.Stderr, "lanqiao:", err)
		os.Exit(1)
	}
}

func run() error {
	// Flags (override env).
	addrFlag := flag.String("addr", "", "监听地址（覆盖 LQ_ADDR）")
	dataDirFlag := flag.String("data-dir", "", "数据目录（覆盖 LQ_DATA_DIR）")
	webDirFlag := flag.String("web-dir", "", "前端 dist 目录（覆盖 LQ_WEB_DIR）")
	resetPasswordFlag := flag.Bool("reset-password", false, "重置管理员密码后退出（不启动服务）")
	newPasswordFlag := flag.String("password", "", "配合 -reset-password：新密码；省略时依次读取 LQ_NEW_ADMIN_PASSWORD、stdin")
	flag.Parse()

	logLevel := slog.LevelInfo
	if envBool("DEBUG") {
		logLevel = slog.LevelDebug
	}
	logger := slog.New(slog.NewTextHandler(os.Stdout, &slog.HandlerOptions{Level: logLevel}))
	slog.SetDefault(logger)

	cfg := api.Config{
		Addr:              envFirst("LQ_ADDR", "LQ_LISTEN_ADDR", "127.0.0.1:8088"),
		DataDir:           envOr("LQ_DATA_DIR", "./data"),
		WebDir:            envOr("LQ_WEB_DIR", ""),
		Demo:              envBool("LQ_DEMO"),
		PublicHost:        envOr("LQ_PUBLIC_HOST", "127.0.0.1"),
		PanelURL:          envOr("LQ_PANEL_URL", ""),
		Domain:            envOr("LQ_DOMAIN", "frp.example.com"),
		DomainReady:       envBool("LQ_DOMAIN_READY"),
		ClientDownloadURL: envFirst("LQ_CLIENT_DOWNLOAD_URL", "LQ_FRPC_DOWNLOAD_URL", ""),
		ServerTimezone:    envOr("LQ_SERVER_TIMEZONE", "Asia/Shanghai"),
		PlayAdminURL:      envOr("LQ_PLAY_ADMIN_URL", "http://127.0.0.1:18090"),
		PlayAdminPassword: envOr("LQ_PLAY_ADMIN_PASSWORD", ""),
		StudioDir:         envOr("LQ_STUDIO_DIR", "/opt/wwwroot/studio"),
		MCPToken:          envOr("LQ_MCP_TOKEN", ""),
		AdminPassword:     envOr("LQ_ADMIN_PASSWORD", ""),
		FrpsAPIURL:        envOr("LQ_FRPS_API_URL", "http://127.0.0.1:17500"),
		FrpsAPIUser:       envOr("LQ_FRPS_API_USER", ""),
		FrpsAPIPassword:   envOr("LQ_FRPS_API_PASSWORD", ""),
		FrpsToken:         envOr("LQ_FRPS_TOKEN", ""),
		FrpsServerPort:    envInt("LQ_FRPS_SERVER_PORT", 7000),
		Logger:            logger,
	}
	if *addrFlag != "" {
		cfg.Addr = *addrFlag
	}
	if *dataDirFlag != "" {
		cfg.DataDir = *dataDirFlag
	}
	if *webDirFlag != "" {
		cfg.WebDir = *webDirFlag
	}

	// Optionally read frps admin creds/token from an frps.toml (LQ_FRPS_CONFIG).
	if p := envOr("LQ_FRPS_CONFIG", ""); p != "" {
		u, pw, tok := parseFrpsConfig(p)
		if cfg.FrpsAPIUser == "" {
			cfg.FrpsAPIUser = u
		}
		if cfg.FrpsAPIPassword == "" {
			cfg.FrpsAPIPassword = pw
		}
		if cfg.FrpsToken == "" {
			cfg.FrpsToken = tok
		}
	}
	if cfg.FrpsAPIUser == "" {
		cfg.FrpsAPIUser = "admin"
	}

	st, err := store.Open(cfg.DataDir)
	if err != nil {
		return err
	}
	defer st.Close()

	// Seed settings defaults.
	dr := "false"
	if cfg.DomainReady {
		dr = "true"
	}
	if err := st.SeedSettings(map[string]string{
		"public_host":         cfg.PublicHost,
		"panel_url":           cfg.PanelURL,
		"domain":              cfg.Domain,
		"domain_ready":        dr,
		"client_download_url": cfg.ClientDownloadURL,
		"server_timezone":     cfg.ServerTimezone,
	}); err != nil {
		return err
	}

	// Initialize admin if missing.
	if err := ensureAdmin(st, cfg, logger); err != nil {
		return err
	}

	// -reset-password: 重置管理员密码后直接退出，不启动服务。
	if *resetPasswordFlag {
		pw, err := resolveNewPassword(*newPasswordFlag)
		if err != nil {
			return err
		}
		if err := resetAdminPassword(st, pw); err != nil {
			return err
		}
		fmt.Fprintln(os.Stdout, "管理员密码已重置，请用新密码登录面板。")
		return nil
	}

	frpsClient := frps.NewClient(cfg.FrpsAPIURL, cfg.FrpsAPIUser, cfg.FrpsAPIPassword)
	poller := frps.NewPoller(frpsClient, st)

	srv := api.NewServer(cfg, st, poller)
	srv.StartNodeProbes()

	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()

	go poller.Run(ctx)
	host.StartSampler(ctx.Done())

	httpSrv := &http.Server{
		Addr:              cfg.Addr,
		Handler:           srv.Routes(),
		ReadHeaderTimeout: 10 * time.Second,
		ReadTimeout:       30 * time.Second,
		WriteTimeout:      30 * time.Second,
		IdleTimeout:       60 * time.Second,
	}

	errCh := make(chan error, 1)
	go func() {
		logger.Info("lanqiao 控制面启动", "addr", cfg.Addr, "data", st.DBPath(), "demo", cfg.Demo)
		if err := httpSrv.ListenAndServe(); err != nil && err != http.ErrServerClosed {
			errCh <- err
		}
	}()

	sigCh := make(chan os.Signal, 1)
	signal.Notify(sigCh, os.Interrupt, syscall.SIGTERM)

	select {
	case sig := <-sigCh:
		logger.Info("收到信号，正在退出", "signal", sig.String())
	case err := <-errCh:
		return err
	}

	shutdownCtx, shutdownCancel := context.WithTimeout(context.Background(), 5*time.Second)
	defer shutdownCancel()
	_ = httpSrv.Shutdown(shutdownCtx)
	return nil
}

func ensureAdmin(st *store.Store, cfg api.Config, logger *slog.Logger) error {
	if _, err := st.GetAdminHash(); err == nil {
		return nil // admin already exists
	}
	pw := cfg.AdminPassword
	if pw == "" && cfg.Demo {
		// Demo/local development only: fixed default password (contract §8).
		pw = "lanqiao-demo"
		logger.Info("演示模式：使用默认管理员密码 lanqiao-demo")
	}
	if pw == "" {
		pw = randomPassword(16)
		path := filepath.Join(cfg.DataDir, "initial-admin.txt")
		if err := os.WriteFile(path, []byte(pw+"\n"), 0o600); err != nil {
			return fmt.Errorf("写入初始管理员密码失败: %w", err)
		}
		logger.Info("已生成随机初始管理员密码", "path", path)
	} else if cfg.AdminPassword != "" {
		logger.Info("使用 LQ_ADMIN_PASSWORD 初始化管理员")
	}
	hash, err := bcrypt.GenerateFromPassword([]byte(pw), 10)
	if err != nil {
		return fmt.Errorf("生成管理员密码哈希失败: %w", err)
	}
	if err := st.SetAdminHash(string(hash)); err != nil {
		return fmt.Errorf("保存管理员失败: %w", err)
	}
	return nil
}

func randomPassword(n int) string {
	const chars = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789"
	b := make([]byte, n)
	_, _ = rand.Read(b)
	for i := range b {
		b[i] = chars[int(b[i])%len(chars)]
	}
	return string(b)
}

// resolveNewPassword 依次从 -password、LQ_NEW_ADMIN_PASSWORD、stdin 读取新密码。
// 推荐用 stdin（printf '%s' '新密码' | lanqiao -reset-password），避免密码进入 ps/历史记录。
func resolveNewPassword(flagValue string) (string, error) {
	pw := flagValue
	if pw == "" {
		pw = envOr("LQ_NEW_ADMIN_PASSWORD", "")
	}
	if pw == "" {
		data, err := io.ReadAll(io.LimitReader(os.Stdin, 4096))
		if err != nil {
			return "", fmt.Errorf("读取新密码失败: %w", err)
		}
		pw = strings.TrimRight(string(data), "\r\n")
	}
	if len(pw) < 8 || len(pw) > 128 {
		return "", fmt.Errorf("新密码长度需在 8–128 字符之间（当前 %d）", len(pw))
	}
	return pw, nil
}

// resetAdminPassword 覆盖数据库中管理员密码的 bcrypt 哈希。
func resetAdminPassword(st *store.Store, pw string) error {
	if _, err := st.GetAdminHash(); err != nil {
		return fmt.Errorf("读取现有管理员失败（数据库里还没有 admin，请先正常启动一次）: %w", err)
	}
	hash, err := bcrypt.GenerateFromPassword([]byte(pw), 10)
	if err != nil {
		return fmt.Errorf("生成密码哈希失败: %w", err)
	}
	if err := st.SetAdminHash(string(hash)); err != nil {
		return fmt.Errorf("保存新密码失败: %w", err)
	}
	_ = st.CreateAudit("auth", "reset_password", "admin", "通过命令行重置管理员密码", "root")
	return nil
}

// parseFrpsConfig extracts admin credentials and token from an frps.toml.
func parseFrpsConfig(path string) (user, password, token string) {
	data, err := os.ReadFile(path)
	if err != nil {
		return
	}
	for _, line := range strings.Split(string(data), "\n") {
		line = strings.TrimSpace(line)
		if i := strings.Index(line, "#"); i >= 0 {
			line = strings.TrimSpace(line[:i])
		}
		eq := strings.Index(line, "=")
		if eq < 0 {
			continue
		}
		k := strings.TrimSpace(line[:eq])
		v := strings.TrimSpace(line[eq+1:])
		v = strings.Trim(v, `"'`)
		switch k {
		case "auth.token":
			token = v
		case "webServer.user":
			user = v
		case "webServer.password":
			password = v
		}
	}
	return
}

func envOr(key, def string) string {
	if v := os.Getenv(key); v != "" {
		return v
	}
	return def
}

func envFirst(keys ...string) string {
	for _, k := range keys {
		if v := os.Getenv(k); v != "" {
			return v
		}
	}
	return ""
}

func envBool(key string) bool {
	v := strings.TrimSpace(os.Getenv(key))
	switch strings.ToLower(v) {
	case "1", "true", "yes", "on":
		return true
	}
	return false
}

func envInt(key string, def int) int {
	v := strings.TrimSpace(os.Getenv(key))
	if v == "" {
		return def
	}
	n, err := strconv.Atoi(v)
	if err != nil {
		return def
	}
	return n
}
