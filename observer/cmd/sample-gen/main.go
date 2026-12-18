package main

import (
	"bytes"
	"crypto/rand"
	"encoding/hex"
	"encoding/json"
	"flag"
	"fmt"
	"io"
	"net/http"
	"os"
	"os/signal"
	"strings"
	"syscall"
	"time"
)

func main() {
	target := flag.String("target", "http://127.0.0.1:4318", "observe-gateway base URL")
	vmURL := flag.String("vm", "", "VictoriaMetrics base URL for APISIX/ALERTS backfill (optional)")
	token := flag.String("token", os.Getenv("OBSERVE_INGEST_TOKEN"), "ingest bearer token")
	window := flag.Duration("window", 60*time.Minute, "historical backfill window (0 to skip backfill)")
	step := flag.Duration("step", 30*time.Second, "sampling interval across the backfill window")
	live := flag.Bool("live", false, "keep streaming live telemetry every 10s after backfill")
	flag.Parse()

	base := strings.TrimRight(*target, "/")
	vm := strings.TrimRight(*vmURL, "/")
	client := &http.Client{Timeout: 15 * time.Second}
	counters := &promCounters{}

	idx := 0
	if *window > 0 && *step > 0 {
		idx = runBackfill(client, base, vm, *token, *window, *step, counters)
	}

	if !*live {
		return
	}

	fmt.Printf("[sample-gen] 实时数据流已开启，每 10s 持续推送（target=%s）...\n", base)
	ticker := time.NewTicker(10 * time.Second)
	defer ticker.Stop()

	sigCh := make(chan os.Signal, 1)
	signal.Notify(sigCh, syscall.SIGINT, syscall.SIGTERM)

	for {
		now := time.Now().UTC()
		emitTick(client, base, vm, *token, now, now, idx, counters, true)
		idx++

		select {
		case <-ticker.C:
		case <-sigCh:
			fmt.Println("[sample-gen] 收到退出信号，停止实时数据发送。")
			return
		}
	}
}

func runBackfill(
	client *http.Client,
	base, vm, token string,
	window, step time.Duration,
	counters *promCounters,
) int {
	now := time.Now().UTC()
	start := now.Add(-window)
	totalSteps := int(window/step) + 1

	metricsBatch := make([]map[string]any, 0, totalSteps*len(clusterNodes))
	gwLogsBatch := make([]map[string]any, 0, totalSteps*4)
	gwStreamBatch := make([]map[string]any, 0, totalSteps*2)
	containerBatch := make([]map[string]any, 0, totalSteps*3)
	var promBuf strings.Builder

	traceCount := 0
	for i := 0; i < totalSteps; i++ {
		ts := start.Add(time.Duration(i) * step)
		metricsBatch = append(metricsBatch, buildServerMetricSamples(ts, i)...)
		gwLogsBatch = append(gwLogsBatch, buildGatewayLogs(ts, i)...)
		gwStreamBatch = append(gwStreamBatch, buildGatewayStream(ts, i)...)
		containerBatch = append(containerBatch, buildContainerLogs(ts, i)...)
		if vm != "" {
			promBuf.WriteString(counters.nextLines(ts, i, now))
		}
		if i%3 == 0 {
			svc := "cardo-gateway-demo"
			if traceCount%5 == 3 {
				svc = "orders-api"
			} else if traceCount%5 == 4 {
				svc = "cardo-idp"
			}
			if err := postJSON(client, base+"/v1/traces", token, buildOTLPTrace(ts, traceCount, svc)); err != nil {
				fail("otlp trace", err)
			}
			traceCount++
		}
	}

	if err := postBatchedJSON(client, base+"/ingest/servers/metrics", token, metricsBatch, 120); err != nil {
		fail("server metrics", err)
	}
	if err := postBatchedJSON(client, base+"/ingest/gateway/logs", token, gwLogsBatch, 120); err != nil {
		fail("gateway logs", err)
	}
	if err := postBatchedJSON(client, base+"/ingest/gateway/stream", token, gwStreamBatch, 120); err != nil {
		fail("gateway stream", err)
	}
	if err := postBatchedJSON(client, base+"/ingest/containers/logs", token, containerBatch, 120); err != nil {
		fail("container logs", err)
	}
	if vm != "" && promBuf.Len() > 0 {
		if err := postText(client, vm+"/api/v1/import/prometheus", promBuf.String()); err != nil {
			fail("prom import", err)
		}
	}

	fmt.Printf(
		"已完成 %s 历史回填：节点指标 %d 条、网关日志 %d 条、流量流 %d 条、容器日志 %d 条、OTLP 链路 %d 条%s。\n",
		window, len(metricsBatch), len(gwLogsBatch), len(gwStreamBatch), len(containerBatch), traceCount,
		func() string {
			if vm != "" {
				return "、eBPF L4/L7 流量时序"
			}
			return ""
		}(),
	)
	return totalSteps
}

func emitTick(
	client *http.Client,
	base, vm, token string,
	ts, now time.Time,
	idx int,
	counters *promCounters,
	sendTrace bool,
) {
	if err := postJSON(client, base+"/ingest/servers/metrics", token, buildServerMetricSamples(ts, idx)); err != nil {
		fail("live server metrics", err)
	}
	if err := postJSON(client, base+"/ingest/gateway/logs", token, buildGatewayLogs(ts, idx)); err != nil {
		fail("live gateway logs", err)
	}
	if err := postJSON(client, base+"/ingest/gateway/stream", token, buildGatewayStream(ts, idx)); err != nil {
		fail("live gateway stream", err)
	}
	if err := postJSON(client, base+"/ingest/containers/logs", token, buildContainerLogs(ts, idx)); err != nil {
		fail("live container logs", err)
	}
	if vm != "" {
		if err := postText(client, vm+"/api/v1/import/prometheus", counters.nextLines(ts, idx, now)); err != nil {
			fail("live prom import", err)
		}
	}
	if sendTrace {
		if err := postJSON(client, base+"/v1/traces", token, buildOTLPTrace(ts, idx, "cardo-gateway-demo")); err != nil {
			fail("live otlp trace", err)
		}
	}
}

func postBatchedJSON(client *http.Client, url, token string, items []map[string]any, batchSize int) error {
	for i := 0; i < len(items); i += batchSize {
		end := i + batchSize
		if end > len(items) {
			end = len(items)
		}
		if err := postJSON(client, url, token, items[i:end]); err != nil {
			return err
		}
	}
	return nil
}

func postJSON(client *http.Client, url, token string, body any) error {
	raw, err := json.Marshal(body)
	if err != nil {
		return err
	}
	req, err := http.NewRequest(http.MethodPost, url, bytes.NewReader(raw))
	if err != nil {
		return err
	}
	req.Header.Set("Content-Type", "application/json")
	if token != "" {
		req.Header.Set("Authorization", "Bearer "+token)
	}
	return doAndCheck(client, req, url)
}

func postText(client *http.Client, url, body string) error {
	req, err := http.NewRequest(http.MethodPost, url, strings.NewReader(body))
	if err != nil {
		return err
	}
	req.Header.Set("Content-Type", "text/plain; charset=utf-8")
	return doAndCheck(client, req, url)
}

func doAndCheck(client *http.Client, req *http.Request, url string) error {
	resp, err := client.Do(req)
	if err != nil {
		return err
	}
	defer resp.Body.Close()
	if resp.StatusCode >= 300 {
		msg, _ := io.ReadAll(io.LimitReader(resp.Body, 512))
		return fmt.Errorf("POST %s failed (%s): %s", url, resp.Status, strings.TrimSpace(string(msg)))
	}
	return nil
}

func randomHex(bytesLen int) string {
	b := make([]byte, bytesLen)
	_, _ = rand.Read(b)
	return hex.EncodeToString(b)
}

func fail(stage string, err error) {
	fmt.Fprintf(os.Stderr, "[sample-gen] %s error: %v\n", stage, err)
	os.Exit(1)
}
