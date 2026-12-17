package ingest

import (
	"bufio"
	"bytes"
	"encoding/json"
	"io"
	"net/http"
	"net/url"
	"strings"
)

// LogsHandler ingests Cardo gateway logs, realtime access stream, and container logs into VictoriaLogs.
type LogsHandler struct {
	client       *http.Client
	vlURL        string
	maxBodyBytes int64
}

// NewLogsHandler creates a structured JSONL log ingestion handler.
func NewLogsHandler(client *http.Client, vlURL string, maxBodyBytes int64) *LogsHandler {
	return &LogsHandler{
		client:       client,
		vlURL:        vlURL,
		maxBodyBytes: maxBodyBytes,
	}
}

// GatewayLogs ingests Cardo APISIX gateway audit/access logs.
func (h *LogsHandler) GatewayLogs(w http.ResponseWriter, r *http.Request) {
	h.ingestJSONLine(w, r, "gateway_log", "source,gateway_id,plane", "occurred_at", "path")
}

// GatewayStream ingests Cardo realtime traffic map events.
func (h *LogsHandler) GatewayStream(w http.ResponseWriter, r *http.Request) {
	h.ingestJSONLine(w, r, "gateway_stream", "source,gateway_id", "occurred_at", "request_path")
}

// ContainerLogs ingests server/application container logs.
func (h *LogsHandler) ContainerLogs(w http.ResponseWriter, r *http.Request) {
	h.ingestJSONLine(w, r, "container", "source,server_id,container_name,app_name", "timestamp", "message")
}

func (h *LogsHandler) ingestJSONLine(
	w http.ResponseWriter,
	r *http.Request,
	defaultSource, streamFields, timeField, msgField string,
) {
	if r.Method != http.MethodPost {
		writeError(w, http.StatusMethodNotAllowed, "method_not_allowed", "only POST is supported")
		return
	}

	raw, err := readLimitedBody(r, h.maxBodyBytes)
	if err != nil {
		writeError(w, http.StatusRequestEntityTooLarge, "payload_too_large", err.Error())
		return
	}

	ndjson, count, err := normalizeToNDJSON(raw, defaultSource)
	if err != nil {
		writeError(w, http.StatusBadRequest, "invalid_json", err.Error())
		return
	}
	if count == 0 {
		w.WriteHeader(http.StatusNoContent)
		return
	}

	q := url.Values{}
	q.Set("_stream_fields", streamFields)
	q.Set("_time_field", timeField)
	q.Set("_msg_field", msgField)
	targetURL := h.vlURL + "/insert/jsonline?" + q.Encode()

	req, err := http.NewRequestWithContext(r.Context(), http.MethodPost, targetURL, bytes.NewReader(ndjson))
	if err != nil {
		writeError(w, http.StatusInternalServerError, "upstream_request_error", err.Error())
		return
	}
	req.Header.Set("Content-Type", "application/stream+json")

	resp, err := h.client.Do(req)
	if err != nil {
		writeError(w, http.StatusBadGateway, "upstream_unreachable", err.Error())
		return
	}
	defer resp.Body.Close()

	if resp.StatusCode >= 300 {
		w.Header().Set("Content-Type", "application/json; charset=utf-8")
		w.WriteHeader(resp.StatusCode)
		_, _ = io.Copy(w, resp.Body)
		return
	}

	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(http.StatusOK)
	_ = json.NewEncoder(w).Encode(map[string]any{
		"accepted": count,
		"source":   defaultSource,
	})
}

// normalizeToNDJSON accepts a JSON array, single JSON object, or NDJSON stream,
// ensuring each record carries a non-empty "source" field.
func normalizeToNDJSON(raw []byte, defaultSource string) ([]byte, int, error) {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 {
		return nil, 0, nil
	}

	var out bytes.Buffer
	count := 0

	if trimmed[0] == '[' {
		var items []map[string]any
		if err := json.Unmarshal(trimmed, &items); err != nil {
			return nil, 0, err
		}
		for _, item := range items {
			if err := writeNormalizedLine(&out, item, defaultSource); err != nil {
				return nil, 0, err
			}
			count++
		}
		return out.Bytes(), count, nil
	}

	scanner := bufio.NewScanner(bytes.NewReader(trimmed))
	scanner.Buffer(make([]byte, 0, 64*1024), 4*1024*1024)
	for scanner.Scan() {
		line := strings.TrimSpace(scanner.Text())
		if line == "" {
			continue
		}
		var item map[string]any
		if err := json.Unmarshal([]byte(line), &item); err != nil {
			return nil, 0, err
		}
		if err := writeNormalizedLine(&out, item, defaultSource); err != nil {
			return nil, 0, err
		}
		count++
	}
	if err := scanner.Err(); err != nil {
		return nil, 0, err
	}
	return out.Bytes(), count, nil
}

func writeNormalizedLine(out *bytes.Buffer, item map[string]any, defaultSource string) error {
	if item == nil {
		return nil
	}
	if _, ok := item["source"]; !ok {
		item["source"] = defaultSource
	}
	encoded, err := json.Marshal(item)
	if err != nil {
		return err
	}
	out.Write(encoded)
	out.WriteByte('\n')
	return nil
}
