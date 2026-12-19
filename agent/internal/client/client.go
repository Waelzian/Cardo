package client

import (
	"bytes"
	"context"
	"crypto/sha256"
	"crypto/tls"
	"crypto/x509"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"strings"
	"sync/atomic"
	"time"
)

// HTTPError 保留面板响应状态码，供代理识别 401/撤销自停。
type HTTPError struct {
	StatusCode int
	Body       string
}

func (e *HTTPError) Error() string {
	return fmt.Sprintf("面板返回 %d: %s", e.StatusCode, strings.TrimSpace(e.Body))
}

// IsUnauthorized 判断错误是否为面板认证失败（证书无效或已撤销）。
func IsUnauthorized(err error) bool {
	var httpErr *HTTPError
	return errors.As(err, &httpErr) && httpErr.StatusCode == http.StatusUnauthorized
}

func newHTTPError(statusCode int, payload []byte) error {
	return &HTTPError{StatusCode: statusCode, Body: string(payload)}
}

type Client struct {
	base     string
	http     *http.Client
	stream   *http.Client
	external *http.Client

	certificate atomic.Pointer[tls.Certificate]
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

	var certificate *tls.Certificate
	if certFile != "" && keyFile != "" {
		loaded, err := tls.LoadX509KeyPair(certFile, keyFile)
		if err != nil {
			return nil, fmt.Errorf("加载代理证书失败: %w", err)
		}
		certificate = &loaded
	}

	transport := &http.Transport{
		TLSClientConfig: tlsConfig,
		Proxy:           http.ProxyFromEnvironment,
	}

	httpClient := &Client{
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
	}

	httpClient.certificate.Store(certificate)

	// 续期后下次握手必须使用新证书；回调读取指针，避免重启进程。
	tlsConfig.GetClientCertificate = func(*tls.CertificateRequestInfo) (*tls.Certificate, error) {
		// 入网阶段还没有客户端证书：必须返回非 nil 空证书，否则 Go crypto/tls TLS 1.3 握手会触发空指针 panic。
		if cert := httpClient.certificate.Load(); cert != nil {
			return cert, nil
		}
		return &tls.Certificate{}, nil
	}

	return httpClient, nil
}

// ReloadCertificate 用续期后的证书替换后续握手使用的客户端证书。
func (c *Client) ReloadCertificate(certPEM, keyPEM []byte) error {
	certificate, err := tls.X509KeyPair(certPEM, keyPEM)
	if err != nil {
		return fmt.Errorf("加载续期证书失败: %w", err)
	}
	c.certificate.Store(&certificate)
	return nil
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
		return newHTTPError(response.StatusCode, payload)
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
		return nil, newHTTPError(response.StatusCode, payload)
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
		return nil, 0, newHTTPError(response.StatusCode, payload)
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
