package host

import (
	"testing"
)

func TestSnapshotDegradesGracefully(t *testing.T) {
	m := Snapshot(t.TempDir())
	if m.Cores <= 0 {
		t.Fatalf("cores should be > 0, got %d", m.Cores)
	}
	if m.CPUPct < 0 || m.CPUPct > 100 {
		t.Fatalf("cpu pct out of range: %v", m.CPUPct)
	}
	if m.MemUsed < 0 || m.MemTotal < 0 || m.DiskUsed < 0 || m.DiskTotal < 0 || m.UptimeSec < 0 || m.Load1 < 0 {
		t.Fatalf("negative metric: %+v", m)
	}
	if m.MemTotal > 0 && m.MemUsed > m.MemTotal {
		t.Fatalf("mem used > total: %+v", m)
	}
}

func TestSampleCPUDoesNotPanic(t *testing.T) {
	SampleCPU()
	SampleCPU()
	m := Snapshot(t.TempDir())
	if m.CPUPct < 0 || m.CPUPct > 100 {
		t.Fatalf("cpu pct out of range: %v", m.CPUPct)
	}
}
