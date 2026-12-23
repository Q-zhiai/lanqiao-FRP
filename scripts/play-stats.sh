#!/usr/bin/env bash
# 岚桥联机 · 服务端数据速查（在服务器上以 root 运行）
#   lq-play-stats           概览 + 全部用户及用量
#   lq-play-stats users     用户列表
#   lq-play-stats rooms     房间 / 成员
#   lq-play-stats usage     用量排行（按中转流量）
# 数据文件默认 /opt/lanqiao-play/data/play.db，可用环境变量 PLAY_DB 覆盖。
set -euo pipefail
DB="${PLAY_DB:-/opt/lanqiao-play/data/play.db}"
[ -f "$DB" ] || { echo "找不到数据库：$DB" >&2; exit 1; }
command -v sqlite3 >/dev/null 2>&1 || { echo "缺少 sqlite3（apt-get install -y sqlite3）" >&2; exit 1; }
Q() { sqlite3 -header -column "$DB" "$1"; }

case "${1:-all}" in
  all)
    echo "== 概览 =="
    Q "SELECT (SELECT COUNT(*) FROM users) AS 注册用户, (SELECT COUNT(*) FROM users WHERE banned=1) AS 已封禁, (SELECT COUNT(*) FROM rooms) AS 累计房间, (SELECT COUNT(*) FROM rooms WHERE closed=0) AS 开放房间, (SELECT COALESCE(SUM(connections),0) FROM usage) AS 累计联机连接, (SELECT COALESCE(SUM(connections_served),0) FROM usage) AS 房主被连, printf('%.1f MB', (SELECT COALESCE(SUM(bytes_up+bytes_down),0) FROM usage)/1048576.0) AS 累计中转流量;"
    echo
    echo "== 注册用户与用量（连接：作为成员连入次数；被连：作为房主被连接次数）=="
    Q "SELECT u.id AS ID, u.email AS 邮箱, u.nickname AS 昵称, u.friend_code AS 好友码, u.created_at AS 注册时间, COALESCE(us.last_seen,'') AS 最后活跃, COALESCE(us.connections,0) AS 连接, COALESCE(us.connections_served,0) AS 被连, (SELECT COUNT(*) FROM rooms r WHERE r.host_id=u.id) AS 建房, printf('%.2f MB', COALESCE(us.bytes_up+us.bytes_down,0)/1048576.0) AS 流量, CASE WHEN u.banned=1 THEN '封禁' ELSE '' END AS 状态 FROM users u LEFT JOIN usage us ON us.user_id=u.id ORDER BY u.id;"
    ;;
  users)
    Q "SELECT u.id AS ID, u.email AS 邮箱, u.nickname AS 昵称, u.friend_code AS 好友码, u.created_at AS 注册时间, COALESCE(us.last_seen,'') AS 最后活跃, COALESCE(us.connections,0) AS 连接, COALESCE(us.connections_served,0) AS 被连, (SELECT COUNT(*) FROM rooms r WHERE r.host_id=u.id) AS 建房, COALESCE(us.bytes_up,0)+COALESCE(us.bytes_down,0) AS 流量字节, CASE WHEN u.banned=1 THEN '封禁' ELSE '' END AS 状态 FROM users u LEFT JOIN usage us ON us.user_id=u.id ORDER BY u.id;"
    ;;
  rooms)
    echo "== 房间（最近 50 个）=="
    Q "SELECT r.code AS 房间码, r.name AS 房间名, u.email AS 房主, r.max_players AS 上限, (SELECT COUNT(*) FROM room_members m WHERE m.room_code=r.code) AS 成员, CASE WHEN r.closed=1 THEN '已关闭' ELSE '开放中' END AS 状态, r.created_at AS 创建时间, COALESCE(r.closed_at,'') AS 关闭时间 FROM rooms r LEFT JOIN users u ON u.id=r.host_id ORDER BY r.created_at DESC LIMIT 50;"
    ;;
  usage)
    Q "SELECT u.email AS 邮箱, u.nickname AS 昵称, COALESCE(us.connections,0) AS 连接次数, printf('%.2f MB', COALESCE(us.bytes_up+us.bytes_down,0)/1048576.0) AS 中转流量 FROM users u JOIN usage us ON us.user_id=u.id ORDER BY COALESCE(us.bytes_up+us.bytes_down,0) DESC LIMIT 30;"
    ;;
  *)
    echo "用法：lq-play-stats [all|users|rooms|usage]" >&2
    exit 2
    ;;
esac
