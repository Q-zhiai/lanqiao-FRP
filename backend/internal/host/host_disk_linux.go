//go:build linux

package host

import "syscall"

func readDisk(dir string) (used, total int64) {
	var st syscall.Statfs_t
	if err := syscall.Statfs(dir, &st); err != nil {
		return 0, 0
	}
	total = int64(st.Blocks) * int64(st.Bsize)
	free := int64(st.Bavail) * int64(st.Bsize)
	if total <= 0 {
		return 0, 0
	}
	return total - free, total
}
