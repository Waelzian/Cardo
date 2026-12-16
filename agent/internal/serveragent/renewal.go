package serveragent

import (
	"context"
	"crypto/ecdsa"
	"crypto/elliptic"
	"crypto/rand"
	"crypto/x509"
	"crypto/x509/pkix"
	"encoding/pem"
	"fmt"
	"log"
	"os"
	"path/filepath"
	"time"

	agentv1 "cardo-agent/internal/proto/agentv1"

	"google.golang.org/grpc"
)

const (
	renewalCheckInterval = 6 * time.Hour
	renewalMinBackoff    = 5 * time.Second
	renewalMaxBackoff    = 5 * time.Minute
)

// renewalLoop 独立于遥测与会话心跳：证书剩余寿命低于阈值时通过 gRPC 续期并触发会话重连。
func (r *Runner) renewalLoop(ctx context.Context) {
	backoff := renewalMinBackoff

	for {
		renewed, err := r.renewCertificateOnce(ctx)
		if err != nil {
			log.Printf("证书续期失败: %v", err)
			select {
			case <-ctx.Done():
				return
			case <-time.After(backoff):
			}
			backoff *= 2
			if backoff > renewalMaxBackoff {
				backoff = renewalMaxBackoff
			}
			continue
		}

		backoff = renewalMinBackoff
		if renewed {
			log.Printf("证书续期完成，将使用新证书重新握手。")
			select {
			case r.renewed <- struct{}{}:
			default:
			}
		}

		select {
		case <-ctx.Done():
			return
		case <-time.After(renewalCheckInterval):
		}
	}
}

func (r *Runner) renewCertificateOnce(ctx context.Context) (bool, error) {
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

	creds, err := r.credentials()
	if err != nil {
		return false, err
	}
	target, err := grpcTarget(r.cfg.PanelURL)
	if err != nil {
		return false, err
	}
	conn, err := grpc.NewClient(target, grpc.WithTransportCredentials(creds))
	if err != nil {
		return false, err
	}
	defer conn.Close()

	client := agentv1.NewAgentControlClient(conn)
	rpcCtx, cancel := context.WithTimeout(ctx, 30*time.Second)
	defer cancel()

	response, err := client.RenewCertificate(rpcCtx, &agentv1.RenewCertificateRequest{
		ServerId: r.cfg.ServerID,
		CsrPem:   string(csrPem),
	})
	if err != nil {
		return false, err
	}

	files := []fileUpdate{
		{path: r.cfg.KeyPath, data: keyPem},
		{path: r.cfg.CertPath, data: []byte(response.CertificatePem)},
	}
	if response.CaPem != "" && r.cfg.CAPath != "" {
		files = append(files, fileUpdate{path: r.cfg.CAPath, data: []byte(response.CaPem)})
	}
	if err := writeFilesAtomic(files); err != nil {
		return false, err
	}

	log.Printf("证书续期完成，将于 %s 过期", time.Unix(response.ExpiresAtUnix, 0).Format(time.RFC3339))
	return true, nil
}

type fileUpdate struct {
	path string
	data []byte
}

// writeFilesAtomic 先完整写入所有临时文件，再依次原子替换，缩小证书/私钥不匹配窗口。
func writeFilesAtomic(files []fileUpdate) error {
	type prepared struct {
		temp string
		path string
	}

	ready := make([]prepared, 0, len(files))
	cleanup := func() {
		for _, item := range ready {
			_ = os.Remove(item.temp)
		}
	}

	for _, file := range files {
		dir := filepath.Dir(file.path)
		if err := os.MkdirAll(dir, 0o700); err != nil {
			cleanup()
			return err
		}
		temp, err := os.CreateTemp(dir, ".renew-*")
		if err != nil {
			cleanup()
			return err
		}
		name := temp.Name()
		ready = append(ready, prepared{temp: name, path: file.path})
		if err := temp.Chmod(0o600); err != nil {
			_ = temp.Close()
			cleanup()
			return err
		}
		if _, err := temp.Write(file.data); err != nil {
			_ = temp.Close()
			cleanup()
			return err
		}
		if err := temp.Close(); err != nil {
			cleanup()
			return err
		}
	}

	for index, item := range ready {
		if err := os.Rename(item.temp, item.path); err != nil {
			for _, rest := range ready[index:] {
				_ = os.Remove(rest.temp)
			}
			return err
		}
	}

	return nil
}
