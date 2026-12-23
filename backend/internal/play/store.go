package play

import (
	"crypto/rand"
	"database/sql"
	"encoding/hex"
	"os"
	"path/filepath"
	"strings"
	"time"

	_ "modernc.org/sqlite"
)

// Store 是联机服务（lanqiao-play）的 SQLite 存储：账号 / 好友 / 房间 / 邮箱验证码 / 客户端更新。
type Store struct {
	db  *sql.DB
	dir string
}

func OpenStore(dir string) (*Store, error) {
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return nil, err
	}
	dsn := "file:" + filepath.Join(dir, "play.db") + "?_pragma=busy_timeout(5000)&_pragma=journal_mode(WAL)&_pragma=foreign_keys(1)"
	db, err := sql.Open("sqlite", dsn)
	if err != nil {
		return nil, err
	}
	db.SetMaxOpenConns(1)
	s := &Store{db: db, dir: dir}
	if err := s.migrate(); err != nil {
		db.Close()
		return nil, err
	}
	return s, nil
}

func (s *Store) Close() error { return s.db.Close() }

func (s *Store) migrate() error {
	_, err := s.db.Exec(`
CREATE TABLE IF NOT EXISTS users (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  email TEXT NOT NULL UNIQUE,
  password_hash TEXT NOT NULL,
  nickname TEXT NOT NULL DEFAULT '',
  friend_code TEXT NOT NULL UNIQUE,
  created_at TEXT NOT NULL,
  banned INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS sessions (
  token TEXT PRIMARY KEY,
  user_id INTEGER NOT NULL,
  created_at TEXT NOT NULL,
  expires_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS friend_requests (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  from_id INTEGER NOT NULL,
  to_id INTEGER NOT NULL,
  status TEXT NOT NULL DEFAULT 'pending',
  created_at TEXT NOT NULL,
  UNIQUE(from_id, to_id)
);
CREATE TABLE IF NOT EXISTS friendships (
  user_id INTEGER NOT NULL,
  friend_id INTEGER NOT NULL,
  created_at TEXT NOT NULL,
  PRIMARY KEY(user_id, friend_id)
);
CREATE TABLE IF NOT EXISTS rooms (
  code TEXT PRIMARY KEY,
  host_id INTEGER NOT NULL,
  name TEXT NOT NULL,
  game TEXT NOT NULL DEFAULT 'minecraft-java',
  max_players INTEGER NOT NULL DEFAULT 8,
  created_at TEXT NOT NULL,
  closed INTEGER NOT NULL DEFAULT 0,
  closed_at TEXT NOT NULL DEFAULT ''
);
CREATE TABLE IF NOT EXISTS room_members (
  room_code TEXT NOT NULL,
  user_id INTEGER NOT NULL,
  joined_at TEXT NOT NULL,
  PRIMARY KEY(room_code, user_id)
);
CREATE TABLE IF NOT EXISTS email_codes (
  email TEXT PRIMARY KEY,
  code TEXT NOT NULL,
  expires_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS updates (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  version TEXT NOT NULL,
  file_name TEXT NOT NULL,
  size INTEGER NOT NULL DEFAULT 0,
  sha256 TEXT NOT NULL DEFAULT '',
  notes TEXT NOT NULL DEFAULT '',
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS usage (
  user_id INTEGER PRIMARY KEY,
  last_seen TEXT NOT NULL DEFAULT '',
  connections INTEGER NOT NULL DEFAULT 0,
  connections_served INTEGER NOT NULL DEFAULT 0,
  bytes_up INTEGER NOT NULL DEFAULT 0,
  bytes_down INTEGER NOT NULL DEFAULT 0,
  bytes_served INTEGER NOT NULL DEFAULT 0,
  updated_at TEXT NOT NULL DEFAULT ''
);
CREATE TABLE IF NOT EXISTS user_profiles (
  user_id INTEGER PRIMARY KEY,
  bio TEXT NOT NULL DEFAULT '',
  avatar TEXT NOT NULL DEFAULT '',
  updated_at TEXT NOT NULL DEFAULT ''
);
CREATE TABLE IF NOT EXISTS frp_tunnels (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  user_id INTEGER NOT NULL,
  name TEXT NOT NULL,
  node TEXT NOT NULL DEFAULT '',
  created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS frp_rules (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  tunnel_id INTEGER NOT NULL,
  user_id INTEGER NOT NULL,
  type TEXT NOT NULL,
  name TEXT NOT NULL,
  local_ip TEXT NOT NULL DEFAULT '127.0.0.1',
  local_port INTEGER NOT NULL,
  remote_port INTEGER NOT NULL DEFAULT 0,
  domain TEXT NOT NULL DEFAULT '',
  created_at TEXT NOT NULL
);
`)
	return err
}

func nowISO() string { return time.Now().UTC().Format(time.RFC3339) }

func randHex(n int) string {
	b := make([]byte, n)
	_, _ = rand.Read(b)
	return hex.EncodeToString(b)
}

// randCode 生成 n 位大写字母数字（去掉易混字符 0/O/1/I）。
func randCode(n int) string {
	const alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"
	b := make([]byte, n)
	rb := make([]byte, n)
	_, _ = rand.Read(rb)
	for i := 0; i < n; i++ {
		b[i] = alphabet[int(rb[i])%len(alphabet)]
	}
	return string(b)
}

func normalizeEmail(v string) string { return strings.ToLower(strings.TrimSpace(v)) }

// User 是返回给客户端/管理端的用户视图（不含密码哈希）。
type User struct {
	ID         int64  `json:"id"`
	Email      string `json:"email"`
	Nickname   string `json:"nickname"`
	FriendCode string `json:"friend_code"`
	CreatedAt  string `json:"created_at"`
	Banned     bool   `json:"banned"`
}

const userCols = `id, email, nickname, friend_code, created_at, banned`

func scanUser(sc interface{ Scan(...any) error }) (*User, error) {
	var u User
	var banned int
	if err := sc.Scan(&u.ID, &u.Email, &u.Nickname, &u.FriendCode, &u.CreatedAt, &banned); err != nil {
		return nil, err
	}
	u.Banned = banned != 0
	return &u, nil
}

func (s *Store) UserByID(id int64) (*User, error) {
	return scanUser(s.db.QueryRow(`SELECT `+userCols+` FROM users WHERE id=?`, id))
}

func (s *Store) UserByEmail(email string) (*User, error) {
	return scanUser(s.db.QueryRow(`SELECT `+userCols+` FROM users WHERE email=?`, normalizeEmail(email)))
}

func (s *Store) UserByFriendCode(code string) (*User, error) {
	return scanUser(s.db.QueryRow(`SELECT `+userCols+` FROM users WHERE friend_code=?`, strings.ToUpper(strings.TrimSpace(code))))
}

// CreateUser inserts a user with a unique friend code and returns it.
func (s *Store) CreateUser(email, passwordHash, nickname string) (*User, error) {
	email = normalizeEmail(email)
	if nickname == "" {
		if i := strings.IndexByte(email, '@'); i > 0 {
			nickname = email[:i]
		} else {
			nickname = "玩家"
		}
	}
	for i := 0; i < 8; i++ {
		code := randCode(6)
		res, err := s.db.Exec(`INSERT INTO users(email,password_hash,nickname,friend_code,created_at) VALUES(?,?,?,?,?)`,
			email, passwordHash, nickname, code, nowISO())
		if err != nil {
			if strings.Contains(strings.ToLower(err.Error()), "unique") {
				continue // friend_code（极低概率）或 email 冲突：由调用方区分
			}
			return nil, err
		}
		id, _ := res.LastInsertId()
		return s.UserByID(id)
	}
	return nil, sql.ErrConnDone
}

func (s *Store) PasswordHashByEmail(email string) (id int64, hash string, banned bool, err error) {
	var b int
	err = s.db.QueryRow(`SELECT id, password_hash, banned FROM users WHERE email=?`, normalizeEmail(email)).Scan(&id, &hash, &b)
	return id, hash, b != 0, err
}

func (s *Store) CreateSession(token string, userID int64, ttl time.Duration) error {
	now := time.Now().UTC()
	_, err := s.db.Exec(`INSERT INTO sessions(token,user_id,created_at,expires_at) VALUES(?,?,?,?)`,
		token, userID, now.Format(time.RFC3339), now.Add(ttl).Format(time.RFC3339))
	return err
}

func (s *Store) UserBySession(token string) (*User, error) {
	var uid int64
	var exp string
	if err := s.db.QueryRow(`SELECT user_id, expires_at FROM sessions WHERE token=?`, token).Scan(&uid, &exp); err != nil {
		return nil, err
	}
	if t, err := time.Parse(time.RFC3339, exp); err != nil || time.Now().After(t) {
		_, _ = s.db.Exec(`DELETE FROM sessions WHERE token=?`, token)
		return nil, sql.ErrNoRows
	}
	return s.UserByID(uid)
}

func (s *Store) DeleteSession(token string) error {
	_, err := s.db.Exec(`DELETE FROM sessions WHERE token=?`, token)
	return err
}

// AreFriends reports whether a and b are accepted friends.
func (s *Store) AreFriends(a, b int64) bool {
	var x int
	if err := s.db.QueryRow(`SELECT 1 FROM friendships WHERE user_id=? AND friend_id=?`, a, b).Scan(&x); err != nil {
		return false
	}
	return true
}

func (s *Store) FriendsOf(uid int64) ([]*User, error) {
	rows, err := s.db.Query(`SELECT u.id,u.email,u.nickname,u.friend_code,u.created_at,u.banned FROM friendships f JOIN users u ON u.id=f.friend_id WHERE f.user_id=? ORDER BY u.id`, uid)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	var out []*User
	for rows.Next() {
		u, err := scanUser(rows)
		if err != nil {
			return nil, err
		}
		out = append(out, u)
	}
	return out, nil
}

func (s *Store) DeleteFriend(a, b int64) error {
	_, err := s.db.Exec(`DELETE FROM friendships WHERE (user_id=? AND friend_id=?) OR (user_id=? AND friend_id=?)`, a, b, b, a)
	return err
}

// PendingFriendRequests returns incoming (to uid) and outgoing (from uid) pending requests.
func (s *Store) PendingFriendRequests(uid int64) (incoming, outgoing []map[string]any, err error) {
	rows, err := s.db.Query(`SELECT r.id, r.created_at, u.id, u.email, u.nickname, u.friend_code FROM friend_requests r JOIN users u ON u.id=r.from_id WHERE r.to_id=? AND r.status='pending' ORDER BY r.id`, uid)
	if err != nil {
		return nil, nil, err
	}
	for rows.Next() {
		var rid int64
		var ts, email, nick, code string
		var uid2 int64
		if err := rows.Scan(&rid, &ts, &uid2, &email, &nick, &code); err == nil {
			incoming = append(incoming, map[string]any{"request_id": rid, "created_at": ts, "user": map[string]any{"id": uid2, "email": email, "nickname": nick, "friend_code": code}})
		}
	}
	rows.Close()
	rows, err = s.db.Query(`SELECT r.id, r.created_at, u.id, u.email, u.nickname, u.friend_code FROM friend_requests r JOIN users u ON u.id=r.to_id WHERE r.from_id=? AND r.status='pending' ORDER BY r.id`, uid)
	if err != nil {
		return nil, nil, err
	}
	for rows.Next() {
		var rid int64
		var ts, email, nick, code string
		var uid2 int64
		if err := rows.Scan(&rid, &ts, &uid2, &email, &nick, &code); err == nil {
			outgoing = append(outgoing, map[string]any{"request_id": rid, "created_at": ts, "user": map[string]any{"id": uid2, "email": email, "nickname": nick, "friend_code": code}})
		}
	}
	rows.Close()
	return incoming, outgoing, nil
}
