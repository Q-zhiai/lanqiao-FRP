package play

import (
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"net/url"
	"regexp"
	"strconv"
	"strings"
	"time"
)

var htmlTagRe = regexp.MustCompile(`<[^>]+>`)

func minInt(a, b int) int { if a < b { return a }; return b }

func httpGetUA(rawURL string, timeout time.Duration) ([]byte, error) {
	req, err := http.NewRequest("GET", rawURL, nil)
	if err != nil {
		return nil, err
	}
	req.Header.Set("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126 Safari/537.36")
	req.Header.Set("Referer", "https://www.bilibili.com/")
	req.Header.Set("Accept-Language", "zh-CN,zh;q=0.9")
	cl := &http.Client{Timeout: timeout}
	resp, err := cl.Do(req)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()
	return io.ReadAll(io.LimitReader(resp.Body, 6<<20))
}

func (s *Server) frpsGet(path string) ([]byte, error) {
	req, err := http.NewRequest("GET", strings.TrimRight(s.cfg.FrpAdminURL, "/")+path, nil)
	if err != nil {
		return nil, err
	}
	req.SetBasicAuth(s.cfg.FrpAdminUser, s.cfg.FrpAdminPass)
	cl := &http.Client{Timeout: 6 * time.Second}
	resp, err := cl.Do(req)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()
	return io.ReadAll(io.LimitReader(resp.Body, 6<<20))
}

// handleUserTraffic：从 frps 管理 API 汇总当前用户的映射流量（今日上/下行、当前连接、在线状态）。
func (s *Server) handleUserTraffic(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	prefix := fmt.Sprintf("u%d-", u.ID)
	var totalIn, totalOut int64
	conns, online, total := 0, 0, 0
	items := []map[string]any{}
	up := false
	for _, typ := range []string{"tcp", "udp", "http"} {
		b, err := s.frpsGet("/api/proxy/" + typ)
		if err != nil {
			continue
		}
		up = true
		var res struct {
			Proxies []struct {
				Name            string `json:"name"`
				TodayTrafficIn  int64  `json:"todayTrafficIn"`
				TodayTrafficOut int64  `json:"todayTrafficOut"`
				CurConns        int    `json:"curConns"`
				Status          string `json:"status"`
			} `json:"proxies"`
		}
		if json.Unmarshal(b, &res) != nil {
			continue
		}
		for _, p := range res.Proxies {
			if !strings.HasPrefix(p.Name, prefix) {
				continue
			}
			total++
			totalIn += p.TodayTrafficIn
			totalOut += p.TodayTrafficOut
			conns += p.CurConns
			if p.Status == "online" {
				online++
			}
			items = append(items, map[string]any{"name": p.Name, "type": typ, "in": p.TodayTrafficIn, "out": p.TodayTrafficOut, "conns": p.CurConns, "online": p.Status == "online"})
		}
	}
	writeJSON(w, 200, map[string]any{"ok": up, "today_in": totalIn, "today_out": totalOut, "cur_conns": conns, "online": online, "rules_total": total, "rules": items})
}

type musicItem struct {
	ID     any    `json:"id"`
	Song   string `json:"song"`
	Singer string `json:"singer"`
	Album  string `json:"album"`
	Cover  string `json:"cover"`
	URL    any    `json:"url"`
	Link   string `json:"link"`
}

func toMusicItems(data []musicItem) []map[string]any {
	out := make([]map[string]any, 0, len(data))
	for _, m := range data {
		u := ""
		if s, ok := m.URL.(string); ok {
			u = s
		}
		out = append(out, map[string]any{"id": m.ID, "song": m.Song, "singer": m.Singer, "album": m.Album, "cover": m.Cover, "url": u})
	}
	return out
}

// handleUserMusicSearch：全网搜歌（网易云，经 vkeys 公共 API）。
func (s *Server) handleUserMusicSearch(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	q := strings.TrimSpace(r.URL.Query().Get("q"))
	if q == "" {
		writeError(w, 400, "请输入歌名 / 歌手")
		return
	}
	b, err := httpGetUA("https://api.vkeys.cn/v2/music/netease?word="+url.QueryEscape(q)+"&num=12", 9*time.Second)
	if err != nil {
		writeError(w, 502, "音乐搜索服务暂时不可用")
		return
	}
	var res struct {
		Data []musicItem `json:"data"`
	}
	if err := json.Unmarshal(b, &res); err != nil {
		writeError(w, 502, "音乐搜索返回异常")
		return
	}
	writeJSON(w, 200, map[string]any{"items": toMusicItems(res.Data)})
}

// handleUserMusicURL：取某首歌的播放地址（mp3/直链）。
func (s *Server) handleUserMusicURL(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	id := strings.TrimSpace(r.URL.Query().Get("id"))
	if id == "" {
		writeError(w, 400, "缺少歌曲 id")
		return
	}
	b, err := httpGetUA("https://api.vkeys.cn/v2/music/netease?id="+url.QueryEscape(id), 9*time.Second)
	if err != nil {
		writeError(w, 502, "音乐服务暂时不可用")
		return
	}
	var res struct {
		Data musicItem `json:"data"`
	}
	if err := json.Unmarshal(b, &res); err != nil {
		writeError(w, 502, "音乐服务返回异常")
		return
	}
	pu := ""
	if s2, ok := res.Data.URL.(string); ok {
		pu = s2
	}
	writeJSON(w, 200, map[string]any{"id": res.Data.ID, "song": res.Data.Song, "singer": res.Data.Singer, "cover": res.Data.Cover, "url": pu})
}

func stripTags(s string) string {
	return strings.TrimSpace(htmlTagRe.ReplaceAllString(s, ""))
}

func durationText(sec int) string {
	m := sec / 60
	ss := sec % 60
	return fmt.Sprintf("%d:%02d", m, ss)
}

// handleUserBiliSearch / handleUserBiliPopular：B 站视频搜索（支持 page/page_size 分页）& 热门（服务端代理，避免跨域）。
type biliSearchResp struct {
	Code int `json:"code"`
	Data struct {
		Page       int `json:"page"`
		PageSize   int `json:"pagesize"`
		NumResults int `json:"numResults"`
		NumPages   int `json:"numPages"`
		Result     []struct {
			BVID     string `json:"bvid"`
			Title    string `json:"title"`
			Author   string `json:"author"`
			Pic      string `json:"pic"`
			Duration string `json:"duration"`
			Play     any    `json:"play"`
			Typename string `json:"typename"`
		} `json:"result"`
	} `json:"data"`
}

func (s *Server) handleUserBiliSearch(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	q := strings.TrimSpace(r.URL.Query().Get("q"))
	if q == "" {
		writeError(w, 400, "请输入搜索词")
		return
	}
	page := 1
	if v := strings.TrimSpace(r.URL.Query().Get("page")); v != "" {
		if n, err := strconv.Atoi(v); err == nil && n > 0 && n <= 50 {
			page = n
		}
	}
	size := 30
	if v := strings.TrimSpace(r.URL.Query().Get("page_size")); v != "" {
		if n, err := strconv.Atoi(v); err == nil && n >= 10 && n <= 50 {
			size = n
		}
	}
	var res biliSearchResp
	ok := false
	for attempt := 0; attempt < 3 && !ok; attempt++ {
		api := "https://api.bilibili.com/x/web-interface/search/type?search_type=video&keyword=" + url.QueryEscape(q) + "&page=" + strconv.Itoa(page) + "&page_size=" + strconv.Itoa(size)
		b, err := httpGetUA(api, 10*time.Second)
		if err == nil {
			var tmp biliSearchResp
			if json.Unmarshal(b, &tmp) == nil && tmp.Code == 0 {
				res = tmp
				ok = true
				break
			}
		}
		time.Sleep(time.Duration(300+attempt*300) * time.Millisecond)
	}
	if !ok {
		writeError(w, 502, "B 站搜索暂时不可用（可能触发风控），请稍后再试或直接贴 BV 号")
		return
	}
	items := make([]map[string]any, 0, len(res.Data.Result))
	for _, it := range res.Data.Result {
		pic := it.Pic
		if strings.HasPrefix(pic, "//") {
			pic = "https:" + pic
		}
		items = append(items, map[string]any{"bvid": it.BVID, "title": stripTags(it.Title), "author": it.Author, "pic": pic, "duration": it.Duration, "play": it.Play, "typename": it.Typename})
	}
	numPages := res.Data.NumPages
	if numPages < 1 {
		numPages = 1
	}
	writeJSON(w, 200, map[string]any{"items": items, "page": page, "page_size": size, "num_pages": numPages, "num_results": res.Data.NumResults, "has_more": page < numPages})
}

func (s *Server) handleUserBiliPopular(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	b, err := httpGetUA("https://api.bilibili.com/x/web-interface/popular?ps=12", 9*time.Second)
	if err != nil {
		writeError(w, 502, "B 站暂时不可用")
		return
	}
	var res struct {
		Code int `json:"code"`
		Data struct {
			List []struct {
				BVID   string `json:"bvid"`
				Title  string `json:"title"`
				Pic    string `json:"pic"`
				Desc   string `json:"desc"`
				Owner  struct{ Name string `json:"name"` } `json:"owner"`
				Stat   struct{ View any `json:"view"` } `json:"stat"`
				Duration int `json:"duration"`
				Tname  string `json:"tname"`
			} `json:"list"`
		} `json:"data"`
	}
	if err := json.Unmarshal(b, &res); err != nil || res.Code != 0 {
		writeError(w, 502, "B 站热门返回异常")
		return
	}
	items := make([]map[string]any, 0, len(res.Data.List))
	for _, it := range res.Data.List {
		pic := it.Pic
		if strings.HasPrefix(pic, "//") {
			pic = "https:" + pic
		}
		items = append(items, map[string]any{"bvid": it.BVID, "title": it.Title, "author": it.Owner.Name, "pic": pic, "duration": durationText(it.Duration), "play": it.Stat.View, "typename": it.Tname})
	}
	writeJSON(w, 200, map[string]any{"items": items})
}
