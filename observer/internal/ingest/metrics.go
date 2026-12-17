package ingest

import (
	"bytes"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"strconv"
	"strings"
	"time"
)

// ServerSample mirrors Cardo server telemetry sample fields.
type ServerSample struct {
	ServerID             string   `json:"server_id"`
	SampledAt            string   `json:"sampled_at"`
	CPUPercent           *float64 `json:"cpu_percent"`
	MemoryUsedBytes      *uint64  `json:"memory_used_bytes"`
	MemoryTotalBytes     *uint64  `json:"memory_total_bytes"`
	MemoryAvailableBytes *uint64  `json:"memory_available_bytes"`
	SwapUsedBytes        *uint64  `json:"swap_used_bytes"`
	Load1m               *float64 `json:"load_1m"`
	Load5m               *float64 `json:"load_5m"`
	Load15m              *float64 `json:"load_15m"`
	NetRxBytesSec        *float64 `json:"net_rx_bytes_sec"`
	NetTxBytesSec        *float64 `json:"net_tx_bytes_sec"`
	DiskMaxUsedPercent   *float64 `json:"disk_max_used_percent"`
	UptimeSeconds        *uint64  `json:"uptime_seconds"`
	ProcessCount         *uint32  `json:"process_count"`
}

// MetricsHandler ingests Cardo server telemetry and Prometheus remote write into VictoriaMetrics.
type MetricsHandler struct {
	client       *http.Client
	vmURL        string
	maxBodyBytes int64
}

// NewMetricsHandler creates a metrics ingestion handler.
func NewMetricsHandler(client *http.Client, vmURL string, maxBodyBytes int64) *MetricsHandler {
	return &MetricsHandler{
		client:       client,
		vmURL:        vmURL,
		maxBodyBytes: maxBodyBytes,
	}
}

// ServerMetrics accepts a single ServerSample or JSON array and imports into VictoriaMetrics.
func (h *MetricsHandler) ServerMetrics(w http.ResponseWriter, r *http.Request) {
	if r.Method != http.MethodPost {
		writeError(w, http.StatusMethodNotAllowed, "method_not_allowed", "only POST is supported")
		return
	}

	raw, err := readLimitedBody(r, h.maxBodyBytes)
	if err != nil {
		writeError(w, http.StatusRequestEntityTooLarge, "payload_too_large", err.Error())
		return
	}

	samples, err := parseServerSamples(raw)
	if err != nil {
		writeError(w, http.StatusBadRequest, "invalid_json", err.Error())
		return
	}
	if len(samples) == 0 {
		w.WriteHeader(http.StatusNoContent)
		return
	}

	var buf bytes.Buffer
	seriesCount := 0
	for _, s := range samples {
		if strings.TrimSpace(s.ServerID) == "" {
			writeError(w, http.StatusBadRequest, "missing_server_id", "server_id is required")
			return
		}
		tsMs := parseTimestampMs(s.SampledAt)
		seriesCount += writeSamplePromLines(&buf, s, tsMs)
	}

	if seriesCount == 0 {
		w.WriteHeader(http.StatusNoContent)
		return
	}

	req, err := http.NewRequestWithContext(
		r.Context(),
		http.MethodPost,
		h.vmURL+"/api/v1/import/prometheus",
		bytes.NewReader(buf.Bytes()),
	)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "upstream_request_error", err.Error())
		return
	}
	req.Header.Set("Content-Type", "text/plain; charset=utf-8")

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
		"samples": len(samples),
		"series":  seriesCount,
	})
}

// RemoteWrite passes through Prometheus Remote Write requests to VictoriaMetrics.
func (h *MetricsHandler) RemoteWrite(w http.ResponseWriter, r *http.Request) {
	if r.Method != http.MethodPost {
		writeError(w, http.StatusMethodNotAllowed, "method_not_allowed", "only POST is supported")
		return
	}

	raw, err := readLimitedBody(r, h.maxBodyBytes)
	if err != nil {
		writeError(w, http.StatusRequestEntityTooLarge, "payload_too_large", err.Error())
		return
	}

	req, err := http.NewRequestWithContext(r.Context(), http.MethodPost, h.vmURL+"/api/v1/write", bytes.NewReader(raw))
	if err != nil {
		writeError(w, http.StatusInternalServerError, "upstream_request_error", err.Error())
		return
	}
	copyHeader(req.Header, r.Header, "Content-Type")
	copyHeader(req.Header, r.Header, "Content-Encoding")
	copyHeader(req.Header, r.Header, "X-Prometheus-Remote-Write-Version")

	resp, err := h.client.Do(req)
	if err != nil {
		writeError(w, http.StatusBadGateway, "upstream_unreachable", err.Error())
		return
	}
	defer resp.Body.Close()

	w.WriteHeader(resp.StatusCode)
	_, _ = io.Copy(w, resp.Body)
}

func parseServerSamples(raw []byte) ([]ServerSample, error) {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 {
		return nil, nil
	}
	if trimmed[0] == '[' {
		var list []ServerSample
		err := json.Unmarshal(trimmed, &list)
		return list, err
	}
	var single ServerSample
	if err := json.Unmarshal(trimmed, &single); err != nil {
		return nil, err
	}
	return []ServerSample{single}, nil
}

func parseTimestampMs(raw string) int64 {
	if raw == "" {
		return time.Now().UTC().UnixMilli()
	}
	if t, err := time.Parse(time.RFC3339Nano, raw); err == nil {
		return t.UTC().UnixMilli()
	}
	return time.Now().UTC().UnixMilli()
}

func writeSamplePromLines(buf *bytes.Buffer, s ServerSample, tsMs int64) int {
	id := escapeLabel(s.ServerID)
	count := 0
	writeFloat := func(name string, v *float64) {
		if v != nil {
			fmt.Fprintf(buf, "%s{server_id=%q} %s %d\n", name, id, strconv.FormatFloat(*v, 'f', -1, 64), tsMs)
			count++
		}
	}
	writeUint := func(name string, v *uint64) {
		if v != nil {
			fmt.Fprintf(buf, "%s{server_id=%q} %d %d\n", name, id, *v, tsMs)
			count++
		}
	}

	writeFloat("cardo_server_cpu_percent", s.CPUPercent)
	writeUint("cardo_server_memory_used_bytes", s.MemoryUsedBytes)
	writeUint("cardo_server_memory_total_bytes", s.MemoryTotalBytes)
	writeUint("cardo_server_memory_available_bytes", s.MemoryAvailableBytes)
	writeUint("cardo_server_swap_used_bytes", s.SwapUsedBytes)
	writeFloat("cardo_server_load_1m", s.Load1m)
	writeFloat("cardo_server_load_5m", s.Load5m)
	writeFloat("cardo_server_load_15m", s.Load15m)
	writeFloat("cardo_server_net_rx_bytes_sec", s.NetRxBytesSec)
	writeFloat("cardo_server_net_tx_bytes_sec", s.NetTxBytesSec)
	writeFloat("cardo_server_disk_max_used_percent", s.DiskMaxUsedPercent)
	writeUint("cardo_server_uptime_seconds", s.UptimeSeconds)
	if s.ProcessCount != nil {
		v := uint64(*s.ProcessCount)
		writeUint("cardo_server_process_count", &v)
	}
	return count
}

func escapeLabel(v string) string {
	return strings.ReplaceAll(strings.TrimSpace(v), "\n", "")
}
