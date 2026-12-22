// Package host reads Linux host metrics and degrades gracefully on Windows.
package host

import (
	"bufio"
	"os"
	"runtime"
	"strconv"
	"strings"
	"sync"
	"time"
)

// Metrics is the host metrics snapshot returned to the overview API.
type Metrics struct {
	CPUPct    float64 `json:"cpu_pct"`
	MemUsed   int64   `json:"mem_used"`
	MemTotal  int64   `json:"mem_total"`
	DiskUsed  int64   `json:"disk_used"`
	DiskTotal int64   `json:"disk_total"`
	UptimeSec int64   `json:"uptime_sec"`
	Load1     float64 `json:"load1"`
	Cores     int     `json:"cores"`
}

type sampler struct {
	mu       sync.Mutex
	prevIdle uint64
	prevTot  uint64
	cpuPct   float64
}

var global = &sampler{}

// SampleCPU reads /proc/stat once and updates the cached CPU usage percentage.
func SampleCPU() {
	if runtime.GOOS == "windows" {
		return
	}
	idle, total, err := readCPUStat()
	if err != nil {
		return
	}
	global.mu.Lock()
	defer global.mu.Unlock()
	if global.prevTot == 0 || total <= global.prevTot {
		global.prevIdle, global.prevTot = idle, total
		return
	}
	dIdle := idle - global.prevIdle
	dTot := total - global.prevTot
	if dTot == 0 {
		return
	}
	global.cpuPct = 100.0 * (1 - float64(dIdle)/float64(dTot))
	global.prevIdle, global.prevTot = idle, total
}

func readCPUStat() (idle, total uint64, err error) {
	f, err := os.Open("/proc/stat")
	if err != nil {
		return 0, 0, err
	}
	defer f.Close()
	sc := bufio.NewScanner(f)
	if !sc.Scan() {
		return 0, 0, sc.Err()
	}
	fields := strings.Fields(sc.Text())
	if len(fields) < 8 || fields[0] != "cpu" {
		return 0, 0, os.ErrNotExist
	}
	var vals []uint64
	for _, f := range fields[1:] {
		v, e := strconv.ParseUint(f, 10, 64)
		if e != nil {
			return 0, 0, e
		}
		vals = append(vals, v)
	}
	idle = vals[3] + vals[4] // idle + iowait
	for _, v := range vals {
		total += v
	}
	return idle, total, nil
}

// Snapshot returns current host metrics. All /proc reads degrade to zero.
func Snapshot(dataDir string) Metrics {
	m := Metrics{Cores: runtime.NumCPU()}
	m.Load1 = readLoad1()
	m.MemUsed, m.MemTotal = readMem()
	m.UptimeSec = readUptime()
	m.DiskUsed, m.DiskTotal = readDisk(dataDir)

	global.mu.Lock()
	m.CPUPct = global.cpuPct
	global.mu.Unlock()
	return m
}

func readLoad1() float64 {
	b, err := os.ReadFile("/proc/loadavg")
	if err != nil {
		return 0
	}
	fields := strings.Fields(string(b))
	if len(fields) < 1 {
		return 0
	}
	v, _ := strconv.ParseFloat(fields[0], 64)
	return v
}

func readMem() (used, total int64) {
	f, err := os.Open("/proc/meminfo")
	if err != nil {
		return 0, 0
	}
	defer f.Close()
	var memTotal, memAvail int64
	sc := bufio.NewScanner(f)
	for sc.Scan() {
		fields := strings.Fields(sc.Text())
		if len(fields) < 2 {
			continue
		}
		key := strings.TrimSuffix(fields[0], ":")
		v, _ := strconv.ParseInt(fields[1], 10, 64)
		switch key {
		case "MemTotal":
			memTotal = v * 1024
		case "MemAvailable":
			memAvail = v * 1024
		}
	}
	if memTotal == 0 {
		return 0, 0
	}
	return memTotal - memAvail, memTotal
}

func readUptime() int64 {
	b, err := os.ReadFile("/proc/uptime")
	if err != nil {
		return 0
	}
	fields := strings.Fields(string(b))
	if len(fields) < 1 {
		return 0
	}
	v, _ := strconv.ParseFloat(fields[0], 64)
	return int64(v)
}

// StartSampler runs a background CPU sampler until stop is closed.
func StartSampler(stop <-chan struct{}) {
	go func() {
		ticker := time.NewTicker(2 * time.Second)
		defer ticker.Stop()
		for {
			select {
			case <-stop:
				return
			case <-ticker.C:
				SampleCPU()
			}
		}
	}()
}
