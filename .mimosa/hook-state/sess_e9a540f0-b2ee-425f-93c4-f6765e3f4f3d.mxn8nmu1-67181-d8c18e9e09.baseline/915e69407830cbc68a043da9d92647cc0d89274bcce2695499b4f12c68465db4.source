package client

import (
	"bytes"
	"context"
	"crypto/sha256"
	"crypto/tls"
	"crypto/x509"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"strings"
	"time"
)

type Client struct {
	base     string
	http     *http.Client
	stream   *http.Client
	external *http.Client
}

func New(panelURL, fingerprint, certFile, keyFile string) (*Client, error) {
	if !strings.HasPrefix(panelURL, "https://") {
		return nil, fmt.Errorf("panel URL 必须是 https")
	}

	tlsConfig := &tls.Config{MinVersion: tls.VersionTLS12}

	if strings.TrimSpace(fingerprint) != "" {
		expected, err := normalizeFingerprint(fingerprint)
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

	if certFile != "" && keyFile != "" {
		certificate, err := tls.LoadX509KeyPair(certFile, keyFile)
		if err != nil {
			return nil, fmt.Errorf("加载代理证书失败: %w", err)
		}
		tlsConfig.Certificates = []tls.Certificate{certificate}
	}

	transport := &http.Transport{
		TLSClientConfig: tlsConfig,
		Proxy:           http.ProxyFromEnvironment,
	}

	return &Client{
		base: strings.TrimRight(panelURL, "/"),
		http: &http.Client{
			Timeout:   70 * time.Second,
			Transport: transport,
		},
		// 制品下载可能持续数分钟，不能套用 70s 的总超时。
		stream: &http.Client{Transport: transport},
		// 外部制品 URL 使用标准系统信任链，不能套用面板证书指纹。
		external: &http.Client{
			Transport: &http.Transport{Proxy: http.ProxyFromEnvironment},
		},
	}, nil
}

func (c *Client) PostJSON(ctx context.Context, path string, in, out any) error {
	body, err := json.Marshal(in)
	if err != nil {
		return err
	}

	request, err := http.NewRequestWithContext(ctx, http.MethodPost, c.base+path, bytes.NewReader(body))
	if err != nil {
		return err
	}
	request.Header.Set("Content-Type", "application/json")
	request.Header.Set("X-Cardo-Agent-Protocol", "1")

	response, err := c.http.Do(request)
	if err != nil {
		return err
	}
	defer response.Body.Close()

	payload, err := io.ReadAll(io.LimitReader(response.Body, 1<<20))
	if err != nil {
		return err
	}

	if response.StatusCode < 200 || response.StatusCode >= 300 {
		return fmt.Errorf("面板返回 %d: %s", response.StatusCode, strings.TrimSpace(string(payload)))
	}

	if out == nil || len(payload) == 0 {
		return nil
	}

	return json.Unmarshal(payload, out)
}

func (c *Client) GetBytes(ctx context.Context, path string) ([]byte, error) {
	request, err := http.NewRequestWithContext(ctx, http.MethodGet, c.base+path, nil)
	if err != nil {
		return nil, err
	}
	request.Header.Set("X-Cardo-Agent-Protocol", "1")

	response, err := c.http.Do(request)
	if err != nil {
		return nil, err
	}
	defer response.Body.Close()

	payload, err := io.ReadAll(response.Body)
	if err != nil {
		return nil, err
	}

	if response.StatusCode < 200 || response.StatusCode >= 300 {
		return nil, fmt.Errorf("面板返回 %d: %s", response.StatusCode, strings.TrimSpace(string(payload)))
	}

	return payload, nil
}

// OpenArtifact 拉取控制面相对路径或完整 URL 的制品，返回流与声明长度。
// 调用方负责关闭返回的流并限制读取大小。
func (c *Client) OpenArtifact(ctx context.Context, rawURL string) (io.ReadCloser, int64, error) {
	target := strings.TrimSpace(rawURL)
	isExternal := strings.HasPrefix(target, "http://") || strings.HasPrefix(target, "https://")
	if !isExternal {
		if !strings.HasPrefix(target, "/") {
			target = "/" + target
		}
		target = c.base + target
	}

	request, err := http.NewRequestWithContext(ctx, http.MethodGet, target, nil)
	if err != nil {
		return nil, 0, err
	}
	request.Header.Set("X-Cardo-Agent-Protocol", "1")

	httpClient := c.stream
	if isExternal {
		httpClient = c.external
	}

	response, err := httpClient.Do(request)
	if err != nil {
		return nil, 0, err
	}

	if response.StatusCode != http.StatusOK {
		defer response.Body.Close()
		payload, _ := io.ReadAll(io.LimitReader(response.Body, 4096))
		return nil, 0, fmt.Errorf(
			"面板返回 %d: %s",
			response.StatusCode,
			strings.TrimSpace(string(payload)))
	}

	return response.Body, response.ContentLength, nil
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
