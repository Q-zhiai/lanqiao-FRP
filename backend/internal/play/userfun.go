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

// ---------------- 音乐：QQ 音乐（配了 PLAY_QQ_COOKIE 后启用） + 网易云 vkeys 搜索兜底 ----------------

type qqSong struct {
	Mid      string `json:"mid"`
	SongMid  string `json:"songmid"`
	Name     string `json:"name"`
	SongName string `json:"songname"`
	Title    string `json:"title"`
	Interval int    `json:"interval"`
	Singer   []struct {
		Name string `json:"name"`
	} `json:"singer"`
	Album struct {
		Mid  string `json:"mid"`
		Name string `json:"name"`
	} `json:"album"`
}

func (s *Server) qqCookie() (string, string) {
	ck := strings.TrimSpace(s.cfg.QQCookie)
	uin := ""
	for _, part := range strings.Split(ck, ";") {
		p := strings.TrimSpace(part)
		if strings.HasPrefix(p, "uin=") || strings.HasPrefix(p, "p_uin=") {
			v := strings.TrimPrefix(strings.TrimPrefix(p, "uin="), "p_uin=")
			if v != "" && v != "0" {
				uin = v
			}
		}
	}
	if uin == "" {
		uin = "0"
	}
	return ck, uin
}

func qqPostJSON(apiURL, cookie, uin, body string, timeout time.Duration) ([]byte, error) {
	req, err := http.NewRequest("POST", apiURL, strings.NewReader(body))
	if err != nil {
		return nil, err
	}
	req.Header.Set("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126 Safari/537.36")
	req.Header.Set("Referer", "https://y.qq.com/")
	req.Header.Set("Origin", "https://y.qq.com")
	req.Header.Set("Content-Type", "application/json")
	if cookie != "" {
		req.Header.Set("Cookie", cookie)
	}
	cl := &http.Client{Timeout: timeout}
	resp, err := cl.Do(req)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()
	return io.ReadAll(io.LimitReader(resp.Body, 4<<20))
}

func (s *Server) qqSearch(q, ck, uin string, page, num int) ([]map[string]any, error) {
	qj, _ := json.Marshal(q)
	body := fmt.Sprintf(`{"comm":{"ct":24,"cv":0,"format":"json","uin":"%s"},"req_0":{"module":"music.search.SearchCgiService","method":"DoSearchForQQMusicDesktop","param":{"num_per_page":%d,"page_num":%d,"query":%s,"search_type":0}}}`, uin, num, page, string(qj))
	b, err := qqPostJSON("https://u.y.qq.com/cgi-bin/musicu.fcg", ck, uin, body, 9*time.Second)
	if err != nil {
		return nil, err
	}
	var res struct {
		Req0 struct {
			Code int `json:"code"`
			Data struct {
				Body struct {
					Song struct {
						List []qqSong `json:"list"`
					} `json:"song"`
				} `json:"body"`
			} `json:"data"`
		} `json:"req_0"`
	}
	if err := json.Unmarshal(b, &res); err != nil {
		return nil, err
	}
	if res.Req0.Code != 0 {
		return nil, fmt.Errorf("qq search code %d", res.Req0.Code)
	}
	out := make([]map[string]any, 0, len(res.Req0.Data.Body.Song.List))
	for _, x := range res.Req0.Data.Body.Song.List {
		mid := x.Mid
		if mid == "" {
			mid = x.SongMid
		}
		if mid == "" {
			continue
		}
		name := x.Name
		if name == "" {
			name = x.SongName
		}
		if name == "" {
			name = x.Title
		}
		names := make([]string, 0, len(x.Singer))
		for _, sg := range x.Singer {
			if sg.Name != "" {
				names = append(names, sg.Name)
			}
		}
		cover := ""
		if x.Album.Mid != "" {
			cover = "https://y.qq.com/music/photo_new/T002R300x300M000" + x.Album.Mid + ".jpg"
		}
		out = append(out, map[string]any{"id": mid, "song": name, "singer": strings.Join(names, " / "), "album": x.Album.Name, "cover": cover, "duration": durationText(x.Interval), "source": "qq"})
	}
	return out, nil
}

func (s *Server) qqVkey(id, ck, uin string) (string, error) {
	idj, _ := json.Marshal(id)
	body := fmt.Sprintf(`{"comm":{"ct":24,"cv":0,"format":"json","uin":"%s"},"req_0":{"module":"vkey.GetVkeyServer","method":"CgiGetVkey","param":{"guid":"10000","songmid":[%s],"songtype":[0],"uin":"%s","loginflag":1,"platform":"20"}}}`, uin, string(idj), uin)
	b, err := qqPostJSON("https://u.y.qq.com/cgi-bin/musicu.fcg", ck, uin, body, 9*time.Second)
	if err != nil {
		return "", err
	}
	var res struct {
		Req0 struct {
			Code int `json:"code"`
			Data struct {
				Sip       []string `json:"sip"`
				Midurlinfo []struct {
					Purl string `json:"purl"`
				} `json:"midurlinfo"`
			} `json:"data"`
		} `json:"req_0"`
	}
	if err := json.Unmarshal(b, &res); err != nil {
		return "", err
	}
	if res.Req0.Code != 0 {
		return "", fmt.Errorf("qq vkey code %d", res.Req0.Code)
	}
	purl := ""
	for _, mi := range res.Req0.Data.Midurlinfo {
		if mi.Purl != "" {
			purl = mi.Purl
			break
		}
	}
	if purl == "" {
		return "", nil
	}
	// 优先用 stream 域名（https，Content-Type 正常）
	base := "https://sjy6.stream.qqmusic.qq.com/"
	for _, sp := range res.Req0.Data.Sip {
		if strings.Contains(sp, "stream.qqmusic.qq.com") {
			base = "https://" + strings.TrimPrefix(strings.TrimPrefix(sp, "http://"), "https://")
			if !strings.HasSuffix(base, "/") {
				base += "/"
			}
			break
		}
	}
	return base + purl, nil
}

// handleUserMusicSearch：搜歌（配了 QQ Cookie 用 QQ 音乐；否则用网易云 vkeys 搜索兜底——只能搜不能放）。
var musicTitleBracketRe = regexp.MustCompile(`[\(\[（【][^\)\]）】]*[\)\]）】]`)
var musicTitlePunctRe = regexp.MustCompile(`[\s\-_'’·.,，。!！?？~～&＆/+]+`)

// musicTitleKey 把歌名归一化用于去重：去括号后缀（Live/伴奏/超点大弦乐等）、去标点空格、英文小写。
func musicTitleKey(song string) string {
	s := strings.ToLower(strings.TrimSpace(song))
	for i := 0; i < 3; i++ {
		ns := musicTitleBracketRe.ReplaceAllString(s, "")
		if ns == s {
			break
		}
		s = ns
	}
	s = musicTitlePunctRe.ReplaceAllString(s, "")
	// 常见无括号版本后缀（仅处理结尾，避免误伤正常歌名）
	for _, suf := range []string{"live版", "live", "现场版", "伴奏版", "伴奏", "纯音乐版", "翻唱版", "完整版", "remix", "dj版", "dj"} {
		s = strings.TrimSuffix(s, suf)
	}
	if s == "" {
		s = strings.ToLower(strings.TrimSpace(song))
	}
	return s
}

// dedupeMusicResults 按归一化歌名去重（同名翻唱/不同版本/重复条目只保留搜索结果里的第一条），避免整页都是同一首歌。
func dedupeMusicResults(items []map[string]any, max int) []map[string]any {
	seenKey := make(map[string]bool, len(items))
	seenID := make(map[string]bool, len(items))
	out := make([]map[string]any, 0, len(items))
	for _, it := range items {
		id := fmt.Sprint(it["id"])
		song := fmt.Sprint(it["song"])
		k := musicTitleKey(song)
		if k == "" || seenKey[k] || (id != "" && id != "<nil>" && seenID[id]) {
			continue
		}
		seenKey[k] = true
		if id != "" && id != "<nil>" {
			seenID[id] = true
		}
		out = append(out, it)
		if max > 0 && len(out) >= max {
			break
		}
	}
	return out
}

func (s *Server) handleUserMusicSearch(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	q := strings.TrimSpace(r.URL.Query().Get("q"))
	if q == "" {
		writeError(w, 400, "请输入歌名 / 歌手")
		return
	}
	page := 1
	if v := strings.TrimSpace(r.URL.Query().Get("page")); v != "" {
		if n, err := strconv.Atoi(v); err == nil && n > 0 && n <= 50 {
			page = n
		}
	}
	num := 30
	if v := strings.TrimSpace(r.URL.Query().Get("num")); v != "" {
		if n, err := strconv.Atoi(v); err == nil && n >= 10 && n <= 50 {
			num = n
		}
	} else if v := strings.TrimSpace(r.URL.Query().Get("page_size")); v != "" {
		if n, err := strconv.Atoi(v); err == nil && n >= 10 && n <= 50 {
			num = n
		}
	}
	ck, uin := s.qqCookie()
	qqErr := ""
	if ck != "" {
		items, err := s.qqSearch(q, ck, uin, page, num)
		if err == nil && len(items) > 0 {
			deduped := dedupeMusicResults(items, num)
			if len(deduped) > 0 || page > 1 {
				writeJSON(w, 200, map[string]any{"items": deduped, "source": "qq", "page": page, "page_size": num, "has_more": len(deduped) >= num, "raw_count": len(items)})
				return
			}
		}
		if err == nil && page > 1 {
			writeJSON(w, 200, map[string]any{"items": []map[string]any{}, "source": "qq", "page": page, "page_size": num, "has_more": false})
			return
		}
		if err != nil {
			qqErr = err.Error()
			s.log.Warn("qq music search failed", "err", err)
		}
	}
	b, err := httpGetUA("https://api.vkeys.cn/v2/music/netease?word="+url.QueryEscape(q)+"&num=12", 9*time.Second)
	if err != nil {
		if qqErr != "" {
			writeError(w, 502, "音乐搜索暂时不可用（QQ 音乐登录态可能过期了）")
			return
		}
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
	items := dedupeMusicResults(toMusicItems(res.Data), 12)
	writeJSON(w, 200, map[string]any{"items": items, "source": "netease", "page": 1, "page_size": len(items), "has_more": false})
}

// handleUserMusicURL：取某首歌的播放地址。QQ 音乐歌曲（id=14 位 songmid）走 QQ vkey（需要 Cookie / 会员）。
func (s *Server) handleUserMusicURL(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	id := strings.TrimSpace(r.URL.Query().Get("id"))
	if id == "" {
		writeError(w, 400, "缺少歌曲 id")
		return
	}
	ck, uin := s.qqCookie()
	isQQ := len(id) == 14 && !isDigits(id)
	if isQQ {
		if ck == "" {
			writeError(w, 400, "站长还没配置 QQ 音乐登录（PLAY_QQ_COOKIE），暂时放不了 QQ 音乐的歌")
			return
		}
		u2, err := s.qqVkey(id, ck, uin)
		if err != nil {
			s.log.Warn("qq vkey failed", "err", err)
			writeError(w, 502, "QQ 音乐取播放地址失败，请稍后再试")
			return
		}
		if u2 == "" {
			writeError(w, 502, "这首歌拿不到播放地址（VIP 专享 / 版权受限 / 登录态过期），换一首试试～")
			return
		}
		writeJSON(w, 200, map[string]any{"id": id, "url": u2, "source": "qq"})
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
	if pu == "" {
		writeError(w, 502, "这首歌暂时拿不到播放地址（换一首试试～）")
		return
	}
	writeJSON(w, 200, map[string]any{"id": res.Data.ID, "song": res.Data.Song, "singer": res.Data.Singer, "cover": res.Data.Cover, "url": pu})
}

func isDigits(x string) bool {
	if x == "" {
		return false
	}
	for _, c := range x {
		if c < '0' || c > '9' {
			return false
		}
	}
	return true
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

var biliBVIDRe = regexp.MustCompile(`^BV[0-9A-Za-z]{8,14}$`)

// handleUserBiliPlay：客户端内置播放器用——返回视频基本信息和可直接播放的 MP4 地址（B 站 html5 接口 720P/360P，音视频合一）。
func (s *Server) handleUserBiliPlay(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	bvid := strings.TrimSpace(r.URL.Query().Get("bvid"))
	if !biliBVIDRe.MatchString(bvid) {
		writeError(w, 400, "BV 号不合法")
		return
	}
	vb, err := httpGetUA("https://api.bilibili.com/x/web-interface/view?bvid="+url.QueryEscape(bvid), 10*time.Second)
	if err != nil {
		writeError(w, 502, "B 站视频信息暂时不可用")
		return
	}
	var viewResp struct {
		Code    int    `json:"code"`
		Message string `json:"message"`
		Data    struct {
			BVID        string `json:"bvid"`
			Aid         int64  `json:"aid"`
			Cid         int64  `json:"cid"`
			Title       string `json:"title"`
			Desc        string `json:"desc"`
			Pic         string `json:"pic"`
			Duration    int    `json:"duration"`
			RedirectURL string `json:"redirect_url"`
			Owner       struct {
				Name string `json:"name"`
			} `json:"owner"`
			Pages []struct {
				Cid      int64  `json:"cid"`
				Page     int    `json:"page"`
				Part     string `json:"part"`
				Duration int    `json:"duration"`
			} `json:"pages"`
		} `json:"data"`
	}
	if err := json.Unmarshal(vb, &viewResp); err != nil || viewResp.Code != 0 {
		msg := "这个视频暂时拿不到详情"
		if viewResp.Code != 0 {
			msg = fmt.Sprintf("B 站返回错误（%d）：%s", viewResp.Code, viewResp.Message)
		}
		writeError(w, 502, msg)
		return
	}
	vd := viewResp.Data
	cid := vd.Cid
	// 可选分P：?page=2
	pageNo := 1
	if v := strings.TrimSpace(r.URL.Query().Get("page")); v != "" {
		if n, err := strconv.Atoi(v); err == nil && n >= 1 && n <= len(vd.Pages) {
			pageNo = n
		}
	}
	if len(vd.Pages) > 0 && pageNo-1 < len(vd.Pages) {
		cid = vd.Pages[pageNo-1].Cid
	}
	if vd.RedirectURL != "" {
		writeError(w, 502, "该内容为番剧/影视专享，需在 B 站登录后观看；客户端内播放器暂不支持此类型")
		return
	}
	// 默认 360P（qn=32，体积小、内置播放器下载快、开播快）；?hd=1 时优先 720P（qn=64 & high_quality=1 返回 mp4720）。
	// 均为音视频合一的 durl，内置播放器下载后可稳定播放。
	type biliPlayResp struct {
		Code    int    `json:"code"`
		Message string `json:"message"`
		Data    struct {
			Quality        int    `json:"quality"`
			Format         string `json:"format"`
			Timelength     int    `json:"timelength"`
			Durl           []struct {
				Order    int      `json:"order"`
				Length   int64    `json:"length"`
				Size     int64    `json:"size"`
				URL      string   `json:"url"`
				BackupURL []string `json:"backup_url"`
			} `json:"durl"`
		} `json:"data"`
	}
	var chosen biliPlayResp
	got := false
	lastMsg := ""
	opts := []struct{ qn, hq int }{{32, 0}, {16, 0}, {64, 1}}
	if strings.TrimSpace(r.URL.Query().Get("hd")) == "1" {
		opts = []struct{ qn, hq int }{{64, 1}, {32, 0}, {16, 0}}
	}
	for _, opt := range opts {
		q := fmt.Sprintf("https://api.bilibili.com/x/player/playurl?bvid=%s&cid=%d&qn=%d&fnval=1&fnver=0&fourk=0&platform=html5&high_quality=%d", url.QueryEscape(bvid), cid, opt.qn, opt.hq)
		pb, err := httpGetUA(q, 12*time.Second)
		if err != nil {
			lastMsg = "取播放地址失败"
			continue
		}
		var pr biliPlayResp
		if err := json.Unmarshal(pb, &pr); err != nil {
			lastMsg = "B 站播放地址返回异常"
			continue
		}
		if pr.Code == 0 && len(pr.Data.Durl) > 0 && pr.Data.Durl[0].URL != "" {
			chosen = pr
			got = true
			break
		}
		if pr.Message != "" {
			lastMsg = pr.Message
		}
	}
	if !got {
		msg := "这个视频受版权、地区或登录限制，暂时不能在客户端内播放"
		if lastMsg != "" && lastMsg != "啥都木有" {
			msg += "（" + lastMsg + "）"
		}
		writeError(w, 502, msg)
		return
	}
	du := chosen.Data.Durl[0]
	videoURL := du.URL
	if strings.HasPrefix(videoURL, "http://") {
		videoURL = "https://" + strings.TrimPrefix(videoURL, "http://")
	}
	backups := []string{}
	for _, b := range du.BackupURL {
		if strings.HasPrefix(b, "http://") {
			b = "https://" + strings.TrimPrefix(b, "http://")
		}
		backups = append(backups, b)
	}
	qualityLabel := "流畅"
	switch chosen.Data.Quality {
	case 80:
		qualityLabel = "超清 1080P"
	case 64:
		qualityLabel = "高清 720P"
	case 32:
		qualityLabel = "清晰 480P"
	case 16:
		qualityLabel = "流畅 360P"
	}
	pic := vd.Pic
	if strings.HasPrefix(pic, "//") {
		pic = "https:" + pic
	}
	title := vd.Title
	if len(vd.Pages) > 1 && pageNo-1 < len(vd.Pages) && vd.Pages[pageNo-1].Part != "" {
		title = fmt.Sprintf("%s · P%d %s", vd.Title, pageNo, vd.Pages[pageNo-1].Part)
	}
	writeJSON(w, 200, map[string]any{
		"bvid": vd.BVID, "cid": cid, "page": pageNo, "pages": len(vd.Pages),
		"title": title, "author": vd.Owner.Name, "pic": pic, "duration": vd.Duration,
		"duration_text": durationText(vd.Duration), "url": videoURL, "backup_urls": backups,
		"quality": chosen.Data.Quality, "quality_label": qualityLabel, "format": chosen.Data.Format,
		"size": du.Size, "timelength_ms": chosen.Data.Timelength,
	})
}
