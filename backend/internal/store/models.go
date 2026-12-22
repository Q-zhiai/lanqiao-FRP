package store

// Tunnel is the persistent main-tunnel record (one server = one main tunnel).
type Tunnel struct {
	ID        string `json:"id"`
	Name      string `json:"name"`
	Note      string `json:"note"`
	AgentKey  string `json:"-"` // plaintext, never returned by list APIs
	Enabled   bool   `json:"enabled"`
	CreatedAt string `json:"created_at"`
	UpdatedAt string `json:"updated_at"`
}

// Rule is a single port mapping inside a main tunnel.
type Rule struct {
	ID         string `json:"id"`
	TunnelID   string `json:"tunnel_id"`
	Name       string `json:"name"`
	Type       string `json:"type"`   // http | tcp | udp
	Domain     string `json:"domain"` // http only: full hostname
	LocalIP    string `json:"local_ip"`
	LocalPort  int    `json:"local_port"`
	RemotePort int    `json:"remote_port"` // tcp/udp only
	Enabled    bool   `json:"enabled"`
	CreatedAt  string `json:"created_at"`
	UpdatedAt  string `json:"updated_at"`
}

// Audit is an activity-log entry.
type Audit struct {
	ID       int64  `json:"id"`
	Ts       string `json:"ts"`
	Category string `json:"category"` // tunnel|system|auth|gateway
	Action   string `json:"action"`
	Target   string `json:"target"`
	Detail   string `json:"detail"`
	Actor    string `json:"actor"`
}

// Sample is an aggregated traffic bucket (hour-aligned unix seconds).
// tunnel_id column now stores the rule ID (r_xxx); traffic is per-rule and
// later summed up to the main tunnel.
type Sample struct {
	Ts         int64  `json:"ts"`
	RuleID     string `json:"tunnel_id"`
	TrafficIn  int64  `json:"traffic_in"`
	TrafficOut int64  `json:"traffic_out"`
	Conns      int64  `json:"conns"`
}

// Event is a main-tunnel / rule online/offline transition event.
// node_id column now stores the main tunnel ID, tunnel_id stores the rule ID.
type Event struct {
	ID       int64  `json:"id"`
	Ts       string `json:"ts"`
	TunnelID string `json:"node_id"`
	RuleID   string `json:"tunnel_id"`
	Type     string `json:"type"` // online | offline
	Message  string `json:"message"`
}
