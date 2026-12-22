//go:build !linux

package host

func readDisk(dir string) (used, total int64) {
	return 0, 0
}
