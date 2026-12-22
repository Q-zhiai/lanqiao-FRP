// Package frps implements a read-only client for the frps v0.72.1 Admin API
// plus a poller that maintains an in-memory snapshot of main-tunnel/rule state
// and writes traffic samples and transition events into the store.
package frps

import (
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"strings"
	"time"
)

// ServerInfo mirrors GET /api/serverinfo.
type ServerInfo struct {
	Version         string         `json:"version"`
	BindPort        int            `json:"bindPort"`
	VhostHTTPPort   int            `json:"vhostHTTPPort"`
	TotalTrafficIn  int64          `json:"totalTrafficIn"`
	TotalTrafficOut int64          `json:"totalTrafficOut"`
	CurConns        int            `json:"curConns"`
	ClientCounts    int            `json:"clientCounts"`
	ProxyTypeCount  map[string]int `json:"proxyTypeCount"`
	AllowPortsStr   string         `json:"allowPortsStr"`
	SubdomainHost   string         `json:"subdomainHost"`
}

// ClientInfo mirrors one entry of GET /api/clients.
type ClientInfo struct {
	Key             string `json:"key"`
	User            string `json:"user"`
	ClientID        string `json:"clientID"`
	Version         string `json:"version"`
	Hostname        string `json:"hostname"`
	ClientIP        string `json:"clientIP"`
	Online          bool   `json:"online"`
	LastConnectedAt int64  `json:"lastConnectedAt"`
}

// ProxyInfo mirrors one entry of GET /api/proxy/{http,tcp,udp}.
type ProxyInfo struct {
	Name            string `json:"name"`
	User            string `json:"user"`
	ClientID        string `json:"clientID"`
	Status          string `json:"status"`
	TodayTrafficIn  int64  `json:"todayTrafficIn"`
	TodayTrafficOut int64  `json:"todayTrafficOut"`
	CurConns        int    `json:"curConns"`
	LastStartTime   string `json:"lastStartTime"` // "MM-DD HH:MM:SS" in server local time
	LastCloseTime   string `json:"lastCloseTime"`
}

// Client is a minimal frps Admin API client.
type Client struct {
	baseURL  string
	user     string
	password string
	hc       *http.Client
}

func NewClient(baseURL, user, password string) *Client {
	return &Client{
		baseURL:  strings.TrimRight(baseURL, "/"),
		user:     user,
		password: password,
		hc:       &http.Client{Timeout: 4 * time.Second},
	}
}

func (c *Client) get(path string, out any) error {
	req, err := http.NewRequest(http.MethodGet, c.baseURL+path, nil)
	if err != nil {
		return err
	}
	if c.user != "" {
		req.SetBasicAuth(c.user, c.password)
	}
	resp, err := c.hc.Do(req)
	if err != nil {
		return err
	}
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusOK {
		body, _ := io.ReadAll(io.LimitReader(resp.Body, 512))
		return fmt.Errorf("frps api %s status %d: %s", path, resp.StatusCode, strings.TrimSpace(string(body)))
	}
	return json.NewDecoder(resp.Body).Decode(out)
}

func (c *Client) ServerInfo() (*ServerInfo, error) {
	var si ServerInfo
	if err := c.get("/api/serverinfo", &si); err != nil {
		return nil, err
	}
	return &si, nil
}

func (c *Client) Clients() ([]ClientInfo, error) {
	var out []ClientInfo
	if err := c.get("/api/clients", &out); err != nil {
		return nil, err
	}
	return out, nil
}

func (c *Client) Proxies(typ string) ([]ProxyInfo, error) {
	var wrapper struct {
		Proxies []ProxyInfo `json:"proxies"`
	}
	if err := c.get("/api/proxy/"+typ, &wrapper); err != nil {
		return nil, err
	}
	return wrapper.Proxies, nil
}

// ProxyName is the name written into frpc config for a rule.
func ProxyName(tunnelID, ruleID string) string {
	return "lq-" + tunnelID + "--" + ruleID
}

// User is the frpc `user` for a main tunnel.
func User(tunnelID string) string {
	return "lq-" + tunnelID
}

// ParseStartTime parses frps "MM-DD HH:MM:SS" (server local time) into UTC.
// frps omits the year, so it is taken from the reference time; if the given
// date lies far in the future relative to ref (e.g. 12-31 read on 01-01), the
// previous year is assumed.
func ParseStartTime(s string, ref time.Time) time.Time {
	s = strings.TrimSpace(s)
	if s == "" {
		return time.Time{}
	}
	loc := ref.Location()
	if t, err := time.ParseInLocation("01-02 15:04:05", s, loc); err == nil {
		t = time.Date(ref.Year(), t.Month(), t.Day(), t.Hour(), t.Minute(), t.Second(), 0, loc)
		if t.After(ref.Add(24 * time.Hour)) {
			t = t.AddDate(-1, 0, 0)
		}
		return t
	}
	if t, err := time.ParseInLocation("2006-01-02 15:04:05", s, loc); err == nil {
		return t
	}
	return time.Time{}
}
