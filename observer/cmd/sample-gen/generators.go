package main

import (
	"fmt"
	"math"
	"strings"
	"time"
)

type nodeProfile struct {
	id         string
	baseCPU    float64
	ampCPU     float64
	memTotalGB uint64
	baseMemPct float64
	baseRxMB   float64
	baseTxMB   float64
	diskPct    float64
	procs      uint32
	phase      float64
}

var clusterNodes = []nodeProfile{
	{id: "node-shanghai-01", baseCPU: 38, ampCPU: 18, memTotalGB: 16, baseMemPct: 54, baseRxMB: 14, baseTxMB: 9, diskPct: 48.2, procs: 164, phase: 0.0},
	{id: "node-shanghai-02", baseCPU: 44, ampCPU: 22, memTotalGB: 16, baseMemPct: 61, baseRxMB: 19, baseTxMB: 13, diskPct: 53.7, procs: 182, phase: 1.3},
	{id: "node-beijing-01", baseCPU: 31, ampCPU: 16, memTotalGB: 32, baseMemPct: 46, baseRxMB: 11, baseTxMB: 8, diskPct: 39.5, procs: 148, phase: 2.5},
	{id: "node-shenzhen-gpu-01", baseCPU: 74, ampCPU: 19, memTotalGB: 64, baseMemPct: 79, baseRxMB: 32, baseTxMB: 24, diskPct: 68.4, procs: 226, phase: 0.7},
}

var gwRoutes = []struct {
	route  string
	method string
	path   string
}{
	{"route-api-orders", "GET", "/api/v1/orders"},
	{"route-api-payments", "POST", "/api/v1/payments"},
	{"route-api-users", "GET", "/api/v1/users/me"},
	{"route-api-nodes", "GET", "/api/v1/nodes"},
	{"route-admin-tokens", "POST", "/admin/tokens"},
}

var containerSpecs = []struct {
	name   string
	app    string
	server string
	msgs   []string
}{
	{"orders-api", "orders", "node-shanghai-01", []string{
		"processed checkout batch latency=14ms status=200",
		"reconciled pending payment order_id=ord-98412",
		"cache miss on sku inventory fallback to postgres",
	}},
	{"payment-worker", "payments", "node-shanghai-02", []string{
		"settled settlement batch count=42 elapsed=38ms",
		"retry webhook delivery attempt=2 gateway=alipay",
		"upstream settlement timeout after 250ms, circuit half-open",
	}},
	{"cardo-idp", "identity", "node-beijing-01", []string{
		"issued oidc authorization code client_id=cardo-observer",
		"refreshed jwks cache keys=2 ttl=3600s",
		"rejected expired refresh token sub=ops-viewer",
	}},
	{"apisix-gateway", "gateway", "node-shanghai-01", []string{
		"forwarded request route=route-api-orders upstream_ms=12",
		"rate limit window updated route=route-api-payments remaining=88",
		"blocked unauthorized request path=/admin/tokens status=401",
	}},
	{"redis-cache", "cache", "node-beijing-01", []string{
		"background aof rewrite finished duration_ms=19",
		"evicted expired session keys count=14",
		"connected_clients=48 used_memory_mb=412",
	}},
	{"postgres-primary", "database", "node-shenzhen-gpu-01", []string{
		"checkpoint complete wrote_buffers=312 sync_time=0.041s",
		"autovacuum analyzed table orders_ledger rows=12400",
		"slow query detected duration=184ms table=telemetry_events",
	}},
}

func buildServerMetricSamples(ts time.Time, idx int) []map[string]any {
	samples := make([]map[string]any, 0, len(clusterNodes))
	tStr := ts.UTC().Format(time.RFC3339Nano)
	for nIdx, n := range clusterNodes {
		wave := math.Sin(float64(idx)*0.18 + n.phase)
		wave2 := math.Cos(float64(idx)*0.43 + float64(nIdx))
		cpu := clampFloat(n.baseCPU+wave*n.ampCPU+wave2*3.5, 8, 96)
		memPct := clampFloat(n.baseMemPct+wave*5.2+wave2*1.4, 20, 94)
		memTotal := n.memTotalGB * 1024 * 1024 * 1024
		memUsed := uint64(float64(memTotal) * memPct / 100.0)
		memAvail := memTotal - memUsed
		rx := math.Max(256*1024, (n.baseRxMB+wave*6.5+wave2*2.0)*1024*1024)
		tx := math.Max(128*1024, (n.baseTxMB+wave*4.2+wave2*1.5)*1024*1024)
		load1 := math.Max(0.2, cpu/25.0+wave2*0.25)

		samples = append(samples, map[string]any{
			"server_id":              n.id,
			"sampled_at":             tStr,
			"cpu_percent":            math.Round(cpu*100) / 100,
			"memory_used_bytes":      memUsed,
			"memory_total_bytes":     memTotal,
			"memory_available_bytes": memAvail,
			"load_1m":                math.Round(load1*100) / 100,
			"load_5m":                math.Round((load1*0.91)*100) / 100,
			"load_15m":               math.Round((load1*0.82)*100) / 100,
			"net_rx_bytes_sec":       math.Round(rx),
			"net_tx_bytes_sec":       math.Round(tx),
			"disk_max_used_percent":  n.diskPct + float64(idx%5)*0.1,
			"uptime_seconds":         uint64(432000 + idx*30),
			"process_count":          n.procs + uint32(idx%7),
		})
	}
	return samples
}

func buildGatewayLogs(ts time.Time, idx int) []map[string]any {
	gateways := []string{"gw-edge-shanghai", "gw-edge-beijing"}
	out := make([]map[string]any, 0, 4)
	for k := 0; k < 4; k++ {
		itemIdx := idx*4 + k
		r := gwRoutes[itemIdx%len(gwRoutes)]
		gw := gateways[(idx+k)%len(gateways)]
		t := ts.Add(time.Duration(k*4) * time.Second).UTC().Format(time.RFC3339Nano)
		isDeny := r.route == "route-admin-tokens" || itemIdx%11 == 0
		status := 200
		result := "allow"
		eventType := "access"
		plane := "data"
		reason := ""
		latency := 11 + ((itemIdx * 7) % 58)
		if r.method == "POST" && !isDeny {
			status = 201
		}
		if isDeny {
			result = "deny"
			eventType = "auth"
			plane = "auth"
			latency = 3 + (itemIdx % 6)
			switch itemIdx % 3 {
			case 0:
				status = 401
				reason = "invalid_token"
			case 1:
				status = 403
				reason = "forbidden_scope"
			default:
				status = 429
				reason = "rate_limited"
			}
		}
		entry := map[string]any{
			"id":          fmt.Sprintf("gw-%d-%d", ts.UnixMilli(), k),
			"occurred_at": t,
			"gateway_id":  gw,
			"route_id":    r.route,
			"event_type":  eventType,
			"plane":       plane,
			"result":      result,
			"status":      status,
			"method":      r.method,
			"path":        r.path,
			"latency_ms":  latency,
			"request_id":  "req-" + randomHex(8),
		}
		if reason != "" {
			entry["reason"] = reason
		}
		out = append(out, entry)
	}
	return out
}

func buildGatewayStream(ts time.Time, idx int) []map[string]any {
	gateways := []string{"gw-edge-shanghai", "gw-edge-beijing"}
	out := make([]map[string]any, 0, 2)
	for k := 0; k < 2; k++ {
		r := gwRoutes[(idx+k)%4]
		out = append(out, map[string]any{
			"occurred_at":  ts.Add(time.Duration(k*7) * time.Second).UTC().Format(time.RFC3339Nano),
			"gateway_id":   gateways[(idx+k)%len(gateways)],
			"route_id":     r.route,
			"client_ip":    fmt.Sprintf("203.0.113.%d", 10+((idx+k)%200)),
			"status":       200,
			"request_path": r.path,
		})
	}
	return out
}

func buildContainerLogs(ts time.Time, idx int) []map[string]any {
	out := make([]map[string]any, 0, 3)
	for k := 0; k < 3; k++ {
		spec := containerSpecs[(idx+k)%len(containerSpecs)]
		msgIdx := (idx + k) % len(spec.msgs)
		level := "info"
		if msgIdx == 2 {
			if (idx+k)%2 == 0 {
				level = "warn"
			} else {
				level = "error"
			}
		}
		out = append(out, map[string]any{
			"timestamp":      ts.Add(time.Duration(k*5) * time.Second).UTC().Format(time.RFC3339Nano),
			"server_id":      spec.server,
			"container_name": spec.name,
			"app_name":       spec.app,
			"level":          level,
			"message":        fmt.Sprintf("[%s] %s (#%d)", spec.name, spec.msgs[msgIdx], idx+1),
		})
	}
	return out
}

type ebpfFlowSpec struct {
	transport string
	direction string
	src       string
	dst       string
	port      string
	iface     string
	baseRate  uint64
}

var ebpfFlows = []ebpfFlowSpec{
	{"TCP", "inbound", "203.0.113.15", "10.0.1.10", "9443", "eth0", 145000},
	{"TCP", "inbound", "198.51.100.42", "10.0.1.10", "9080", "eth0", 98000},
	{"TCP", "inbound", "203.0.113.88", "10.0.1.10", "9100", "eth0", 215000},
	{"TCP", "inbound", "192.0.2.77", "10.0.1.10", "9300", "eth0", 168000},
	{"TCP", "outbound", "10.0.1.10", "10.0.2.21", "5432", "eth0", 84000},
	{"TCP", "outbound", "10.0.1.10", "10.0.2.22", "6379", "eth0", 62000},
	{"UDP", "outbound", "10.0.1.10", "10.0.0.2", "53", "eth0", 12500},
}

var ebpfL7Specs = []struct {
	service string
	method  string
	route   string
	status  string
	baseInc uint64
	avgMs   float64
}{
	{"apisix-gateway", "GET", "/api/v1/orders", "200", 180, 18.0},
	{"apisix-gateway", "POST", "/api/v1/payments", "201", 65, 34.0},
	{"apisix-gateway", "POST", "/admin/tokens", "401", 9, 4.0},
	{"orders-api", "GET", "/orders", "200", 140, 26.0},
	{"orders-api", "POST", "/orders/checkout", "502", 4, 160.0},
	{"cardo-idp", "POST", "/connect/token", "200", 42, 15.0},
}

type promCounters struct {
	c200      uint64
	c201      uint64
	c401      uint64
	c404      uint64
	c502      uint64
	flowBytes [7]uint64
	l7Counts  [6]uint64
	l7Sums    [6]float64
	l7Buckets [6][4]uint64
}

func (p *promCounters) nextLines(ts time.Time, idx int, now time.Time) string {
	wave := math.Sin(float64(idx)*0.22) + 1.4
	p.c200 += uint64(320 + wave*180)
	p.c201 += uint64(65 + wave*35)
	p.c401 += uint64(8 + (idx%4)*5)
	p.c404 += uint64(12 + (idx%5)*4)
	p.c502 += uint64(2 + (idx%3)*2)

	tsMs := ts.UTC().UnixMilli()
	var b strings.Builder
	fmt.Fprintf(&b, "apisix_http_status{code=\"200\",route=\"route-api-orders\"} %d %d\n", p.c200, tsMs)
	fmt.Fprintf(&b, "apisix_http_status{code=\"201\",route=\"route-api-payments\"} %d %d\n", p.c201, tsMs)
	fmt.Fprintf(&b, "apisix_http_status{code=\"401\",route=\"route-admin-tokens\"} %d %d\n", p.c401, tsMs)
	fmt.Fprintf(&b, "apisix_http_status{code=\"404\",route=\"route-api-users\"} %d %d\n", p.c404, tsMs)
	fmt.Fprintf(&b, "apisix_http_status{code=\"502\",route=\"route-api-payments\"} %d %d\n", p.c502, tsMs)

	for i, f := range ebpfFlows {
		inc := uint64(float64(f.baseRate) * (0.75 + 0.35*wave + float64((idx+i)%3)*0.1))
		p.flowBytes[i] += inc
		fmt.Fprintf(
			&b,
			"beyla_network_flow_bytes_total{transport=%q,direction=%q,src_address=%q,dst_address=%q,dst_port=%q,iface=%q} %d %d\n",
			f.transport, f.direction, f.src, f.dst, f.port, f.iface, p.flowBytes[i], tsMs,
		)
	}

	bounds := [4]string{"0.025", "0.1", "0.5", "+Inf"}
	for i, spec := range ebpfL7Specs {
		inc := uint64(float64(spec.baseInc) * (0.7 + 0.4*wave))
		if inc == 0 {
			inc = 1
		}
		p.l7Counts[i] += inc
		p.l7Sums[i] += float64(inc) * (spec.avgMs / 1000.0)
		p.l7Buckets[i][0] += inc * 6 / 10
		p.l7Buckets[i][1] += inc * 9 / 10
		p.l7Buckets[i][2] += inc * 98 / 100
		p.l7Buckets[i][3] += inc

		labels := fmt.Sprintf("service_name=%q,http_request_method=%q,http_route=%q,http_response_status_code=%q",
			spec.service, spec.method, spec.route, spec.status)
		fmt.Fprintf(&b, "http_server_request_duration_seconds_count{%s} %d %d\n", labels, p.l7Counts[i], tsMs)
		fmt.Fprintf(&b, "http_server_request_duration_seconds_sum{%s} %.4f %d\n", labels, p.l7Sums[i], tsMs)
		for bi, le := range bounds {
			fmt.Fprintf(&b, "http_server_request_duration_seconds_bucket{%s,le=%q} %d %d\n", labels, le, p.l7Buckets[i][bi], tsMs)
		}
	}

	age := now.Sub(ts)
	if age <= 25*time.Minute {
		fmt.Fprintf(&b, "ALERTS{alertname=\"ServerHighCPU\",alertstate=\"firing\",severity=\"warning\",server_id=\"node-shenzhen-gpu-01\"} 1 %d\n", tsMs)
	}
	if age <= 12*time.Minute {
		fmt.Fprintf(&b, "ALERTS{alertname=\"GatewayDenySpike\",alertstate=\"pending\",severity=\"warning\",gateway_id=\"gw-edge-beijing\"} 1 %d\n", tsMs)
	}
	return b.String()
}

func buildOTLPTrace(ts time.Time, idx int, serviceName string) map[string]any {
	traceID := randomHex(16)
	rootSpanID := randomHex(8)
	authSpanID := randomHex(8)
	checkoutSpanID := randomHex(8)
	dbSpanID := randomHex(8)
	cacheSpanID := randomHex(8)

	startNs := ts.UTC().UnixNano()
	baseDurMs := 28 + ((idx * 17) % 190)
	isErr := idx%7 == 0
	if isErr {
		baseDurMs += 140
	}
	rootEndNs := startNs + int64(baseDurMs)*int64(time.Millisecond)
	statusCode := 1
	statusMsg := ""
	if isErr {
		statusCode = 2
		statusMsg = "upstream timeout"
	}

	opName := "GET /api/v1/orders"
	if idx%3 == 1 {
		opName = "POST /api/v1/payments"
	} else if idx%3 == 2 {
		opName = "GET /api/v1/nodes"
	}

	return map[string]any{
		"resourceSpans": []map[string]any{
			{
				"resource": map[string]any{
					"attributes": []map[string]any{
						{"key": "service.name", "value": map[string]string{"stringValue": serviceName}},
						{"key": "deployment.environment", "value": map[string]string{"stringValue": "preview"}},
					},
				},
				"scopeSpans": []map[string]any{
					{
						"spans": []map[string]any{
							makeSpan(traceID, rootSpanID, "", opName, 2, startNs, rootEndNs, statusCode, statusMsg, map[string]string{
								"http.method": strings.Split(opName, " ")[0],
								"http.route":  strings.Split(opName, " ")[1],
							}),
							makeSpan(traceID, authSpanID, rootSpanID, "cardo-auth.resolve", 3, startNs+int64(2*time.Millisecond), startNs+int64(11*time.Millisecond), 1, "", map[string]string{
								"peer.service": "cardo-idp",
							}),
							makeSpan(traceID, cacheSpanID, rootSpanID, "redis.get session", 3, startNs+int64(12*time.Millisecond), startNs+int64(16*time.Millisecond), 1, "", map[string]string{
								"db.system": "redis",
							}),
							makeSpan(traceID, checkoutSpanID, rootSpanID, "orders-api.handle", 3, startNs+int64(17*time.Millisecond), rootEndNs-int64(2*time.Millisecond), statusCode, statusMsg, map[string]string{
								"peer.service": "orders-api",
							}),
							makeSpan(traceID, dbSpanID, checkoutSpanID, "postgres.query orders", 3, startNs+int64(20*time.Millisecond), rootEndNs-int64(5*time.Millisecond), 1, "", map[string]string{
								"db.system": "postgresql",
							}),
						},
					},
				},
			},
		},
	}
}

func makeSpan(
	traceID, spanID, parentID, name string,
	kind int,
	startNs, endNs int64,
	statusCode int,
	statusMsg string,
	attrs map[string]string,
) map[string]any {
	attrList := make([]map[string]any, 0, len(attrs))
	for k, v := range attrs {
		attrList = append(attrList, map[string]any{
			"key":   k,
			"value": map[string]string{"stringValue": v},
		})
	}
	status := map[string]any{"code": statusCode}
	if statusMsg != "" {
		status["message"] = statusMsg
	}
	span := map[string]any{
		"traceId":           traceID,
		"spanId":            spanID,
		"name":              name,
		"kind":              kind,
		"startTimeUnixNano": fmt.Sprintf("%d", startNs),
		"endTimeUnixNano":   fmt.Sprintf("%d", endNs),
		"attributes":        attrList,
		"status":            status,
	}
	if parentID != "" {
		span["parentSpanId"] = parentID
	}
	return span
}

func clampFloat(v, minV, maxV float64) float64 {
	if v < minV {
		return minV
	}
	if v > maxV {
		return maxV
	}
	return v
}
