package play

import (
	"net/http"
	"strings"
	"time"
)

// 客户端 ↔ 网页 自动登录打通：一次性授权码（60 秒、单次使用）。
// 流程：
//   A. 网页已登录 → 网页带 token 调 POST /api/auth/one-time-code 拿 code
//      → 打开 lanqiao://auth?code=...&server=... → 客户端 POST /api/auth/exchange {code} 换 token
//   B. 客户端已登录 → 客户端带 token 调 POST /api/auth/one-time-code 拿 code
//      → 打开 https://<play 域名>/auth/bridge?code=... → 网页 JS 调 /api/auth/exchange 换 token 写入 localStorage 后跳首页

func (s *Server) ensureOneTimeTable() {
	_, _ = s.store.db.Exec(`CREATE TABLE IF NOT EXISTS auth_one_time (
		code TEXT PRIMARY KEY,
		user_id INTEGER NOT NULL,
		created_at TEXT NOT NULL,
		expires_at TEXT NOT NULL
	)`)
}

type oneTimeRow struct {
	UserID  int64
	Expires time.Time
}

// handleOneTimeCode：POST /api/auth/one-time-code（需要登录态）→ 生成一次性授权码。
func (s *Server) handleOneTimeCode(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	s.ensureOneTimeTable()
	now := time.Now()
	_, _ = s.store.db.Exec(`DELETE FROM auth_one_time WHERE expires_at < ?`, now.UTC().Format(time.RFC3339))
	code := randHex(24) // 48 hex chars
	_, err := s.store.db.Exec(`INSERT INTO auth_one_time(code,user_id,created_at,expires_at) VALUES(?,?,?,?)`,
		code, u.ID, now.UTC().Format(time.RFC3339), now.Add(60*time.Second).UTC().Format(time.RFC3339))
	if err != nil {
		writeError(w, 500, "生成授权码失败")
		return
	}
	writeJSON(w, 200, map[string]any{"code": code, "expires_in": 60, "user_id": u.ID})
}

// handleAuthExchange：POST /api/auth/exchange {code} → 核销一次性码并签发新会话。
func (s *Server) handleAuthExchange(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Code string `json:"code"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	code := strings.TrimSpace(req.Code)
	if code == "" {
		writeError(w, 400, "缺少授权码")
		return
	}
	s.ensureOneTimeTable()
	var uid int64
	var expStr string
	err := s.store.db.QueryRow(`SELECT user_id,expires_at FROM auth_one_time WHERE code=?`, code).Scan(&uid, &expStr)
	if err != nil {
		writeError(w, 400, "授权码无效或已使用")
		return
	}
	exp, perr := time.Parse(time.RFC3339, expStr)
	if perr != nil || time.Now().After(exp) {
		_, _ = s.store.db.Exec(`DELETE FROM auth_one_time WHERE code=?`, code)
		writeError(w, 400, "授权码已过期，请重新获取")
		return
	}
	// 一次性：先删再用（并发下只有删除成功的一方有效）
	res, derr := s.store.db.Exec(`DELETE FROM auth_one_time WHERE code=?`, code)
	if derr != nil {
		writeError(w, 500, "内部错误")
		return
	}
	if n, _ := res.RowsAffected(); n == 0 {
		writeError(w, 400, "授权码无效或已使用")
		return
	}
	u, uerr := s.store.UserByID(uid)
	if uerr != nil || u == nil {
		writeError(w, 404, "账号不存在")
		return
	}
	if u.Banned {
		writeError(w, 403, "账号已被封禁")
		return
	}
	tok := s.newSession(u.ID)
	s.store.TouchUser(u.ID)
	writeJSON(w, 200, map[string]any{"token": tok, "user": u})
}

// handleAuthBridgePage：GET /auth/bridge?code=... —— 浏览器一次性自动登录落地页。
func (s *Server) handleAuthBridgePage(w http.ResponseWriter, r *http.Request) {
	w.Header().Set("Content-Type", "text/html; charset=utf-8")
	w.Header().Set("Cache-Control", "no-store")
	w.Header().Set("Referrer-Policy", "no-referrer")
	_, _ = w.Write([]byte(authBridgeHTML))
}

const authBridgeHTML = `<!doctype html>
<html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>岚桥 · 正在自动登录</title>
<style>
body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#FFFDF7;font-family:"Microsoft YaHei UI",sans-serif;color:#153A2E}
.box{background:#fff;border:2px dashed #FF9EC4;border-radius:22px;padding:26px 30px;text-align:center;box-shadow:0 10px 24px rgba(255,158,196,.25)}
h1{font-size:18px;margin:0 0 8px;color:#0B7A56}
p{font-size:13px;color:#67857A;margin:6px 0}
a{color:#FF76A8;font-weight:700;text-decoration:none}
</style></head>
<body><div class="box"><h1>岚桥 · 正在自动登录…</h1><p id="s">请稍候</p><p><a href="/">返回首页</a></p></div>
<script>
(function(){var c=new URLSearchParams(location.search).get('code')||'';var s=document.getElementById('s');
if(!c){s.textContent='缺少授权码，请从客户端重新打开';return;}
fetch('/api/auth/exchange',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({code:c})})
 .then(function(r){return r.json();})
 .then(function(d){ if(d&&d.token){try{localStorage.setItem('lq_user_token',d.token);}catch(e){} location.replace('/'); } else { s.textContent=(d&&(d.error||d.message))||'授权码无效或已过期'; } })
 .catch(function(){ s.textContent='网络错误，请重试'; });
})();
</script></body></html>
`

