package proxy

import (
	"net/http"
	"net/http/httputil"
	"net/url"
	"strings"
	"time"
)

// QueryRouter routes M2M query API requests to VictoriaMetrics, VictoriaLogs, and VictoriaTraces.
type QueryRouter struct {
	vmProxy http.Handler
	vlProxy http.Handler
	vtProxy http.Handler
}

// NewQueryRouter constructs reverse proxies for the three observability engines.
func NewQueryRouter(vmURL, vlURL, vtURL string) (*QueryRouter, error) {
	vm, err := newSingleHostProxy(vmURL, 0)
	if err != nil {
		return nil, err
	}
	vl, err := newSingleHostProxy(vlURL, -1)
	if err != nil {
		return nil, err
	}
	vt, err := newSingleHostProxy(vtURL, 0)
	if err != nil {
		return nil, err
	}
	return &QueryRouter{
		vmProxy: vm,
		vlProxy: vl,
		vtProxy: vt,
	}, nil
}

// Metrics forwards PromQL / Prometheus HTTP API requests to VictoriaMetrics.
func (q *QueryRouter) Metrics(w http.ResponseWriter, r *http.Request) {
	q.vmProxy.ServeHTTP(w, withPath(r, stripPrefix(r.URL.Path, "/query/metrics")))
}

// Logs forwards LogsQL HTTP API requests to VictoriaLogs.
func (q *QueryRouter) Logs(w http.ResponseWriter, r *http.Request) {
	q.vlProxy.ServeHTTP(w, withPath(r, stripPrefix(r.URL.Path, "/query/logs")))
}

// Traces forwards Jaeger Query API requests to VictoriaTraces (/select/jaeger/...).
func (q *QueryRouter) Traces(w http.ResponseWriter, r *http.Request) {
	path := stripPrefix(r.URL.Path, "/query/traces")
	q.vtProxy.ServeHTTP(w, withPath(r, "/select/jaeger"+path))
}

func stripPrefix(path, prefix string) string {
	if path == prefix {
		return "/"
	}
	if strings.HasPrefix(path, prefix+"/") {
		return path[len(prefix):]
	}
	return path
}

func withPath(r *http.Request, path string) *http.Request {
	r2 := r.Clone(r.Context())
	u := *r.URL
	u.Path = path
	u.RawPath = ""
	r2.URL = &u
	return r2
}

func newSingleHostProxy(rawURL string, flushInterval time.Duration) (http.Handler, error) {
	target, err := url.Parse(rawURL)
	if err != nil {
		return nil, err
	}
	proxy := httputil.NewSingleHostReverseProxy(target)
	proxy.FlushInterval = flushInterval
	origDirector := proxy.Director
	proxy.Director = func(req *http.Request) {
		origDirector(req)
		req.Host = target.Host
	}
	return proxy, nil
}
