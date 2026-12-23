package play

// 使用统计（usage 表）：每个用户一行。
//   last_seen          最近活跃时间（登录 / WS 连接）
//   connections        作为成员建立的联机连接数（relay 流次数）
//   connections_served 作为房主被成员连接的次数
//   bytes_up/down      作为成员：上传 / 下载的转发流量
//   bytes_served       作为房主：为成员转发的总流量

func (s *Store) TouchUser(userID int64) {
	if userID <= 0 {
		return
	}
	now := nowISO()
	_, _ = s.db.Exec(`INSERT INTO usage(user_id,last_seen,updated_at) VALUES(?,?,?)
		ON CONFLICT(user_id) DO UPDATE SET last_seen=excluded.last_seen, updated_at=excluded.updated_at`, userID, now, now)
}

// BumpUsage 只接受白名单里的计数字段（connections / connections_served）。
func (s *Store) BumpUsage(userID int64, field string, delta int64) {
	if userID <= 0 || delta == 0 {
		return
	}
	if field != "connections" && field != "connections_served" {
		return
	}
	now := nowISO()
	_, _ = s.db.Exec(`INSERT INTO usage(user_id,`+field+`,updated_at) VALUES(?,?,?)
		ON CONFLICT(user_id) DO UPDATE SET `+field+`=`+field+`+excluded.`+field+`, updated_at=excluded.updated_at`, userID, delta, now)
}

// AddTraffic 记一次联机流结束时的流量：member 的 up/down，同时给房主累加 bytes_served。
func (s *Store) AddTraffic(userID, hostID, up, down int64) {
	now := nowISO()
	if userID > 0 && up+down > 0 {
		_, _ = s.db.Exec(`INSERT INTO usage(user_id,bytes_up,bytes_down,updated_at) VALUES(?,?,?,?)
			ON CONFLICT(user_id) DO UPDATE SET bytes_up=bytes_up+excluded.bytes_up, bytes_down=bytes_down+excluded.bytes_down, updated_at=excluded.updated_at`, userID, up, down, now)
	}
	if hostID > 0 && hostID != userID && up+down > 0 {
		_, _ = s.db.Exec(`INSERT INTO usage(user_id,bytes_served,updated_at) VALUES(?,?,?)
			ON CONFLICT(user_id) DO UPDATE SET bytes_served=bytes_served+excluded.bytes_served, updated_at=excluded.updated_at`, hostID, up+down, now)
	}
}
