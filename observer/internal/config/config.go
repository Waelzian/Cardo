package config

import (
	"os"
	"strconv"
	"strings"
	"time"
)

// Config holds runtime settings for observe-gateway.
type Config struct {
	HTTPAddr         string
	VMURL            string
	VLURL            string
	VTURL            string
	VMAlertURL       string
	IngestToken      string
	M2MToken         string
	AllowInsecureDev bool
	HTTPTimeout      time.Duration
	MaxBodyBytes     int64
}

// Load reads configuration from environment variables with safe defaults.
func Load() Config {
	return Config{
		HTTPAddr:         envOr("OBSERVE_HTTP_ADDR", ":4318"),
		VMURL:            trimURL(envOr("VM_URL", "http://victoriametrics:8428")),
		VLURL:            trimURL(envOr("VL_URL", "http://victorialogs:9428")),
		VTURL:            trimURL(envOr("VT_URL", "http://victoriatraces:10428")),
		VMAlertURL:       trimURL(envOr("VMALERT_URL", "http://vmalert:8880")),
		IngestToken:      strings.TrimSpace(os.Getenv("OBSERVE_INGEST_TOKEN")),
		M2MToken:         strings.TrimSpace(os.Getenv("OBSERVE_M2M_TOKEN")),
		AllowInsecureDev: envBool("OBSERVE_ALLOW_INSECURE_DEV"),
		HTTPTimeout:      time.Duration(envInt("HTTP_TIMEOUT_SECONDS", 15)) * time.Second,
		MaxBodyBytes:     int64(envInt("MAX_BODY_MIB", 16)) * 1024 * 1024,
	}
}

func envBool(key string) bool {
	v := strings.TrimSpace(os.Getenv(key))
	return strings.EqualFold(v, "true") || v == "1"
}

func envOr(key, fallback string) string {
	if v := strings.TrimSpace(os.Getenv(key)); v != "" {
		return v
	}
	return fallback
}

func envInt(key string, fallback int) int {
	raw := strings.TrimSpace(os.Getenv(key))
	if raw == "" {
		return fallback
	}
	v, err := strconv.Atoi(raw)
	if err != nil || v <= 0 {
		return fallback
	}
	return v
}

func trimURL(raw string) string {
	return strings.TrimRight(raw, "/")
}
