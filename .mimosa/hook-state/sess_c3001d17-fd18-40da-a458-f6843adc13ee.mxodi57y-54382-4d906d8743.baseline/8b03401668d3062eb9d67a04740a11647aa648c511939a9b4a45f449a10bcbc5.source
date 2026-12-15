package serveragent

import (
	"bytes"
	"context"
	"crypto/ecdsa"
	"crypto/elliptic"
	"crypto/rand"
	"crypto/sha256"
	"crypto/tls"
	"crypto/x509"
	"crypto/x509/pkix"
	"encoding/pem"
	"errors"
	"fmt"
	"log"
	"net/url"
	"os"
	"strings"
	"sync"
	"sync/atomic"
	"time"

	agentclient "cardo-agent/internal/client"
	"cardo-agent/internal/config"
	"cardo-agent/internal/dockerapi"
	agentv1 "cardo-agent/internal/proto/agentv1"

	"google.golang.org/grpc"
	"google.golang.org/grpc/credentials"
)

const (
	renewThreshold = 7 * 24 * time.Hour
	minBackoff     = time.Second
	maxBackoff     = 30 * time.Second
)

type Runner struct {
	cfg        *config.Config
	dataDir    string
	terminated atomic.Bool

	telemetry          sampleBuffer
	telemetryMu        sync.Mutex
	telemetryLastError string

	dockerMu       sync.Mutex
	docker         *dockerapi.Client
	artifactMu     sync.Mutex
	artifactClient *agentclient.Client
}

func New(cfg *config.Config, dataDir string) *Runner {
	return &Runner{cfg: cfg, dataDir: dataDir}
}

// Run 保持 gRPC 长连接，断线按 1s→30s 指数退避重连。
func (r *Runner) Run(ctx context.Context) error {
	sweepUploadJournal(r.dataDir)
	cleanupUpdateArtifacts()

	backoff := minBackoff

	for {
		started := time.Now()
		err := r.session(ctx)

		if r.terminated.Load() || errors.Is(err, errTerminated) {
			log.Printf("面板已注销本服务器代理，代理停止运行。")
			return nil
		}
		if ctx.Err() != nil {
			return ctx.Err()
		}
		if err != nil {
			log.Printf("服务器代理连接中断: %v", err)
		}
		if time.Since(started) > time.Minute {
			backoff = minBackoff
		}

		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-time.After(backoff):
		}

		backoff *= 2
		if backoff > maxBackoff {
			backoff = maxBackoff
		}
	}
}

func (r *Runner) session(ctx context.Context) error {
	creds, err := r.credentials()
	if err != nil {
		return err
	}

	target, err := grpcTarget(r.cfg.PanelURL)
	if err != nil {
		return err
	}

	conn, err := grpc.NewClient(target, grpc.WithTransportCredentials(creds))
	if err != nil {
		return err
	}
	defer conn.Close()

	client := agentv1.NewAgentControlClient(conn)
	runCtx, cancel := context.WithCancel(ctx)
	defer cancel()

	results := make(chan error, 2)
	go func() { results <- r.telemetryLoop(runCtx, client) }()
	go func() { results <- r.controlLoop(runCtx, client) }()

	err = <-results
	cancel()

	if r.terminated.Load() {
		return errTerminated
	}
	return err
}

func (r *Runner) credentials() (credentials.TransportCredentials, error) {
	certificate, err := tls.LoadX509KeyPair(r.cfg.CertPath, r.cfg.KeyPath)
	if err != nil {
		return nil, fmt.Errorf("加载代理证书失败: %w", err)
	}

	panel, err := url.Parse(r.cfg.PanelURL)
	if err != nil {
		return nil, fmt.Errorf("面板地址不合法: %w", err)
	}

	tlsConfig := &tls.Config{
		Certificates: []tls.Certificate{certificate},
		MinVersion:   tls.VersionTLS12,
		ServerName:   panel.Hostname(),
	}

	// ca.pem 是代理客户端证书的签发 CA，不是面板 TLS 证书的根；
	// 面板监听证书通常自签，因此优先用入网时记录的指纹固定。
	if strings.TrimSpace(r.cfg.ServerCertSHA256) != "" {
		expected, err := normalizeFingerprint(r.cfg.ServerCertSHA256)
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

func (r *Runner) maybeRenew(
	ctx context.Context,
	client agentv1.AgentControlClient) (bool, error) {
	payload, err := os.ReadFile(r.cfg.CertPath)
	if err != nil {
		return false, err
	}

	block, _ := pem.Decode(payload)
	if block == nil {
		return false, fmt.Errorf("证书 PEM 无效")
	}

	certificate, err := x509.ParseCertificate(block.Bytes)
	if err != nil {
		return false, err
	}

	if time.Until(certificate.NotAfter) > renewThreshold {
		return false, nil
	}

	key, err := ecdsa.GenerateKey(elliptic.P256(), rand.Reader)
	if err != nil {
		return false, err
	}

	request := &x509.CertificateRequest{Subject: pkix.Name{CommonName: r.cfg.ServerID}}
	der, err := x509.CreateCertificateRequest(rand.Reader, request, key)
	if err != nil {
		return false, err
	}
	csrPem := pem.EncodeToMemory(&pem.Block{Type: "CERTIFICATE REQUEST", Bytes: der})
	keyDer, err := x509.MarshalPKCS8PrivateKey(key)
	if err != nil {
		return false, err
	}
	keyPem := pem.EncodeToMemory(&pem.Block{Type: "PRIVATE KEY", Bytes: keyDer})

	rpcCtx, cancel := context.WithTimeout(ctx, 30*time.Second)
	defer cancel()

	response, err := client.RenewCertificate(rpcCtx, &agentv1.RenewCertificateRequest{
		ServerId: r.cfg.ServerID,
		CsrPem:   string(csrPem),
	})
	if err != nil {
		return false, err
	}

	if err := writeFileAtomic(r.cfg.KeyPath, keyPem); err != nil {
		return false, err
	}
	if err := writeFileAtomic(r.cfg.CertPath, []byte(response.CertificatePem)); err != nil {
		return false, err
	}
	if response.CaPem != "" && r.cfg.CAPath != "" {
		if err := writeFileAtomic(r.cfg.CAPath, []byte(response.CaPem)); err != nil {
			return false, err
		}
	}

	log.Printf("证书续期完成，将于 %s 过期", time.Unix(response.ExpiresAtUnix, 0).Format(time.RFC3339))
	return true, nil
}
