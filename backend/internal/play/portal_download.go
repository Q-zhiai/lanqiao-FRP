package play

import (
	"net/http"
	"os"
	"path/filepath"
)

// handleDownload：一键下载最新客户端（单文件 exe）。
// 若 updates 目录里有 LanqiaoPlay.exe 就直接发 exe（attachment）；否则 302 到最新更新包。
func (s *Server) handleDownload(w http.ResponseWriter, r *http.Request) {
	exe := filepath.Join(s.cfg.DataDir, "updates", "LanqiaoPlay.exe")
	if fi, err := os.Stat(exe); err == nil && !fi.IsDir() {
		w.Header().Set("Cache-Control", "no-store")
		w.Header().Set("Content-Disposition", `attachment; filename="LanqiaoPlay.exe"`)
		http.ServeFile(w, r, exe)
		return
	}
	if u, _ := s.latestUpdate(); u != nil && u.URL != "" {
		http.Redirect(w, r, u.URL, http.StatusFound)
		return
	}
	writeError(w, 404, "not found")
}
