package ingest

import (
	"bytes"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"strconv"
	"strings"
)

// GatewayStatusSample is one APISIX HTTP status counter row.
type GatewayStatusSample struct {
	Code    string  `json:"code"`
	Route   string  `json:"route"`
	Service string  `json:"service"`
	Value   float64 `json:"value"`
}

// GatewayLatencyBucket is one APISIX latency histogram bucket row.
type GatewayLatencyBucket struct {
	Le      string  `json:"le"`
	Route   string  `json:"route"`
	Service string  `json:"service"`
	Value   float64 `json:"value"`
}

// GatewayBandwidthSample is one APISIX ingress/egress bandwidth counter row.
type GatewayBandwidthSample struct {
	Type    string  `json:"type"`
	Route   string  `json:"route"`
	Service string  `json:"service"`
	Value   float64 `json:"value"`
}

// GatewayConnectionSample is one nginx connection state gauge row.
type GatewayConnectionSample struct {
	State string  `json:"state"`
	Value float64 `json:"value"`
}

// GatewayAuthRequestSample is one cardo-auth decision counter row.
type GatewayAuthRequestSample struct {
	Result string  `json:"result"`
	Reason string  `json:"reason"`
	Value  float64 `json:"value"`
}

// GatewayMetricSnapshot carries a scraped APISIX instance snapshot to VictoriaMetrics.
type GatewayMetricSnapshot struct {
	GatewayID      string                     `json:"gateway_id"`
	InstanceID     string                     `json:"instance_id"`
	SampledAt      string                     `json:"sampled_at"`
	HTTPStatus     []GatewayStatusSample      `json:"http_status"`
	LatencyBuckets []GatewayLatencyBucket     `json:"latency_buckets"`
	Bandwidth      []GatewayBandwidthSample   `json:"bandwidth"`
	Connections    []GatewayConnectionSample  `json:"connections"`
	AuthRequests   []GatewayAuthRequestSample `json:"auth_requests"`
}

// GatewayMetrics accepts a single snapshot or JSON array and imports into VictoriaMetrics.
func (h *MetricsHandler) GatewayMetrics(w http.ResponseWriter, r *http.Request) {
	if r.Method != http.MethodPost {
		writeError(w, http.StatusMethodNotAllowed, "method_not_allowed", "only POST is supported")
		return
	}

	raw, err := readLimitedBody(r, h.maxBodyBytes)
	if err != nil {
		writeError(w, http.StatusRequestEntityTooLarge, "payload_too_large", err.Error())
		return
	}

	items, err := parseGatewaySnapshots(raw)
	if err != nil {
		writeError(w, http.StatusBadRequest, "invalid_json", err.Error())
		return
	}
	if len(items) == 0 {
		w.WriteHeader(http.StatusNoContent)
		return
	}

	var buf bytes.Buffer
	seriesCount := 0
	for _, s := range items {
		if strings.TrimSpace(s.GatewayID) == "" || strings.TrimSpace(s.InstanceID) == "" {
			writeError(w, http.StatusBadRequest, "missing_gateway_labels", "gateway_id and instance_id are required")
			return
		}
		tsMs, err := parseTimestampMs(s.SampledAt)
		if err != nil {
			writeError(w, http.StatusBadRequest, "invalid_timestamp", err.Error())
			return
		}
		seriesCount += writeGatewayPromLines(&buf, s, tsMs)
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
		"snapshots": len(items),
		"series":    seriesCount,
	})
}

func parseGatewaySnapshots(raw []byte) ([]GatewayMetricSnapshot, error) {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 {
		return nil, nil
	}
	if trimmed[0] == '[' {
		var list []GatewayMetricSnapshot
		err := json.Unmarshal(trimmed, &list)
		return list, err
	}
	var single GatewayMetricSnapshot
	if err := json.Unmarshal(trimmed, &single); err != nil {
		return nil, err
	}
	return []GatewayMetricSnapshot{single}, nil
}

func writeGatewayPromLines(buf *bytes.Buffer, s GatewayMetricSnapshot, tsMs int64) int {
	gw := escapeLabel(s.GatewayID)
	inst := escapeLabel(s.InstanceID)
	count := 0

	for _, item := range s.HTTPStatus {
		labels := fmt.Sprintf("gateway_id=%q,instance_id=%q,code=%q,route=%q,service=%q",
			gw, inst, escapeLabel(item.Code), escapeLabel(item.Route), escapeLabel(item.Service))
		fmt.Fprintf(buf, "cardo_gw_http_requests_total{%s} %s %d\n",
			labels, strconv.FormatFloat(item.Value, 'f', -1, 64), tsMs)
		count++
	}
	for _, item := range s.LatencyBuckets {
		labels := fmt.Sprintf("gateway_id=%q,instance_id=%q,le=%q,route=%q,service=%q",
			gw, inst, escapeLabel(item.Le), escapeLabel(item.Route), escapeLabel(item.Service))
		fmt.Fprintf(buf, "cardo_gw_http_latency_bucket{%s} %s %d\n",
			labels, strconv.FormatFloat(item.Value, 'f', -1, 64), tsMs)
		count++
	}
	for _, item := range s.Bandwidth {
		labels := fmt.Sprintf("gateway_id=%q,instance_id=%q,type=%q,route=%q,service=%q",
			gw, inst, escapeLabel(item.Type), escapeLabel(item.Route), escapeLabel(item.Service))
		fmt.Fprintf(buf, "cardo_gw_bandwidth_bytes_total{%s} %s %d\n",
			labels, strconv.FormatFloat(item.Value, 'f', -1, 64), tsMs)
		count++
	}
	for _, item := range s.Connections {
		labels := fmt.Sprintf("gateway_id=%q,instance_id=%q,state=%q",
			gw, inst, escapeLabel(item.State))
		fmt.Fprintf(buf, "cardo_gw_connections{%s} %s %d\n",
			labels, strconv.FormatFloat(item.Value, 'f', -1, 64), tsMs)
		count++
	}
	for _, item := range s.AuthRequests {
		labels := fmt.Sprintf("gateway_id=%q,instance_id=%q,result=%q,reason=%q",
			gw, inst, escapeLabel(item.Result), escapeLabel(item.Reason))
		fmt.Fprintf(buf, "cardo_gw_auth_requests_total{%s} %s %d\n",
			labels, strconv.FormatFloat(item.Value, 'f', -1, 64), tsMs)
		count++
	}
	return count
}
