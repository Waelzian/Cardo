package auth

import (
	"crypto/subtle"
	"encoding/json"
	"log/slog"
	"net/http"
	"strings"
)

// RequireBearer protects an HTTP handler with a static Bearer token (fail-closed by default).
// An empty token only reaches this middleware when OBSERVE_ALLOW_INSECURE_DEV=true is explicitly set at startup.
func RequireBearer(token, scope string, logger *slog.Logger) func(http.Handler) http.Handler {
	if token == "" && logger != nil {
		logger.Warn("bearer token is empty; endpoint running in open local dev mode", "scope", scope)
	}

	expected := []byte(token)
	return func(next http.Handler) http.Handler {
		return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			if len(expected) == 0 {
				next.ServeHTTP(w, r)
				return
			}

			presented, ok := extractBearer(r.Header.Get("Authorization"))
			if !ok || subtle.ConstantTimeCompare([]byte(presented), expected) != 1 {
				writeJSONError(w, http.StatusUnauthorized, "unauthorized", "missing or invalid bearer token")
				return
			}

			next.ServeHTTP(w, r)
		})
	}
}

func extractBearer(header string) (string, bool) {
	if len(header) < 8 {
		return "", false
	}
	if !strings.EqualFold(header[:7], "Bearer ") {
		return "", false
	}
	token := strings.TrimSpace(header[7:])
	return token, token != ""
}

func writeJSONError(w http.ResponseWriter, status int, code, message string) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(map[string]string{
		"code":    code,
		"message": message,
	})
}
