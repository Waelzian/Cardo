package agent

import (
	"encoding/json"
	"fmt"
	"log"
	"os"
	"path/filepath"
	"sync"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"
)

const maxStoredEvents = 200

type agentEvent struct {
	ID      string          `json:"id"`
	Code    string          `json:"code"`
	Message string          `json:"message"`
	At      int64           `json:"at"`
	Details json.RawMessage `json:"details,omitempty"`
}

// eventStore 将最近 200 条本地事件持久化到数据目录，断线重连后补发摘要。
type eventStore struct {
	path string
	mu   sync.Mutex
	seq  uint64
	list []agentEvent
}

func newEventStore(dataDir string) *eventStore {
	store := &eventStore{path: filepath.Join(dataDir, "events.json")}
	payload, err := os.ReadFile(store.path)
	if err != nil {
		return store
	}

	var items []agentEvent
	if err := json.Unmarshal(payload, &items); err != nil {
		log.Printf("读取事件缓存失败: %v", err)
		return store
	}
	if len(items) > maxStoredEvents {
		items = items[len(items)-maxStoredEvents:]
	}
	store.list = items
	return store
}

func (s *eventStore) Add(code, message string, details any) agentEvent {
	event := agentEvent{
		ID:      fmt.Sprintf("%d-%d", time.Now().UnixNano(), s.seq),
		Code:    code,
		Message: message,
		At:      time.Now().Unix(),
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	s.seq++

	if details != nil {
		if raw, err := json.Marshal(details); err == nil {
			event.Details = raw
			event.ID = fmt.Sprintf("%d-%d", time.Now().UnixNano(), s.seq)
		}
	}

	s.list = append(s.list, event)
	if len(s.list) > maxStoredEvents {
		s.list = s.list[len(s.list)-maxStoredEvents:]
	}
	s.persistLocked()
	return event
}

func (s *eventStore) Snapshot() []agentEvent {
	s.mu.Lock()
	defer s.mu.Unlock()
	result := make([]agentEvent, len(s.list))
	copy(result, s.list)
	return result
}

func (s *eventStore) Batch(replay bool, summary string) *agentv1.GatewayEventBatch {
	items := s.Snapshot()
	batch := &agentv1.GatewayEventBatch{Replay: replay, Summary: summary}
	for _, item := range items {
		batch.Events = append(batch.Events, &agentv1.GatewayEvent{
			EventId:     item.ID,
			Code:        item.Code,
			Message:     item.Message,
			AtUnix:      item.At,
			DetailsJson: string(item.Details),
		})
	}
	return batch
}

func (s *eventStore) persistLocked() {
	payload, err := json.MarshalIndent(s.list, "", "  ")
	if err != nil {
		return
	}
	if err := os.MkdirAll(filepath.Dir(s.path), 0o700); err != nil {
		return
	}
	if err := writeFileAtomic(s.path, append(payload, '\n')); err != nil {
		log.Printf("保存事件缓存失败: %v", err)
	}
}
