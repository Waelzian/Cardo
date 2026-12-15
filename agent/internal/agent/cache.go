package agent

import (
	"encoding/json"
	"log"
	"os"
	"path/filepath"
	"sync"
)

const maxCachedResults = 64

type cachedResult struct {
	CommandID      string `json:"commandId"`
	IdempotencyKey string `json:"idempotencyKey"`
	Status         string `json:"status"`
	ResultJSON     string `json:"resultJson,omitempty"`
	Error          string `json:"error,omitempty"`
	ErrorCode      string `json:"errorCode,omitempty"`
	CompletedAt    int64  `json:"completedAt"`
	Reported       bool   `json:"reported"`
}

// resultCache 按服务端命令 ID 缓存最近命令结果，断线重连后避免重复执行安装。
type resultCache struct {
	path  string
	mu    sync.Mutex
	items map[string]cachedResult
	order []string
}

func newResultCache(dataDir string) *resultCache {
	cache := &resultCache{
		path:  filepath.Join(dataDir, "command-cache.json"),
		items: make(map[string]cachedResult),
	}
	payload, err := os.ReadFile(cache.path)
	if err != nil {
		return cache
	}

	var items []cachedResult
	if err := json.Unmarshal(payload, &items); err != nil {
		log.Printf("读取命令结果缓存失败: %v", err)
		return cache
	}
	if len(items) > maxCachedResults {
		items = items[len(items)-maxCachedResults:]
	}
	for _, item := range items {
		if item.CommandID == "" {
			continue
		}
		cache.items[item.CommandID] = item
		cache.order = append(cache.order, item.CommandID)
	}
	return cache
}

func (c *resultCache) Get(commandID string) (cachedResult, bool) {
	c.mu.Lock()
	defer c.mu.Unlock()
	item, ok := c.items[commandID]
	return item, ok
}

func (c *resultCache) Put(item cachedResult) {
	c.mu.Lock()
	defer c.mu.Unlock()

	if _, exists := c.items[item.CommandID]; !exists {
		c.order = append(c.order, item.CommandID)
	}
	c.items[item.CommandID] = item

	for len(c.order) > maxCachedResults {
		oldest := c.order[0]
		c.order = c.order[1:]
		delete(c.items, oldest)
	}
	c.persistLocked()
}

func (c *resultCache) MarkReported(commandID string) {
	c.mu.Lock()
	defer c.mu.Unlock()
	item, ok := c.items[commandID]
	if !ok || item.Reported {
		return
	}
	item.Reported = true
	c.items[commandID] = item
	c.persistLocked()
}

func (c *resultCache) Unreported() []cachedResult {
	c.mu.Lock()
	defer c.mu.Unlock()
	var result []cachedResult
	for _, id := range c.order {
		item, ok := c.items[id]
		if ok && !item.Reported {
			result = append(result, item)
		}
	}
	return result
}

func (c *resultCache) persistLocked() {
	items := make([]cachedResult, 0, len(c.order))
	for _, id := range c.order {
		if item, ok := c.items[id]; ok {
			items = append(items, item)
		}
	}
	payload, err := json.MarshalIndent(items, "", "  ")
	if err != nil {
		return
	}
	if err := os.MkdirAll(filepath.Dir(c.path), 0o700); err != nil {
		return
	}
	if err := writeFileAtomic(c.path, append(payload, '\n')); err != nil {
		log.Printf("保存命令结果缓存失败: %v", err)
	}
}
