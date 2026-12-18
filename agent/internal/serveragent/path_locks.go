package serveragent

import (
	"path/filepath"
	"runtime"
	"sort"
	"strings"
	"sync"
)

// 单代理进程按规范化绝对路径串行化上传提交、重命名/移动与压缩落盘，
// 避免检查与替换之间的竞态。锁按路径引用计数，空闲后回收。
type pathLockEntry struct {
	mu   sync.Mutex
	refs int
}

var pathLockTable = struct {
	mu      sync.Mutex
	entries map[string]*pathLockEntry
}{
	entries: make(map[string]*pathLockEntry),
}

func pathLockKey(path string) string {
	key := filepath.Clean(normalizePlatformPath(path))
	if runtime.GOOS == "windows" {
		key = strings.ToLower(key)
	}
	return key
}

func acquirePathLock(key string) func() {
	pathLockTable.mu.Lock()
	entry := pathLockTable.entries[key]
	if entry == nil {
		entry = &pathLockEntry{}
		pathLockTable.entries[key] = entry
	}
	entry.refs++
	pathLockTable.mu.Unlock()

	entry.mu.Lock()

	return func() {
		entry.mu.Unlock()

		pathLockTable.mu.Lock()
		entry.refs--
		if entry.refs == 0 && pathLockTable.entries[key] == entry {
			delete(pathLockTable.entries, key)
		}
		pathLockTable.mu.Unlock()
	}
}

// lockPaths 按排序后的键依次加锁，保证多路径操作不会相互死锁。
func lockPaths(paths ...string) func() {
	keys := make([]string, 0, len(paths))
	seen := make(map[string]struct{}, len(paths))

	for _, path := range paths {
		if path == "" {
			continue
		}
		key := pathLockKey(path)
		if _, ok := seen[key]; ok {
			continue
		}
		seen[key] = struct{}{}
		keys = append(keys, key)
	}

	sort.Strings(keys)
	releases := make([]func(), 0, len(keys))

	for _, key := range keys {
		releases = append(releases, acquirePathLock(key))
	}

	return func() {
		for index := len(releases) - 1; index >= 0; index-- {
			releases[index]()
		}
	}
}
