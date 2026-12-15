package agent

import (
	"bytes"
	"crypto/sha256"
	"crypto/tls"
	"crypto/x509"
	"encoding/hex"
	"fmt"
	"net/url"
	"strings"

	"cardo-agent/internal/config"

	"google.golang.org/grpc/credentials"
)

func gatewayTarget(panelURL string) (string, error) {
	parsed, err := url.Parse(panelURL)
	if err != nil || parsed.Host == "" {
		return "", fmt.Errorf("面板地址不合法: %s", panelURL)
	}
	host := parsed.Host
	if !strings.Contains(host, ":") {
		if parsed.Scheme == "http" {
			host += ":80"
		} else {
			host += ":443"
		}
	}
	return host, nil
}

func gatewayCredentials(cfg *config.Config) (credentials.TransportCredentials, error) {
	certificate, err := tls.LoadX509KeyPair(cfg.CertPath, cfg.KeyPath)
	if err != nil {
		return nil, fmt.Errorf("加载代理证书失败: %w", err)
	}

	panel, err := url.Parse(cfg.PanelURL)
	if err != nil {
		return nil, fmt.Errorf("面板地址不合法: %w", err)
	}

	tlsConfig := &tls.Config{
		Certificates: []tls.Certificate{certificate},
		MinVersion:   tls.VersionTLS12,
		ServerName:   panel.Hostname(),
	}

	if strings.TrimSpace(cfg.ServerCertSHA256) != "" {
		expected, err := normalizeFingerprint(cfg.ServerCertSHA256)
		if err != nil {
			return nil, err
		}
		tlsConfig.InsecureSkipVerify = true
		tlsConfig.VerifyPeerCertificate = func(rawCerts [][]byte, _ [][]*x509.Certificate) error {
			if len(rawCerts) == 0 {
				return fmt.Errorf("服务器未提供证书")
			}
			sum := sha256.Sum256(rawCerts[0])
			if !bytes.Equal(sum[:], expected) {
				return fmt.Errorf("服务器证书指纹不匹配")
			}
			return nil
		}
	}

	return credentials.NewTLS(tlsConfig), nil
}

func normalizeFingerprint(value string) ([]byte, error) {
	cleaned := strings.ToLower(strings.TrimSpace(value))
	cleaned = strings.ReplaceAll(cleaned, ":", "")
	cleaned = strings.ReplaceAll(cleaned, " ", "")

	decoded, err := hex.DecodeString(cleaned)
	if err != nil || len(decoded) != sha256.Size {
		return nil, fmt.Errorf("服务器证书指纹必须是 SHA-256 hex")
	}
	return decoded, nil
}
