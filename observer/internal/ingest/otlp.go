package ingest

import (
	"bytes"
	"encoding/json"
	"io"
	"net/http"
)

// OTLPHandler forwards OTLP/HTTP signals to VictoriaMetrics, VictoriaLogs, and VictoriaTraces.
type OTLPHandler struct {
	client       *http.Client
	vmURL        string
	vlURL        string
	vtURL        string
	maxBodyBytes int64
}

// NewOTLPHandler creates an OTLP forwarding handler.
func NewOTLPHandler(client *http.Client, vmURL, vlURL, vtURL string, maxBodyBytes int64) *OTLPHandler {
	return &OTLPHandler{
		client:       client,
		vmURL:        vmURL,
		vlURL:        vlURL,
		vtURL:        vtURL,
		maxBodyBytes: maxBodyBytes,
	}
}

// Metrics forwards OTLP/HTTP metrics to VictoriaMetrics.
func (h *OTLPHandler) Metrics(w http.ResponseWriter, r *http.Request) {
	h.forward(w, r, h.vmURL+"/opentelemetry/v1/metrics")
}

// Logs forwards OTLP/HTTP logs to VictoriaLogs.
func (h *OTLPHandler) Logs(w http.ResponseWriter, r *http.Request) {
	h.forward(w, r, h.vlURL+"/insert/opentelemetry/v1/logs")
}

// Traces forwards OTLP/HTTP traces to VictoriaTraces.
func (h *OTLPHandler) Traces(w http.ResponseWriter, r *http.Request) {
	h.forward(w, r, h.vtURL+"/insert/opentelemetry/v1/traces")
}

func (h *OTLPHandler) forward(w http.ResponseWriter, r *http.Request, targetURL string) {
	if r.Method != http.MethodPost {
		writeError(w, http.StatusMethodNotAllowed, "method_not_allowed", "only POST is supported")
		return
	}

	body, err := readLimitedBody(r, h.maxBodyBytes)
	if err != nil {
		writeError(w, http.StatusRequestEntityTooLarge, "payload_too_large", err.Error())
		return
	}

	req, err := http.NewRequestWithContext(r.Context(), http.MethodPost, targetURL, bytes.NewReader(body))
	if err != nil {
		writeError(w, http.StatusInternalServerError, "upstream_request_error", err.Error())
		return
	}
	copyHeader(req.Header, r.Header, "Content-Type")
	copyHeader(req.Header, r.Header, "Content-Encoding")

	resp, err := h.client.Do(req)
	if err != nil {
		writeError(w, http.StatusBadGateway, "upstream_unreachable", err.Error())
		return
	}
	defer resp.Body.Close()

	copyHeader(w.Header(), resp.Header, "Content-Type")
	w.WriteHeader(resp.StatusCode)
	_, _ = io.Copy(w, resp.Body)
}

func readLimitedBody(r *http.Request, maxBytes int64) ([]byte, error) {
	limited := io.LimitReader(r.Body, maxBytes+1)
	data, err := io.ReadAll(limited)
	if err != nil {
		return nil, err
	}
	if int64(len(data)) > maxBytes {
		return nil, io.ErrUnexpectedEOF
	}
	return data, nil
}

func copyHeader(dst, src http.Header, key string) {
	if val := src.Get(key); val != "" {
		dst.Set(key, val)
	}
}

func writeError(w http.ResponseWriter, status int, code, message string) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(map[string]string{
		"code":    code,
		"message": message,
	})
}
