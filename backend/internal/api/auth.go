package api

import (
	"crypto/rand"
	"crypto/subtle"
	"encoding/hex"
	"net/http"
	"strings"
	"sync"
	"time"

	"golang.org/x/crypto/bcrypt"
)

const (
	sessionCookie = "lq_session"
	sessionTTL    = 12 * time.Hour
)

type session struct {
	username string
	expires  time.Time
}

type sessionManager struct {
	mu       sync.Mutex
	sessions map[string]session
}

func newSessionManager() *sessionManager {
	return &sessionManager{sessions: map[string]session{}}
}

func (sm *sessionManager) create(username string) string {
	buf := make([]byte, 32)
	_, _ = rand.Read(buf)
	token := hex.EncodeToString(buf)
	sm.mu.Lock()
	defer sm.mu.Unlock()
	sm.sessions[token] = session{username: username, expires: time.Now().Add(sessionTTL)}
	// opportunistically purge expired sessions
	for k, s := range sm.sessions {
		if time.Now().After(s.expires) {
			delete(sm.sessions, k)
		}
	}
	return token
}

func (sm *sessionManager) validate(token string) (string, bool) {
	if token == "" {
		return "", false
	}
	sm.mu.Lock()
	defer sm.mu.Unlock()
	s, ok := sm.sessions[token]
	if !ok || time.Now().After(s.expires) {
		if ok {
			delete(sm.sessions, token)
		}
		return "", false
	}
	return s.username, true
}

func (sm *sessionManager) delete(token string) {
	sm.mu.Lock()
	defer sm.mu.Unlock()
	delete(sm.sessions, token)
}

type failState struct {
	count       int
	lockedUntil time.Time
}

type loginLimiter struct {
	mu    sync.Mutex
	fails map[string]*failState
}

func newLoginLimiter() *loginLimiter {
	return &loginLimiter{fails: map[string]*failState{}}
}

// locked returns a human-readable message if the IP is currently locked.
func (l *loginLimiter) locked(ip string) (string, bool) {
	l.mu.Lock()
	defer l.mu.Unlock()
	fs, ok := l.fails[ip]
	if !ok {
		return "", false
	}
	if time.Now().Before(fs.lockedUntil) {
		remain := int(fs.lockedUntil.Sub(time.Now()).Seconds()) + 1
		return "登录失败次数过多，请 " + itoa(remain) + " 秒后再试", true
	}
	return "", false
}

func (l *loginLimiter) recordFail(ip string) {
	l.mu.Lock()
	defer l.mu.Unlock()
	fs, ok := l.fails[ip]
	if !ok {
		fs = &failState{}
		l.fails[ip] = fs
	}
	fs.count++
	if fs.count >= 5 {
		// progressive backoff, capped at 1 hour
		mult := fs.count - 4
		if mult > 6 {
			mult = 6
		}
		fs.lockedUntil = time.Now().Add(time.Duration(mult) * 60 * time.Second)
	}
}

func (l *loginLimiter) reset(ip string) {
	l.mu.Lock()
	defer l.mu.Unlock()
	delete(l.fails, ip)
}

func itoa(n int) string {
	if n < 10 {
		return string(rune('0' + n))
	}
	var buf [16]byte
	i := len(buf)
	for n > 0 {
		i--
		buf[i] = byte('0' + n%10)
		n /= 10
	}
	return string(buf[i:])
}

// hashPassword bcrypt-hashes a password with cost 10.
func hashPassword(pw string) (string, error) {
	b, err := bcrypt.GenerateFromPassword([]byte(pw), 10)
	return string(b), err
}

// checkPassword compares a plaintext password against a bcrypt hash.
func checkPassword(hash, pw string) bool {
	if hash == "" || pw == "" {
		return false
	}
	err := bcrypt.CompareHashAndPassword([]byte(hash), []byte(pw))
	return err == nil
}

// constantTimeEqual is used to avoid leaking whether a hash exists.
func constantTimeEqual(a, b string) bool {
	if len(a) != len(b) {
		return false
	}
	return subtle.ConstantTimeCompare([]byte(a), []byte(b)) == 1
}

func setSessionCookie(w http.ResponseWriter, r *http.Request, token string) {
	secure := requestIsHTTPS(r)
	http.SetCookie(w, &http.Cookie{
		Name:     sessionCookie,
		Value:    token,
		Path:     "/",
		HttpOnly: true,
		Secure:   secure,
		SameSite: http.SameSiteLaxMode,
		MaxAge:   int(sessionTTL.Seconds()),
	})
}

func clearSessionCookie(w http.ResponseWriter, r *http.Request) {
	http.SetCookie(w, &http.Cookie{
		Name:     sessionCookie,
		Value:    "",
		Path:     "/",
		HttpOnly: true,
		Secure:   requestIsHTTPS(r),
		SameSite: http.SameSiteLaxMode,
		MaxAge:   -1,
	})
}

func requestIsHTTPS(r *http.Request) bool {
	if r.TLS != nil {
		return true
	}
	proto := r.Header.Get("X-Forwarded-Proto")
	if i := strings.IndexByte(proto, ','); i >= 0 {
		proto = proto[:i]
	}
	return strings.EqualFold(strings.TrimSpace(proto), "https")
}
