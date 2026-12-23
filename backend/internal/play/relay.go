package play

import (
	"encoding/binary"
	"net/http"
	"strings"
	"sync"
	"time"

	"github.com/gorilla/websocket"
)

var upgrader = websocket.Upgrader{
	ReadBufferSize:  32 * 1024,
	WriteBufferSize: 32 * 1024,
	CheckOrigin:     func(r *http.Request) bool { return true }, // token 鉴权，非 Cookie
}

// wsConn 给 gorilla 连接加写锁（gorilla 要求单一并发写者）。
type wsConn struct {
	c  *websocket.Conn
	mu sync.Mutex
}

func (w *wsConn) writeJSON(v any) error {
	w.mu.Lock()
	defer w.mu.Unlock()
	_ = w.c.SetWriteDeadline(time.Now().Add(10 * time.Second))
	return w.c.WriteJSON(v)
}

func (w *wsConn) writeBinary(b []byte) error {
	w.mu.Lock()
	defer w.mu.Unlock()
	_ = w.c.SetWriteDeadline(time.Now().Add(15 * time.Second))
	return w.c.WriteMessage(websocket.BinaryMessage, b)
}

func (w *wsConn) close() { _ = w.c.Close() }

// ---- presence WS（在线状态 / 通知推送）----

func (s *Server) handlePresenceWS(w http.ResponseWriter, r *http.Request) {
	tok := bearer(r)
	u, err := s.store.UserBySession(tok)
	if err != nil || u == nil || u.Banned {
		writeError(w, 401, "未登录")
		return
	}
	c, err := upgrader.Upgrade(w, r, nil)
	if err != nil {
		return
	}
	wc := &wsConn{c: c}
	s.store.TouchUser(u.ID)
	s.mu.Lock()
	if s.presence[u.ID] == nil {
		s.presence[u.ID] = map[*wsConn]bool{}
	}
	s.presence[u.ID][wc] = true
	s.mu.Unlock()
	_ = wc.writeJSON(map[string]any{"t": "hello", "user_id": u.ID})

	if fs, err := s.store.FriendsOf(u.ID); err == nil {
		ids := make([]int64, 0, len(fs))
		for _, f := range fs {
			ids = append(ids, f.ID)
		}
		if len(ids) > 0 {
			s.notifyUsers(ids, map[string]any{"t": "friend_presence", "user_id": u.ID, "online": true})
		}
	}
	for {
		if _, _, err := c.ReadMessage(); err != nil {
			break
		}
	}
	s.mu.Lock()
	if m := s.presence[u.ID]; m != nil {
		delete(m, wc)
		if len(m) == 0 {
			delete(s.presence, u.ID)
		}
	}
	s.mu.Unlock()
	wc.close()
	if fs, err := s.store.FriendsOf(u.ID); err == nil {
		ids := make([]int64, 0, len(fs))
		for _, f := range fs {
			ids = append(ids, f.ID)
		}
		if len(ids) > 0 && !s.presenceIDs()[u.ID] {
			s.notifyUsers(ids, map[string]any{"t": "friend_presence", "user_id": u.ID, "online": false})
		}
	}
}

func (s *Server) notifyUsers(ids []int64, msg any) {
	if len(ids) == 0 {
		return
	}
	s.mu.Lock()
	var conns []*wsConn
	for _, id := range ids {
		for wc := range s.presence[id] {
			conns = append(conns, wc)
		}
	}
	s.mu.Unlock()
	for _, wc := range conns {
		go func(c *wsConn) { _ = c.writeJSON(msg) }(wc)
	}
}

func (s *Server) notifyRoom(code string, msg any) {
	rows, err := s.store.db.Query(`SELECT user_id FROM room_members WHERE room_code=?`, code)
	if err != nil {
		return
	}
	var ids []int64
	for rows.Next() {
		var id int64
		if rows.Scan(&id) == nil {
			ids = append(ids, id)
		}
	}
	rows.Close()
	s.notifyUsers(ids, msg)
}

// ---- relay（房间流量中转）----

type memberState struct {
	conn      *wsConn
	userID    int64
	sids      map[uint32]uint32 // 客户端本地 sid → 全局 gid
	bytesUp   int64
	bytesDown int64
}

type gidRoute struct {
	m   *memberState
	sid uint32
}

type roomRelay struct {
	mu      sync.Mutex
	hostID  int64
	host    *wsConn
	members map[*wsConn]*memberState
	routes  map[uint32]*gidRoute
	nextGID uint32
}

func (s *Server) getRelay(code string) *roomRelay {
	s.relayMu.Lock()
	defer s.relayMu.Unlock()
	rr := s.relays[code]
	if rr == nil {
		rr = &roomRelay{members: map[*wsConn]*memberState{}, routes: map[uint32]*gidRoute{}}
		s.relays[code] = rr
	}
	return rr
}

func (s *Server) handleRelayWS(w http.ResponseWriter, r *http.Request) {
	tok := bearer(r)
	u, err := s.store.UserBySession(tok)
	if err != nil || u == nil || u.Banned {
		writeError(w, 401, "未登录")
		return
	}
	code := strings.ToUpper(strings.TrimSpace(r.URL.Query().Get("room")))
	role := r.URL.Query().Get("role")
	if code == "" || (role != "host" && role != "member") {
		writeError(w, 400, "参数不完整")
		return
	}
	var hostID int64
	var closed int
	if err := s.store.db.QueryRow(`SELECT host_id,closed FROM rooms WHERE code=?`, code).Scan(&hostID, &closed); err != nil || closed != 0 {
		writeError(w, 404, "房间不存在或已关闭")
		return
	}
	if role == "host" && hostID != u.ID {
		writeError(w, 403, "只有房主可以建立中继")
		return
	}
	if role == "member" {
		var x int
		if err := s.store.db.QueryRow(`SELECT 1 FROM room_members WHERE room_code=? AND user_id=?`, code, u.ID).Scan(&x); err != nil {
			writeError(w, 403, "你不在这个房间里")
			return
		}
	}
	c, err := upgrader.Upgrade(w, r, nil)
	if err != nil {
		return
	}
	wc := &wsConn{c: c}
	if role == "host" {
		s.runHostRelay(code, u.ID, wc)
	} else {
		s.runMemberRelay(code, u.ID, wc)
	}
}

func (s *Server) runHostRelay(code string, uid int64, wc *wsConn) {
	rr := s.getRelay(code)
	s.store.TouchUser(uid)
	rr.mu.Lock()
	old := rr.host
	rr.host = wc
	rr.hostID = uid
	rr.mu.Unlock()
	if old != nil && old != wc {
		_ = old.writeJSON(map[string]any{"t": "replaced"})
		old.close()
	}
	s.notifyRoom(code, map[string]any{"t": "room_updated"})
	// 已在线的成员：房主中转上线时通知他们（否则成员先连会一直显示 host_gone）
	rr.mu.Lock()
	var readyConns []*wsConn
	for _, ms := range rr.members {
		readyConns = append(readyConns, ms.conn)
	}
	rr.mu.Unlock()
	for _, mc := range readyConns {
		_ = mc.writeJSON(map[string]any{"t": "host_ready"})
	}
	defer func() {
		rr.mu.Lock()
		if rr.host == wc {
			rr.host = nil
		}
		var members []*wsConn
		for _, ms := range rr.members {
			ms.sids = map[uint32]uint32{}
			members = append(members, ms.conn)
		}
		rr.routes = map[uint32]*gidRoute{}
		rr.mu.Unlock()
		for _, m := range members {
			_ = m.writeJSON(map[string]any{"t": "host_gone"})
		}
		s.notifyRoom(code, map[string]any{"t": "room_updated"})
		wc.close()
	}()

	for {
		mt, data, err := wc.c.ReadMessage()
		if err != nil {
			return
		}
		if mt == websocket.BinaryMessage && len(data) >= 4 {
			gid := binary.BigEndian.Uint32(data[:4])
			rr.mu.Lock()
			route := rr.routes[gid]
			rr.mu.Unlock()
			if route != nil && route.m != nil {
				frame := make([]byte, 4+len(data)-4)
				binary.BigEndian.PutUint32(frame[:4], route.sid)
				copy(frame[4:], data[4:])
				_ = route.m.conn.writeBinary(frame)
				rr.mu.Lock()
				route.m.bytesDown += int64(len(data) - 4)
				rr.mu.Unlock()
			}
			continue
		}
		if mt == websocket.TextMessage {
			var m struct {
				T   string `json:"t"`
				GID uint32 `json:"gid"`
			}
			if jsonUnmarshal(data, &m) == nil {
				switch m.T {
				case "close", "openfail":
					rr.mu.Lock()
					route := rr.routes[m.GID]
					if route != nil {
						delete(rr.routes, m.GID)
						if ms := route.m; ms != nil {
							delete(ms.sids, route.sid)
						}
					}
					rr.mu.Unlock()
					if route != nil && route.m != nil {
						_ = route.m.conn.writeJSON(map[string]any{"t": "close", "sid": route.sid})
					}
				}
			}
		}
	}
}

func (s *Server) runMemberRelay(code string, uid int64, wc *wsConn) {
	rr := s.getRelay(code)
	s.store.TouchUser(uid)
	ms := &memberState{conn: wc, userID: uid, sids: map[uint32]uint32{}}
	rr.mu.Lock()
	rr.members[wc] = ms
	host := rr.host
	rr.mu.Unlock()
	if host != nil {
		_ = wc.writeJSON(map[string]any{"t": "host_ready"})
	} else {
		_ = wc.writeJSON(map[string]any{"t": "host_gone"})
	}
	cleanup := func() {
		rr.mu.Lock()
		delete(rr.members, wc)
		var gids []uint32
		for sid, gid := range ms.sids {
			delete(rr.routes, gid)
			gids = append(gids, gid)
			delete(ms.sids, sid)
		}
		host := rr.host
		hostID := rr.hostID
		up, down := ms.bytesUp, ms.bytesDown
		rr.mu.Unlock()
		if host != nil {
			for _, gid := range gids {
				_ = host.writeJSON(map[string]any{"t": "close", "gid": gid})
			}
		}
		wc.close()
		if up+down > 0 {
			s.store.AddTraffic(uid, hostID, up, down)
		}
	}
	defer cleanup()

	for {
		mt, data, err := wc.c.ReadMessage()
		if err != nil {
			return
		}
		if mt == websocket.BinaryMessage && len(data) >= 4 {
			sid := binary.BigEndian.Uint32(data[:4])
			rr.mu.Lock()
			gid, ok := ms.sids[sid]
			host := rr.host
			rr.mu.Unlock()
			if ok && host != nil {
				frame := make([]byte, 4+len(data)-4)
				binary.BigEndian.PutUint32(frame[:4], gid)
				copy(frame[4:], data[4:])
				_ = host.writeBinary(frame)
				rr.mu.Lock()
				ms.bytesUp += int64(len(data) - 4)
				rr.mu.Unlock()
			}
			continue
		}
		if mt == websocket.TextMessage {
			var m struct {
				T   string `json:"t"`
				SID uint32 `json:"sid"`
			}
			if jsonUnmarshal(data, &m) == nil {
				switch m.T {
				case "open":
					s.store.BumpUsage(uid, "connections", 1)
					rr.mu.Lock()
					rr.nextGID++
					if rr.nextGID == 0 {
						rr.nextGID = 1
					}
					gid := rr.nextGID
					rr.routes[gid] = &gidRoute{m: ms, sid: m.SID}
					ms.sids[m.SID] = gid
					host := rr.host
					hostID := rr.hostID
					rr.mu.Unlock()
					if host != nil {
						_ = host.writeJSON(map[string]any{"t": "open", "gid": gid})
						s.store.BumpUsage(hostID, "connections_served", 1)
					} else {
						_ = wc.writeJSON(map[string]any{"t": "close", "sid": m.SID})
					}
				case "close":
					rr.mu.Lock()
					gid, ok := ms.sids[m.SID]
					if ok {
						delete(ms.sids, m.SID)
						delete(rr.routes, gid)
					}
					host := rr.host
					rr.mu.Unlock()
					if ok && host != nil {
						_ = host.writeJSON(map[string]any{"t": "close", "gid": gid})
					}
				}
			}
		}
	}
}

// dropMemberStreams 供离房/被踢时清理该成员的 relay 流。
func (s *Server) dropMemberStreams(code string, userID int64, reason string) {
	s.relayMu.Lock()
	rr := s.relays[code]
	s.relayMu.Unlock()
	if rr == nil {
		return
	}
	rr.mu.Lock()
	var target *memberState
	for _, ms := range rr.members {
		if ms.userID == userID {
			target = ms
			break
		}
	}
	if target == nil {
		rr.mu.Unlock()
		return
	}
	var gids []uint32
	for sid, gid := range target.sids {
		delete(rr.routes, gid)
		gids = append(gids, gid)
		delete(target.sids, sid)
	}
	host := rr.host
	delete(rr.members, target.conn)
	rr.mu.Unlock()
	if host != nil {
		for _, gid := range gids {
			_ = host.writeJSON(map[string]any{"t": "close", "gid": gid})
		}
	}
	_ = target.conn.writeJSON(map[string]any{"t": "kicked", "reason": reason})
	target.conn.close()
}

// closeRelay 房间关闭时断开所有中继连接。
func (s *Server) closeRelay(code string, reason string) {
	s.relayMu.Lock()
	rr := s.relays[code]
	delete(s.relays, code)
	s.relayMu.Unlock()
	if rr == nil {
		return
	}
	rr.mu.Lock()
	conns := []*wsConn{}
	if rr.host != nil {
		conns = append(conns, rr.host)
	}
	for _, ms := range rr.members {
		conns = append(conns, ms.conn)
	}
	rr.host = nil
	rr.members = map[*wsConn]*memberState{}
	rr.routes = map[uint32]*gidRoute{}
	rr.mu.Unlock()
	for _, c := range conns {
		_ = c.writeJSON(map[string]any{"t": "room_closed", "reason": reason})
		c.close()
	}
}
