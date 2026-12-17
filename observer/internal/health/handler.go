package health

import (
	"context"
	"encoding/json"
	"net/http"
	"sync"
	"time"
)

type targetProbe struct {
	Name string
	URL  string
}

// Handler serves /health/live and /health/ready for observe-gateway and downstream engines.
type Handler struct {
	client  *http.Client
	targets []targetProbe
}

// NewHandler creates a readiness probe handler for VM, VL, VT, vmalert, and Perses.
func NewHandler(vmURL, vlURL, vtURL, vmalertURL, persesURL string) *Handler {
	return &Handler{
		client: &http.Client{Timeout: 2 * time.Second},
		targets: []targetProbe{
			{Name: "victoriametrics", URL: vmURL + "/health"},
			{Name: "victorialogs", URL: vlURL + "/health"},
			{Name: "victoriatraces", URL: vtURL + "/health"},
			{Name: "vmalert", URL: vmalertURL + "/health"},
			{Name: "cardo-observer", URL: persesURL + "/api/v1/health"},
		},
	}
}

// Live reports that the observe-gateway process is running.
func (h *Handler) Live(w http.ResponseWriter, _ *http.Request) {
	writeJSON(w, http.StatusOK, map[string]string{"status": "ok"})
}

type componentStatus struct {
	Name      string `json:"name"`
	Status    string `json:"status"`
	LatencyMs int64  `json:"latencyMs"`
	Error     string `json:"error,omitempty"`
}

// Ready probes all downstream observability engines concurrently.
func (h *Handler) Ready(w http.ResponseWriter, r *http.Request) {
	ctx, cancel := context.WithTimeout(r.Context(), 3*time.Second)
	defer cancel()

	results := make([]componentStatus, len(h.targets))
	var wg sync.WaitGroup
	for i, t := range h.targets {
		wg.Add(1)
		go func(idx int, target targetProbe) {
			defer wg.Done()
			results[idx] = h.probe(ctx, target)
		}(i, t)
	}
	wg.Wait()

	allHealthy := true
	for _, res := range results {
		if res.Status != "healthy" {
			allHealthy = false
			break
		}
	}

	code := http.StatusOK
	overall := "healthy"
	if !allHealthy {
		code = http.StatusServiceUnavailable
		overall = "degraded"
	}

	writeJSON(w, code, map[string]any{
		"status":     overall,
		"components": results,
	})
}

func (h *Handler) probe(ctx context.Context, target targetProbe) componentStatus {
	start := time.Now()
	req, err := http.NewRequestWithContext(ctx, http.MethodGet, target.URL, nil)
	if err != nil {
		return componentStatus{Name: target.Name, Status: "unhealthy", Error: err.Error()}
	}
	resp, err := h.client.Do(req)
	latency := time.Since(start).Milliseconds()
	if err != nil {
		return componentStatus{Name: target.Name, Status: "unhealthy", LatencyMs: latency, Error: err.Error()}
	}
	defer resp.Body.Close()

	if resp.StatusCode >= 300 {
		return componentStatus{
			Name:      target.Name,
			Status:    "unhealthy",
			LatencyMs: latency,
			Error:     resp.Status,
		}
	}
	return componentStatus{Name: target.Name, Status: "healthy", LatencyMs: latency}
}

func writeJSON(w http.ResponseWriter, status int, payload any) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(payload)
}
