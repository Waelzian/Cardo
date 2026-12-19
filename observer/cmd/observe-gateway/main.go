package main

import (
	"context"
	"errors"
	"log/slog"
	"net/http"
	"os"
	"os/signal"
	"syscall"
	"time"

	"cardo-observer/gateway/internal/auth"
	"cardo-observer/gateway/internal/config"
	"cardo-observer/gateway/internal/health"
	"cardo-observer/gateway/internal/ingest"
	"cardo-observer/gateway/internal/proxy"
)

func main() {
	logger := slog.New(slog.NewJSONHandler(os.Stdout, nil))
	cfg := config.Load()

	if (cfg.IngestToken == "" || cfg.M2MToken == "") && !cfg.AllowInsecureDev {
		logger.Error("OBSERVE_INGEST_TOKEN and OBSERVE_M2M_TOKEN are required unless OBSERVE_ALLOW_INSECURE_DEV=true")
		os.Exit(1)
	}

	client := &http.Client{Timeout: cfg.HTTPTimeout}
	otlp := ingest.NewOTLPHandler(client, cfg.VMURL, cfg.VLURL, cfg.VTURL, cfg.MaxBodyBytes)
	logs := ingest.NewLogsHandler(client, cfg.VLURL, cfg.MaxBodyBytes)
	metrics := ingest.NewMetricsHandler(client, cfg.VMURL, cfg.MaxBodyBytes)
	healthH := health.NewHandler(cfg.VMURL, cfg.VLURL, cfg.VTURL, cfg.VMAlertURL)

	queryRouter, err := proxy.NewQueryRouter(cfg.VMURL, cfg.VLURL, cfg.VTURL)
	if err != nil {
		logger.Error("failed to initialize query proxy", "error", err)
		os.Exit(1)
	}

	ingestGuard := auth.RequireBearer(cfg.IngestToken, "ingest", logger)
	m2mGuard := auth.RequireBearer(cfg.M2MToken, "m2m_query", logger)

	mux := http.NewServeMux()
	mux.HandleFunc("GET /health/live", healthH.Live)
	mux.HandleFunc("GET /health/ready", healthH.Ready)

	// Ingest routes (OTLP/HTTP + Cardo structured telemetry/logs)
	mux.Handle("POST /v1/metrics", ingestGuard(http.HandlerFunc(otlp.Metrics)))
	mux.Handle("POST /v1/logs", ingestGuard(http.HandlerFunc(otlp.Logs)))
	mux.Handle("POST /v1/traces", ingestGuard(http.HandlerFunc(otlp.Traces)))
	mux.Handle("POST /ingest/gateway/logs", ingestGuard(http.HandlerFunc(logs.GatewayLogs)))
	mux.Handle("POST /ingest/gateway/stream", ingestGuard(http.HandlerFunc(logs.GatewayStream)))
	mux.Handle("POST /ingest/containers/logs", ingestGuard(http.HandlerFunc(logs.ContainerLogs)))
	mux.Handle("POST /ingest/servers/metrics", ingestGuard(http.HandlerFunc(metrics.ServerMetrics)))
	mux.Handle("POST /ingest/gateway/metrics", ingestGuard(http.HandlerFunc(metrics.GatewayMetrics)))
	mux.Handle("POST /api/v1/write", ingestGuard(http.HandlerFunc(metrics.RemoteWrite)))

	// Cardo control-plane query prefixes: /query/{metrics,logs,traces}/... -> engine APIs.
	mux.Handle("GET /query/metrics/", m2mGuard(http.HandlerFunc(queryRouter.Metrics)))
	mux.Handle("POST /query/metrics/", m2mGuard(http.HandlerFunc(queryRouter.Metrics)))
	mux.Handle("GET /query/logs/", m2mGuard(http.HandlerFunc(queryRouter.Logs)))
	mux.Handle("POST /query/logs/", m2mGuard(http.HandlerFunc(queryRouter.Logs)))
	mux.Handle("GET /query/traces/", m2mGuard(http.HandlerFunc(queryRouter.Traces)))

	// M2M query routes (for Cardo Control Plane or external automation)
	mux.Handle("GET /api/v1/query", m2mGuard(http.HandlerFunc(queryRouter.Metrics)))
	mux.Handle("POST /api/v1/query", m2mGuard(http.HandlerFunc(queryRouter.Metrics)))
	mux.Handle("GET /api/v1/query_range", m2mGuard(http.HandlerFunc(queryRouter.Metrics)))
	mux.Handle("POST /api/v1/query_range", m2mGuard(http.HandlerFunc(queryRouter.Metrics)))
	mux.Handle("GET /api/v1/labels", m2mGuard(http.HandlerFunc(queryRouter.Metrics)))
	mux.Handle("GET /api/v1/label/", m2mGuard(http.HandlerFunc(queryRouter.Metrics)))
	mux.Handle("GET /api/v1/series", m2mGuard(http.HandlerFunc(queryRouter.Metrics)))
	mux.Handle("GET /select/logsql/", m2mGuard(http.HandlerFunc(queryRouter.Logs)))
	mux.Handle("POST /select/logsql/", m2mGuard(http.HandlerFunc(queryRouter.Logs)))
	mux.Handle("GET /api/traces", m2mGuard(http.HandlerFunc(queryRouter.Traces)))
	mux.Handle("GET /api/traces/", m2mGuard(http.HandlerFunc(queryRouter.Traces)))
	mux.Handle("GET /api/services", m2mGuard(http.HandlerFunc(queryRouter.Traces)))
	mux.Handle("GET /api/services/", m2mGuard(http.HandlerFunc(queryRouter.Traces)))

	server := &http.Server{
		Addr:              cfg.HTTPAddr,
		Handler:           mux,
		ReadHeaderTimeout: 5 * time.Second,
		ReadTimeout:       30 * time.Second,
		WriteTimeout:      30 * time.Second,
		IdleTimeout:       60 * time.Second,
	}

	ctx, stop := signal.NotifyContext(context.Background(), syscall.SIGINT, syscall.SIGTERM)
	defer stop()

	go func() {
		logger.Info("observe-gateway listening", "addr", cfg.HTTPAddr)
		if err := server.ListenAndServe(); err != nil && !errors.Is(err, http.ErrServerClosed) {
			logger.Error("server exited unexpectedly", "error", err)
			os.Exit(1)
		}
	}()

	<-ctx.Done()
	logger.Info("shutting down observe-gateway")
	shutdownCtx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()
	if err := server.Shutdown(shutdownCtx); err != nil {
		logger.Error("graceful shutdown failed", "error", err)
	}
}
