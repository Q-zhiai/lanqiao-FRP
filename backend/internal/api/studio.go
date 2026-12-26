package api

import (
	"crypto/subtle"
	"encoding/base64"
	"encoding/json"
	"fmt"
	"image"
	"image/gif"
	"image/jpeg"
	"image/png"
	"io"
	"net/http"
	"os"
	"path/filepath"
	"regexp"
	"sort"
	"strings"
	"time"
)

// ============================================================================
// 设计工作室（Studio）：网页文案 / 图片 / 裁剪 / 草稿-发布-回滚 + MCP Server
// 存储目录默认 /opt/wwwroot/studio（LQ_STUDIO_DIR 可覆盖），无第三方依赖。
// ============================================================================

type StudioField struct {
	Path  string   `json:"path"`
	Label string   `json:"label"`
	Type  string   `json:"type"` // text | textarea | number | switch | color | image | csv
	Group string   `json:"group"`
	Hint  string   `json:"hint,omitempty"`
	Min   float64  `json:"min,omitempty"`
	Max   float64  `json:"max,omitempty"`
	Options []string `json:"options,omitempty"`
}

type StudioSite struct {
	Name        string         `json:"name"`
	Title       string         `json:"title"`
	Description string         `json:"description"`
	Fields      []StudioField  `json:"fields"`
	Defaults    map[string]any `json:"defaults"`
}

type StudioDoc struct {
	Site           string         `json:"site"`
	Draft          map[string]any `json:"draft"`
	Published      map[string]any `json:"published"`
	DraftUpdatedAt string         `json:"draftUpdatedAt,omitempty"`
	PublishedAt    string         `json:"publishedAt,omitempty"`
}

func studioDefaultUser() map[string]any {
	return map[string]any{
		"brand": map[string]any{"title": "岚桥", "subtitle": "手账星球 · LANQIAO HOME"},
		"hero":  map[string]any{"greeting": "你好", "subtitle": "这里是你自己的岚桥手账工作台：FRP 隧道、游戏房间、摸鱼电台、个人资料都贴在这一页～", "caption": "今日份风景 ♡"},
		"sidebar": map[string]any{"stickyTag": "今日の一枚", "captions": "今日もかわいい ♡,おつかれさま ♡,がんばって！,今日も元気 ♪", "photoIntervalSec": 4.6},
		"music": map[string]any{"note": "今夜も再生 ♪", "bubble": "做个好梦 ♪", "mascot": "小云和朋友们正守着你的隧道哦 ♪"},
		"decor": map[string]any{"menuLabel": "✎ 窝的小菜单", "cursorText": "今日もかわいい ♡", "collageEnabled": true, "musicBoxEnabled": true},
		"theme": map[string]any{"accent": "#F48FAC", "accent2": "#7FB8E5"},
	}
}

func studioDefaultAdmin() map[string]any {
	return map[string]any{
		"brand": map[string]any{"title": "岚桥", "subtitle": "星云控制台 · ADMIN", "slogan": "把每一份可爱都连到你身边 ♪"},
		"login": map[string]any{"broadcastTitle": "今日云朵播报", "broadcastNodes": "上海 · 12ms,广州 · 28ms,成都 · 46ms", "onlineText": "全部在线 ♪", "badge": "仅限管理员账号 · 普通用户请前往用户中心", "button": "进入星云控制台", "guardNote": "登录即代表你已阅读并同意 管理员操作规范 · 所有操作都会记入活动日志", "welcome": "欢迎回来，管理员 ♪", "welcomeSub": "今天也要顺顺利利地把云照顾好～", "tip": "节点 3/3 在线 · 一切正常\n记得 23:00 备份配置文件 ♪", "mascotHint": "点我可以换一句应援哦 ♪"},
		"sidebar": map[string]any{"healthTitle": "云朵健康度", "tip": "高峰时段记得关注主节点的带宽～ 晚安前备份一次配置哦 ♪", "mascotName": "小云在值班 ♪", "mascotText": "有问题就点我哦～"},
		"theme": map[string]any{"accent": "#F48FAC", "accent2": "#7FB8E5", "lilac": "#C9B4F4", "amber": "#F7C97A"},
	}
}

func studioFieldList(site string) []StudioField {
	if site == "admin" {
		return []StudioField{
			{Path: "brand.title", Label: "站点名称", Type: "text", Group: "品牌 Brand"},
			{Path: "brand.subtitle", Label: "管理端副标", Type: "text", Group: "品牌 Brand"},
			{Path: "brand.slogan", Label: "品牌标语", Type: "text", Group: "品牌 Brand"},
			{Path: "login.broadcastTitle", Label: "播报条标题", Type: "text", Group: "登录页 · 云朵播报"},
			{Path: "login.broadcastNodes", Label: "节点测速（逗号分隔）", Type: "csv", Group: "登录页 · 云朵播报", Hint: "如：上海 · 12ms,广州 · 28ms"},
			{Path: "login.onlineText", Label: "在线状态文案", Type: "text", Group: "登录页 · 云朵播报"},
			{Path: "login.badge", Label: "徽章提示", Type: "text", Group: "登录页 · 登录卡片"},
			{Path: "login.button", Label: "主按钮文案", Type: "text", Group: "登录页 · 登录卡片"},
			{Path: "login.guardNote", Label: "底部说明", Type: "textarea", Group: "登录页 · 登录卡片"},
			{Path: "login.welcome", Label: "看板娘气泡主文案", Type: "text", Group: "登录页 · 看板娘"},
			{Path: "login.welcomeSub", Label: "看板娘气泡副文案", Type: "text", Group: "登录页 · 看板娘"},
			{Path: "login.tip", Label: "今日值班便签（支持换行）", Type: "textarea", Group: "登录页 · 看板娘"},
			{Path: "login.mascotHint", Label: "右下应援气泡", Type: "text", Group: "登录页 · 看板娘"},
			{Path: "sidebar.healthTitle", Label: "侧栏健康卡标题", Type: "text", Group: "后台侧栏"},
			{Path: "sidebar.tip", Label: "侧栏值班便签", Type: "textarea", Group: "后台侧栏"},
			{Path: "sidebar.mascotName", Label: "小云标题", Type: "text", Group: "后台侧栏"},
			{Path: "sidebar.mascotText", Label: "小云招呼语", Type: "text", Group: "后台侧栏"},
			{Path: "theme.accent", Label: "主色 · 樱粉", Type: "color", Group: "主题色"},
			{Path: "theme.accent2", Label: "辅色 · 天蓝", Type: "color", Group: "主题色"},
			{Path: "theme.lilac", Label: "点缀 · 薰衣草", Type: "color", Group: "主题色"},
			{Path: "theme.amber", Label: "点缀 · 蜜糖金", Type: "color", Group: "主题色"},
		}
	}
	return []StudioField{
		{Path: "brand.title", Label: "站点名称", Type: "text", Group: "品牌 Brand"},
		{Path: "brand.subtitle", Label: "用户端副标", Type: "text", Group: "品牌 Brand"},
		{Path: "hero.greeting", Label: "主欢迎语（不含用户名）", Type: "text", Group: "欢迎卡 Hero"},
		{Path: "hero.subtitle", Label: "欢迎卡说明", Type: "textarea", Group: "欢迎卡 Hero"},
		{Path: "hero.caption", Label: "「今日份风景」贴纸文字", Type: "text", Group: "欢迎卡 Hero"},
		{Path: "hero.image", Label: "欢迎卡右侧贴纸图", Type: "image", Group: "欢迎卡 Hero", Hint: "从媒体库选择；留空保留默认贴图"},
		{Path: "sidebar.stickyTag", Label: "照片便签标签", Type: "text", Group: "轮播照片便签"},
		{Path: "sidebar.captions", Label: "轮播四句文案（逗号分隔）", Type: "csv", Group: "轮播照片便签", Hint: "对应：蓝发Q版 → 紫发Q版 → 看板娘 → 女仆"},
		{Path: "sidebar.photoIntervalSec", Label: "轮播间隔（秒）", Type: "number", Group: "轮播照片便签", Min: 2, Max: 12},
		{Path: "music.note", Label: "音乐盒便签文字", Type: "text", Group: "兔耳云朵音乐盒"},
		{Path: "music.bubble", Label: "音乐盒气泡文字", Type: "text", Group: "兔耳云朵音乐盒"},
		{Path: "music.mascot", Label: "星云花园字幕", Type: "text", Group: "兔耳云朵音乐盒"},
		{Path: "decor.menuLabel", Label: "菜单手写标", Type: "text", Group: "手账装饰"},
		{Path: "decor.cursorText", Label: "欢迎卡旁小标", Type: "text", Group: "手账装饰"},
		{Path: "decor.collageEnabled", Label: "显示左侧手账拼贴（宽屏）", Type: "switch", Group: "手账装饰"},
		{Path: "decor.musicBoxEnabled", Label: "显示左下兔耳云朵音乐盒", Type: "switch", Group: "手账装饰"},
		{Path: "theme.accent", Label: "主色 · 樱粉", Type: "color", Group: "主题色"},
		{Path: "theme.accent2", Label: "辅色 · 天蓝", Type: "color", Group: "主题色"},
	}
}

func studioSiteDef(site string) (StudioSite, bool) {
	switch site {
	case "user":
		return StudioSite{Name: "user", Title: "用户端 · 手账星球", Description: "play.fmjj.top — 登录后的手账工作台", Fields: studioFieldList("user"), Defaults: studioDefaultUser()}, true
	case "admin":
		return StudioSite{Name: "admin", Title: "管理端 · 星云控制台", Description: "frp.fmjj.top — 管理后台与登录页", Fields: studioFieldList("admin"), Defaults: studioDefaultAdmin()}, true
	}
	return StudioSite{}, false
}

func (s *Server) studioRoot() string {
	if s.cfg.StudioDir != "" {
		return s.cfg.StudioDir
	}
	return "/opt/wwwroot/studio"
}

func studioClone(in map[string]any) map[string]any {
	b, _ := json.Marshal(in)
	var out map[string]any
	_ = json.Unmarshal(b, &out)
	if out == nil {
		out = map[string]any{}
	}
	return out
}

func studioDeepMerge(dst, src map[string]any) map[string]any {
	for k, v := range src {
		if vm, ok := v.(map[string]any); ok {
			if dm, ok := dst[k].(map[string]any); ok {
				dst[k] = studioDeepMerge(dm, vm)
				continue
			}
		}
		dst[k] = v
	}
	return dst
}

func studioReadMap(path string) (map[string]any, string) {
	b, err := os.ReadFile(path)
	if err != nil {
		return nil, ""
	}
	var m map[string]any
	if json.Unmarshal(b, &m) != nil || m == nil {
		return nil, ""
	}
	info, _ := os.Stat(path)
	mod := ""
	if info != nil {
		mod = info.ModTime().Format(time.RFC3339)
	}
	return m, mod
}

func studioWriteMap(path string, m map[string]any) error {
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		return err
	}
	b, err := json.MarshalIndent(m, "", "  ")
	if err != nil {
		return err
	}
	tmp := path + ".tmp"
	if err := os.WriteFile(tmp, b, 0o644); err != nil {
		return err
	}
	return os.Rename(tmp, path)
}

func (s *Server) studioEnsure(site string) (StudioSite, error) {
	def, ok := studioSiteDef(site)
	if !ok {
		return def, fmt.Errorf("unknown site")
	}
	dir := filepath.Join(s.studioRoot(), "sites", site)
	if err := os.MkdirAll(filepath.Join(dir, "history"), 0o755); err != nil {
		return def, err
	}
	_ = os.MkdirAll(filepath.Join(s.studioRoot(), "media"), 0o755)
	draftPath := filepath.Join(dir, "draft.json")
	if _, err := os.Stat(draftPath); os.IsNotExist(err) {
		_ = studioWriteMap(draftPath, studioClone(def.Defaults))
		_ = studioWriteMap(filepath.Join(dir, "published.json"), studioClone(def.Defaults))
	}
	return def, nil
}

func (s *Server) studioLoadDoc(site string) (StudioDoc, bool) {
	def, ok := studioSiteDef(site)
	if !ok {
		return StudioDoc{}, false
	}
	_, _ = s.studioEnsure(site)
	dir := filepath.Join(s.studioRoot(), "sites", site)
	draft, dmod := studioReadMap(filepath.Join(dir, "draft.json"))
	pub, pmod := studioReadMap(filepath.Join(dir, "published.json"))
	if draft == nil {
		draft = studioClone(def.Defaults)
	}
	if pub == nil {
		pub = studioClone(def.Defaults)
	}
	return StudioDoc{Site: site, Draft: draft, Published: pub, DraftUpdatedAt: dmod, PublishedAt: pmod}, true
}

// -------- HTTP helpers --------
func studioCORS(w http.ResponseWriter) {
	h := w.Header()
	h.Set("Access-Control-Allow-Origin", "*")
	h.Set("Access-Control-Allow-Headers", "Content-Type, Authorization")
	h.Set("Access-Control-Allow-Methods", "GET, POST, PUT, PATCH, DELETE, OPTIONS")
	h.Set("Access-Control-Max-Age", "600")
}

func studioJSON(w http.ResponseWriter, code int, v any) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(code)
	_ = json.NewEncoder(w).Encode(v)
}

func studioErr(w http.ResponseWriter, code int, msg string) {
	studioJSON(w, code, map[string]any{"error": map[string]any{"code": code, "message": msg}})
}

func studioPathValue(r *http.Request, key string) string {
	if v := r.PathValue(key); v != "" {
		return v
	}
	return r.URL.Query().Get(key)
}

var studioSiteName = regexp.MustCompile(`^[a-z0-9_-]{1,32}$`)
var studioFileSafe = regexp.MustCompile(`[^a-zA-Z0-9._-]+`)

func studioSafeName(name string) string {
	name = filepath.Base(strings.ReplaceAll(name, "\\", "/"))
	name = studioFileSafe.ReplaceAllString(name, "-")
	name = strings.TrimLeft(name, ".-")
	if name == "" {
		name = "image.jpg"
	}
	return name
}

// -------- 站点 / 内容 --------
func (s *Server) handleStudioSites(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	sites := []map[string]any{}
	for _, name := range []string{"user", "admin"} {
		def, _ := studioSiteDef(name)
		doc, _ := s.studioLoadDoc(name)
		sites = append(sites, map[string]any{"name": def.Name, "title": def.Title, "description": def.Description, "fields": def.Fields, "defaults": def.Defaults, "draftUpdatedAt": doc.DraftUpdatedAt, "publishedAt": doc.PublishedAt})
	}
	studioJSON(w, http.StatusOK, map[string]any{"sites": sites})
}

func (s *Server) handleStudioGet(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	site := studioPathValue(r, "site")
	if !studioSiteName.MatchString(site) {
		studioErr(w, 400, "invalid site")
		return
	}
	def, ok := studioSiteDef(site)
	if !ok {
		studioErr(w, 404, "site not found")
		return
	}
	doc, _ := s.studioLoadDoc(site)
	hist := []string{}
	entries, _ := os.ReadDir(filepath.Join(s.studioRoot(), "sites", site, "history"))
	for _, e := range entries {
		if !e.IsDir() && strings.HasSuffix(e.Name(), ".json") {
			hist = append(hist, strings.TrimSuffix(e.Name(), ".json"))
		}
	}
	sort.Sort(sort.Reverse(sort.StringSlice(hist)))
	if len(hist) > 20 {
		hist = hist[:20]
	}
	studioJSON(w, http.StatusOK, map[string]any{"site": def.Name, "title": def.Title, "description": def.Description, "fields": def.Fields, "defaults": def.Defaults, "draft": doc.Draft, "published": doc.Published, "draftUpdatedAt": doc.DraftUpdatedAt, "publishedAt": doc.PublishedAt, "history": hist})
}

func (s *Server) studioSaveDraft(site string, patch map[string]any) (StudioDoc, error) {
	if _, ok := studioSiteDef(site); !ok {
		return StudioDoc{}, fmt.Errorf("site not found")
	}
	_, _ = s.studioEnsure(site)
	doc, _ := s.studioLoadDoc(site)
	draft := studioDeepMerge(studioClone(doc.Draft), patch)
	if err := studioWriteMap(filepath.Join(s.studioRoot(), "sites", site, "draft.json"), draft); err != nil {
		return StudioDoc{}, err
	}
	doc.Draft = draft
	out, _ := s.studioLoadDoc(site)
	return out, nil
}

func (s *Server) handleStudioContent(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	site := studioPathValue(r, "site")
	if !studioSiteName.MatchString(site) {
		studioErr(w, 400, "invalid site")
		return
	}
	if _, ok := studioSiteDef(site); !ok {
		studioErr(w, 404, "site not found")
		return
	}
	switch r.Method {
	case http.MethodGet:
		doc, _ := s.studioLoadDoc(site)
		studioJSON(w, 200, doc)
	case http.MethodPut, http.MethodPost, http.MethodPatch:
		r.Body = http.MaxBytesReader(w, r.Body, 1<<20)
		var body struct {
			Content map[string]any `json:"content"`
			Patch   map[string]any `json:"patch"`
		}
		if err := json.NewDecoder(r.Body).Decode(&body); err != nil {
			studioErr(w, 400, "invalid json")
			return
		}
		patch := body.Content
		if patch == nil {
			patch = body.Patch
		}
		if patch == nil {
			studioErr(w, 400, "content required")
			return
		}
		doc, err := s.studioSaveDraft(site, patch)
		if err != nil {
			studioErr(w, 500, err.Error())
			return
		}
		studioJSON(w, 200, doc)
	default:
		studioErr(w, 405, "method not allowed")
	}
}

func (s *Server) studioPublish(site string) (StudioDoc, error) {
	def, ok := studioSiteDef(site)
	if !ok {
		return StudioDoc{}, fmt.Errorf("site not found")
	}
	doc, _ := s.studioLoadDoc(site)
	dir := filepath.Join(s.studioRoot(), "sites", site)
	pub := studioClone(doc.Draft)
	if err := studioWriteMap(filepath.Join(dir, "published.json"), pub); err != nil {
		return StudioDoc{}, err
	}
	ts := time.Now().Format("20060102-150405.000")
	_ = studioWriteMap(filepath.Join(dir, "history", ts+".json"), pub)
	// 同步到对应站点的 content.json（playd/前端可按需读取；失败不阻塞）
	if def.Name == "user" || def.Name == "admin" {
		target := filepath.Join(filepath.Dir(s.studioRoot()), "lanqiao-"+site, "content.json")
		_ = studioWriteMap(target, pub)
	}
	out, _ := s.studioLoadDoc(site)
	return out, nil
}

func (s *Server) handleStudioPublish(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	if r.Method != http.MethodPost {
		studioErr(w, 405, "method not allowed")
		return
	}
	site := studioPathValue(r, "site")
	if !studioSiteName.MatchString(site) {
		studioErr(w, 400, "invalid site")
		return
	}
	doc, err := s.studioPublish(site)
	if err != nil {
		studioErr(w, 404, err.Error())
		return
	}
	studioJSON(w, 200, doc)
}

func (s *Server) studioRollback(site, version string) (StudioDoc, error) {
	if !studioSiteName.MatchString(site) {
		return StudioDoc{}, fmt.Errorf("invalid site")
	}
	if version == "" || strings.ContainsAny(version, `/\`) || strings.Contains(version, "..") {
		return StudioDoc{}, fmt.Errorf("invalid version")
	}
	path := filepath.Join(s.studioRoot(), "sites", site, "history", version+".json")
	m, _ := studioReadMap(path)
	if m == nil {
		return StudioDoc{}, fmt.Errorf("version not found")
	}
	if err := studioWriteMap(filepath.Join(s.studioRoot(), "sites", site, "draft.json"), studioClone(m)); err != nil {
		return StudioDoc{}, err
	}
	return s.studioPublish(site)
}

func (s *Server) handleStudioRollback(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	if r.Method != http.MethodPost {
		studioErr(w, 405, "method not allowed")
		return
	}
	site := studioPathValue(r, "site")
	var body struct{ Version string `json:"version"` }
	_ = json.NewDecoder(r.Body).Decode(&body)
	doc, err := s.studioRollback(site, body.Version)
	if err != nil {
		studioErr(w, 400, err.Error())
		return
	}
	studioJSON(w, 200, doc)
}

// 公开读取：已发布内容（供用户端/管理端运行时读取，CORS *）
func (s *Server) handleStudioPublic(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	site := studioPathValue(r, "site")
	def, ok := studioSiteDef(site)
	if !ok {
		studioErr(w, 404, "site not found")
		return
	}
	_, _ = s.studioEnsure(site)
	pub, _ := studioReadMap(filepath.Join(s.studioRoot(), "sites", site, "published.json"))
	if pub == nil {
		pub = def.Defaults
	}
	w.Header().Set("Cache-Control", "no-store")
	studioJSON(w, 200, pub)
}

// -------- 媒体库 --------
var studioImageExt = map[string]bool{".jpg": true, ".jpeg": true, ".png": true, ".gif": true, ".webp": true}

func (s *Server) handleStudioMediaList(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	dir := filepath.Join(s.studioRoot(), "media")
	_ = os.MkdirAll(dir, 0o755)
	entries, _ := os.ReadDir(dir)
	items := []map[string]any{}
	for _, e := range entries {
		if e.IsDir() || !studioImageExt[strings.ToLower(filepath.Ext(e.Name()))] {
			continue
		}
		info, _ := e.Info()
		item := map[string]any{"name": e.Name(), "url": "/studio-media/" + e.Name()}
		if info != nil {
			item["size"] = info.Size()
			item["modTime"] = info.ModTime().Format(time.RFC3339)
		}
		items = append(items, item)
	}
	sort.Slice(items, func(i, j int) bool { return items[i]["modTime"].(string) > items[j]["modTime"].(string) })
	studioJSON(w, 200, map[string]any{"items": items})
}

func (s *Server) handleStudioMediaUpload(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	if r.Method != http.MethodPost {
		studioErr(w, 405, "method not allowed")
		return
	}
	dir := filepath.Join(s.studioRoot(), "media")
	_ = os.MkdirAll(dir, 0o755)
	r.Body = http.MaxBytesReader(w, r.Body, 16<<20)
	var name string
	var data []byte
	if strings.HasPrefix(r.Header.Get("Content-Type"), "multipart/") {
		if err := r.ParseMultipartForm(16 << 20); err != nil {
			studioErr(w, 400, "upload too large or invalid form")
			return
		}
		file, header, err := r.FormFile("file")
		if err != nil {
			studioErr(w, 400, "file field required")
			return
		}
		defer file.Close()
		data, _ = io.ReadAll(file)
		name = r.FormValue("name")
		if name == "" && header != nil {
			name = header.Filename
		}
	} else {
		data, _ = io.ReadAll(r.Body)
		name = r.URL.Query().Get("name")
	}
	if len(data) == 0 {
		studioErr(w, 400, "empty file")
		return
	}
	if name == "" {
		name = fmt.Sprintf("upload-%d.jpg", time.Now().Unix())
	}
	safe := studioSafeName(name)
	ext := strings.ToLower(filepath.Ext(safe))
	if ext == "" {
		safe += ".jpg"
		ext = ".jpg"
	}
	if !studioImageExt[ext] {
		studioErr(w, 400, "unsupported image type")
		return
	}
	if err := os.WriteFile(filepath.Join(dir, safe), data, 0o644); err != nil {
		studioErr(w, 500, err.Error())
		return
	}
	studioJSON(w, 200, map[string]any{"name": safe, "url": "/studio-media/" + safe, "size": len(data)})
}

func (s *Server) handleStudioMediaGet(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	name := studioSafeName(studioPathValue(r, "name"))
	if !studioImageExt[strings.ToLower(filepath.Ext(name))] {
		http.NotFound(w, r)
		return
	}
	path := filepath.Join(s.studioRoot(), "media", name)
	if _, err := os.Stat(path); err != nil {
		http.NotFound(w, r)
		return
	}
	w.Header().Set("Cache-Control", "public, max-age=300")
	http.ServeFile(w, r, path)
}

func studioCropImage(src image.Image, x, y, cw, ch int) image.Image {
	b := src.Bounds()
	if x < 0 {
		x = 0
	}
	if y < 0 {
		y = 0
	}
	if x > b.Dx()-1 {
		x = b.Dx() - 1
	}
	if y > b.Dy()-1 {
		y = b.Dy() - 1
	}
	if cw < 1 {
		cw = 1
	}
	if ch < 1 {
		ch = 1
	}
	if x+cw > b.Dx() {
		cw = b.Dx() - x
	}
	if y+ch > b.Dy() {
		ch = b.Dy() - y
	}
	type subImager interface{ SubImage(r image.Rectangle) image.Image }
	if si, ok := src.(subImager); ok {
		return si.SubImage(image.Rect(b.Min.X+x, b.Min.Y+y, b.Min.X+x+cw, b.Min.Y+y+ch))
	}
	out := image.NewRGBA(image.Rect(0, 0, cw, ch))
	for yy := 0; yy < ch; yy++ {
		for xx := 0; xx < cw; xx++ {
			out.Set(xx, yy, src.At(b.Min.X+x+xx, b.Min.Y+y+yy))
		}
	}
	return out
}

func (s *Server) studioCrop(name string, x, y, cw, ch int) (map[string]any, error) {
	name = studioSafeName(name)
	dir := filepath.Join(s.studioRoot(), "media")
	f, err := os.Open(filepath.Join(dir, name))
	if err != nil {
		return nil, fmt.Errorf("image not found")
	}
	defer f.Close()
	img, _, err := image.Decode(f)
	if err != nil {
		return nil, fmt.Errorf("cannot decode image (支持 jpg/png/gif)")
	}
	cropped := studioCropImage(img, x, y, cw, ch)
	outName := strings.TrimSuffix(name, filepath.Ext(name)) + fmt.Sprintf("-crop-%d.jpg", time.Now().Unix())
	out, err := os.Create(filepath.Join(dir, outName))
	if err != nil {
		return nil, err
	}
	if err := jpeg.Encode(out, cropped, &jpeg.Options{Quality: 90}); err != nil {
		out.Close()
		return nil, err
	}
	_ = out.Close()
	return map[string]any{"name": outName, "url": "/studio-media/" + outName, "width": cropped.Bounds().Dx(), "height": cropped.Bounds().Dy()}, nil
}

var _ = gif.Decode
var _ = png.Decode

func (s *Server) handleStudioMediaCrop(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	if r.Method != http.MethodPost {
		studioErr(w, 405, "method not allowed")
		return
	}
	var body struct {
		Name   string `json:"name"`
		X      int    `json:"x"`
		Y      int    `json:"y"`
		Width  int    `json:"width"`
		Height int    `json:"height"`
	}
	if err := json.NewDecoder(r.Body).Decode(&body); err != nil {
		studioErr(w, 400, "invalid json")
		return
	}
	item, err := s.studioCrop(body.Name, body.X, body.Y, body.Width, body.Height)
	if err != nil {
		studioErr(w, 400, err.Error())
		return
	}
	studioJSON(w, 200, item)
}

// 删除媒体库图片（已被内容引用的旧 URL 会失效，需在设计中另行替换）
func (s *Server) studioDeleteMedia(name string) error {
	safe := studioSafeName(name)
	if !studioImageExt[strings.ToLower(filepath.Ext(safe))] {
		return fmt.Errorf("unsupported image type")
	}
	path := filepath.Join(s.studioRoot(), "media", safe)
	if _, err := os.Stat(path); err != nil {
		return fmt.Errorf("image not found")
	}
	return os.Remove(path)
}

func (s *Server) handleStudioMediaDelete(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	if r.Method != http.MethodDelete {
		studioErr(w, 405, "method not allowed")
		return
	}
	name := studioPathValue(r, "name")
	if err := s.studioDeleteMedia(name); err != nil {
		studioErr(w, 400, err.Error())
		return
	}
	studioJSON(w, 200, map[string]any{"ok": true, "deleted": studioSafeName(name)})
}

// 把 base64 图片写入媒体库（供 DSH MCP 上传生成的图片）；返回可写入内容字段的 URL。
func (s *Server) studioUploadBase64(name, dataBase64 string) (map[string]any, error) {
	if strings.Contains(dataBase64, ",") && strings.HasPrefix(strings.ToLower(dataBase64[:minInt(len(dataBase64), 40)]), "data:") {
		if i := strings.IndexByte(dataBase64, ','); i >= 0 {
			dataBase64 = dataBase64[i+1:]
		}
	}
	data, err := base64.StdEncoding.DecodeString(strings.TrimSpace(dataBase64))
	if err != nil {
		return nil, fmt.Errorf("invalid base64 data: %v", err)
	}
	if len(data) == 0 {
		return nil, fmt.Errorf("empty image data")
	}
	if len(data) > 8<<20 {
		return nil, fmt.Errorf("image too large (max 8MB)")
	}
	if strings.TrimSpace(name) == "" {
		name = fmt.Sprintf("mcp-upload-%d.jpg", time.Now().Unix())
	}
	safe := studioSafeName(name)
	ext := strings.ToLower(filepath.Ext(safe))
	if ext == "" {
		safe += ".jpg"
		ext = ".jpg"
	}
	if ext == ".jpeg" {
		ext = ".jpg"
	}
	if !studioImageExt[ext] {
		return nil, fmt.Errorf("unsupported image type (jpg/png/gif/webp)")
	}
	dir := filepath.Join(s.studioRoot(), "media")
	if err := os.MkdirAll(dir, 0o755); err != nil {
		return nil, err
	}
	if err := os.WriteFile(filepath.Join(dir, safe), data, 0o644); err != nil {
		return nil, err
	}
	return map[string]any{"name": safe, "url": "/studio-media/" + safe, "size": len(data)}, nil
}

func minInt(a, b int) int {
	if a < b {
		return a
	}
	return b
}

// -------- MCP Server（Streamable HTTP，JSON-RPC 2.0） --------
type mcpRequest struct {
	JSONRPC string          `json:"jsonrpc"`
	ID      json.RawMessage `json:"id,omitempty"`
	Method  string          `json:"method"`
	Params  json.RawMessage `json:"params,omitempty"`
}

func mcpTextResult(v any, isErr bool) map[string]any {
	var text string
	if s, ok := v.(string); ok {
		text = s
	} else {
		b, _ := json.MarshalIndent(v, "", "  ")
		text = string(b)
	}
	return map[string]any{"content": []map[string]any{{"type": "text", "text": text}}, "isError": isErr}
}

func (s *Server) mcpAuthorized(r *http.Request) bool {
	token := strings.TrimSpace(s.cfg.MCPToken)
	if token == "" {
		return false
	}
	auth := strings.TrimSpace(r.Header.Get("Authorization"))
	if strings.HasPrefix(strings.ToLower(auth), "bearer ") {
		auth = strings.TrimSpace(auth[7:])
	}
	if subtle.ConstantTimeCompare([]byte(auth), []byte(token)) == 1 {
		return true
	}
	if q := r.URL.Query().Get("token"); q != "" && subtle.ConstantTimeCompare([]byte(q), []byte(token)) == 1 {
		return true
	}
	return false
}

func (s *Server) handleMCP(w http.ResponseWriter, r *http.Request) {
	studioCORS(w)
	if r.Method == http.MethodOptions {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	if !s.mcpAuthorized(r) {
		w.Header().Set("WWW-Authenticate", `Bearer realm="lanqiao-studio"`)
		studioErr(w, http.StatusUnauthorized, "MCP token required (LQ_MCP_TOKEN)")
		return
	}
	if r.Method == http.MethodGet {
		studioJSON(w, 200, map[string]any{"server": "lanqiao-studio", "transport": "streamable-http", "usage": "POST JSON-RPC 2.0 with Authorization: Bearer <LQ_MCP_TOKEN>"})
		return
	}
	if r.Method != http.MethodPost {
		studioErr(w, 405, "method not allowed")
		return
	}
	r.Body = http.MaxBytesReader(w, r.Body, 2<<20)
	var req mcpRequest
	if err := json.NewDecoder(r.Body).Decode(&req); err != nil {
		studioJSON(w, 400, map[string]any{"jsonrpc": "2.0", "id": nil, "error": map[string]any{"code": -32700, "message": "parse error"}})
		return
	}
	// notifications（无 id）不需要响应体
	if len(req.ID) == 0 || string(req.ID) == "null" {
		w.WriteHeader(http.StatusAccepted)
		return
	}
	ok := func(result any) {
		studioJSON(w, 200, map[string]any{"jsonrpc": "2.0", "id": req.ID, "result": result})
	}
	fail := func(code int, msg string) {
		studioJSON(w, 200, map[string]any{"jsonrpc": "2.0", "id": req.ID, "error": map[string]any{"code": code, "message": msg}})
	}
	switch req.Method {
	case "initialize":
		ok(map[string]any{"protocolVersion": "2025-03-26", "capabilities": map[string]any{"tools": map[string]any{}}, "serverInfo": map[string]any{"name": "lanqiao-studio", "version": "1.0.0"}, "instructions": "岚桥设计工作室 MCP：可读取/修改/发布/回滚用户端与管理端网页文案、主题色、媒体图片并裁剪图片。修改先写入草稿，调用 studio_publish 后才对外生效。"})
	case "ping":
		ok(map[string]any{})
	case "tools/list":
		ok(map[string]any{"tools": mcpToolDefs()})
	case "tools/call":
		var params struct {
			Name      string         `json:"name"`
			Arguments map[string]any `json:"arguments"`
		}
		if err := json.Unmarshal(req.Params, &params); err != nil {
			fail(-32602, "invalid params")
			return
		}
		res, err := s.mcpCallTool(params.Name, params.Arguments)
		if err != nil {
			ok(mcpTextResult(map[string]any{"error": err.Error()}, true))
			return
		}
		ok(mcpTextResult(res, false))
	default:
		fail(-32601, "method not found: "+req.Method)
	}
}

func mcpToolDefs() []map[string]any {
	siteProp := map[string]any{"type": "string", "enum": []string{"user", "admin"}, "description": "站点：user=用户端 play.fmjj.top；admin=管理端 frp.fmjj.top"}
	return []map[string]any{
		{"name": "studio_list_sites", "description": "列出可编辑的站点（user / admin）、字段说明与默认值。", "inputSchema": map[string]any{"type": "object", "properties": map[string]any{}}},
		{"name": "studio_get_content", "description": "读取某站点当前草稿与已发布内容、字段 schema、历史版本列表。", "inputSchema": map[string]any{"type": "object", "properties": map[string]any{"site": siteProp}, "required": []string{"site"}}},
		{"name": "studio_update_content", "description": "把一个 JSON 补丁深度合并进草稿（不改变线上；发布请用 studio_publish）。例如 {\"hero\":{\"greeting\":\"晚上好\"}}。", "inputSchema": map[string]any{"type": "object", "properties": map[string]any{"site": siteProp, "patch": map[string]any{"type": "object", "description": "要合并的内容补丁（JSON object）"}}, "required": []string{"site", "patch"}}},
		{"name": "studio_publish", "description": "发布草稿：写入 published.json、生成历史版本，并同步 content.json 到 wwwroot 对应站点目录；用户端刷新后生效。", "inputSchema": map[string]any{"type": "object", "properties": map[string]any{"site": siteProp}, "required": []string{"site"}}},
		{"name": "studio_rollback", "description": "回滚到指定历史版本（版本号取 studio_get_content 的 history）。", "inputSchema": map[string]any{"type": "object", "properties": map[string]any{"site": siteProp, "version": map[string]any{"type": "string"}}, "required": []string{"site", "version"}}},
		{"name": "studio_list_media", "description": "列出媒体库图片（name / url / size / modTime）。", "inputSchema": map[string]any{"type": "object", "properties": map[string]any{}}},
		{"name": "studio_crop_media", "description": "裁剪媒体库中的图片（像素坐标 x,y,width,height），生成新 jpg 并返回 /studio-media/<name> URL；可写入 image 字段。", "inputSchema": map[string]any{"type": "object", "properties": map[string]any{"name": map[string]any{"type": "string"}, "x": map[string]any{"type": "integer"}, "y": map[string]any{"type": "integer"}, "width": map[string]any{"type": "integer"}, "height": map[string]any{"type": "integer"}}, "required": []string{"name", "x", "y", "width", "height"}}},
		{"name": "studio_upload_media", "description": "上传一张 base64 编码的图片到工作室媒体库（jpg/png/gif/webp，≤8MB），返回 /studio-media/<name> URL；可随后写入 content 的图片字段。", "inputSchema": map[string]any{"type": "object", "properties": map[string]any{"name": map[string]any{"type": "string", "description": "文件名，如 hero.png"}, "dataBase64": map[string]any{"type": "string", "description": "图片 base64（可带 data:image/...;base64, 前缀）"}}, "required": []string{"name", "dataBase64"}}},
		{"name": "studio_delete_media", "description": "从媒体库删除指定图片文件（会同时让引用它的 URL 失效，请先确认内容中未使用）。", "inputSchema": map[string]any{"type": "object", "properties": map[string]any{"name": map[string]any{"type": "string"}}, "required": []string{"name"}}},
		{"name": "studio_set_theme", "description": "快捷设置站点主题色（accent 樱粉 / accent2 天蓝 / lilac 薰衣草 / amber 蜜糖金，十六进制；仅写入草稿，需 studio_publish 发布）。", "inputSchema": map[string]any{"type": "object", "properties": map[string]any{"site": siteProp, "accent": map[string]any{"type": "string"}, "accent2": map[string]any{"type": "string"}, "lilac": map[string]any{"type": "string"}, "amber": map[string]any{"type": "string"}}, "required": []string{"site"}}},
	}
}

func mcpStr(args map[string]any, key string) string {
	if v, ok := args[key]; ok {
		if s, ok := v.(string); ok {
			return strings.TrimSpace(s)
		}
	}
	return ""
}

func mcpInt(args map[string]any, key string) int {
	if v, ok := args[key]; ok {
		switch n := v.(type) {
		case float64:
			return int(n)
		case int:
			return n
		}
	}
	return 0
}

func (s *Server) mcpCallTool(name string, args map[string]any) (any, error) {
	if args == nil {
		args = map[string]any{}
	}
	switch name {
	case "studio_list_sites":
		out := []map[string]any{}
		for _, n := range []string{"user", "admin"} {
			def, _ := studioSiteDef(n)
			doc, _ := s.studioLoadDoc(n)
			out = append(out, map[string]any{"name": def.Name, "title": def.Title, "description": def.Description, "fields": def.Fields, "defaults": def.Defaults, "draftUpdatedAt": doc.DraftUpdatedAt, "publishedAt": doc.PublishedAt})
		}
		return map[string]any{"sites": out}, nil
	case "studio_get_content":
		site := mcpStr(args, "site")
		def, ok := studioSiteDef(site)
		if !ok {
			return nil, fmt.Errorf("unknown site: %s (use user or admin)", site)
		}
		doc, _ := s.studioLoadDoc(site)
		hist := []string{}
		if entries, err := os.ReadDir(filepath.Join(s.studioRoot(), "sites", site, "history")); err == nil {
			for _, e := range entries {
				if !e.IsDir() && strings.HasSuffix(e.Name(), ".json") {
					hist = append(hist, strings.TrimSuffix(e.Name(), ".json"))
				}
			}
		}
		sort.Sort(sort.Reverse(sort.StringSlice(hist)))
		return map[string]any{"site": site, "title": def.Title, "fields": def.Fields, "draft": doc.Draft, "published": doc.Published, "draftUpdatedAt": doc.DraftUpdatedAt, "publishedAt": doc.PublishedAt, "history": hist}, nil
	case "studio_update_content", "studio_set_theme":
		site := mcpStr(args, "site")
		patch, _ := args["patch"].(map[string]any)
		if name == "studio_set_theme" && patch == nil {
			theme := map[string]any{}
			for _, k := range []string{"accent", "accent2", "lilac", "amber"} {
				if v, ok := args[k]; ok {
					theme[k] = v
				}
			}
			patch = map[string]any{"theme": theme}
		}
		if patch == nil {
			return nil, fmt.Errorf("patch (JSON object) is required")
		}
		doc, err := s.studioSaveDraft(site, patch)
		if err != nil {
			return nil, err
		}
		return map[string]any{"ok": true, "note": "已保存到草稿，未发布；调用 studio_publish 后生效", "draft": doc.Draft, "draftUpdatedAt": doc.DraftUpdatedAt}, nil
	case "studio_publish":
		site := mcpStr(args, "site")
		doc, err := s.studioPublish(site)
		if err != nil {
			return nil, err
		}
		return map[string]any{"ok": true, "publishedAt": doc.PublishedAt, "published": doc.Published}, nil
	case "studio_rollback":
		site := mcpStr(args, "site")
		version := mcpStr(args, "version")
		doc, err := s.studioRollback(site, version)
		if err != nil {
			return nil, err
		}
		return map[string]any{"ok": true, "rolledBackTo": version, "publishedAt": doc.PublishedAt, "published": doc.Published}, nil
	case "studio_list_media":
		dir := filepath.Join(s.studioRoot(), "media")
		_ = os.MkdirAll(dir, 0o755)
		entries, _ := os.ReadDir(dir)
		items := []map[string]any{}
		for _, e := range entries {
			if e.IsDir() || !studioImageExt[strings.ToLower(filepath.Ext(e.Name()))] {
				continue
			}
			info, _ := e.Info()
			item := map[string]any{"name": e.Name(), "url": "/studio-media/" + e.Name()}
			if info != nil {
				item["size"] = info.Size()
			}
			items = append(items, item)
		}
		return map[string]any{"items": items}, nil
	case "studio_crop_media":
		item, err := s.studioCrop(mcpStr(args, "name"), mcpInt(args, "x"), mcpInt(args, "y"), mcpInt(args, "width"), mcpInt(args, "height"))
		if err != nil {
			return nil, err
		}
		return item, nil
	case "studio_upload_media":
		item, err := s.studioUploadBase64(mcpStr(args, "name"), mcpStr(args, "dataBase64"))
		if err != nil {
			return nil, err
		}
		return item, nil
	case "studio_delete_media":
		name := mcpStr(args, "name")
		if err := s.studioDeleteMedia(name); err != nil {
			return nil, err
		}
		return map[string]any{"ok": true, "deleted": studioSafeName(name)}, nil
	}
	return nil, fmt.Errorf("unknown tool: %s", name)
}
