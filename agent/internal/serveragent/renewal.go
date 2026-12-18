package serveragent

import (
	"context"
	"crypto/ecdsa"
	"crypto/elliptic"
	"crypto/rand"
	"crypto/tls"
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

	if _, err := tls.X509KeyPair([]byte(response.CertificatePem), keyPem); err != nil {
		return false, fmt.Errorf("续期证书与私钥不匹配: %w", err)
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

// writeFilesAtomic 先完整写入所有临时文件，再替换目标；失败时恢复已替换文件。
func writeFilesAtomic(files []fileUpdate) error {
	type prepared struct {
		temp string
		path string
		old  []byte
		had  bool
	}

	ready := make([]prepared, 0, len(files))
	cleanup := func() {
		for _, item := range ready {
			if item.temp != "" {
				_ = os.Remove(item.temp)
			}
		}
	}
	defer cleanup()

	for _, file := range files {
		dir := filepath.Dir(file.path)
		if err := os.MkdirAll(dir, 0o700); err != nil {
			return err
		}
		item := prepared{path: file.path}
		if old, err := os.ReadFile(file.path); err == nil {
			item.old = old
			item.had = true
		}
		temp, err := os.CreateTemp(dir, ".renew-*")
		if err != nil {
			return err
		}
		item.temp = temp.Name()
		ready = append(ready, item)
		if err := temp.Chmod(0o600); err != nil {
			_ = temp.Close()
			return err
		}
		if _, err := temp.Write(file.data); err != nil {
			_ = temp.Close()
			return err
		}
		if err := temp.Close(); err != nil {
			return err
		}
	}

	for index := range ready {
		if err := os.Rename(ready[index].temp, ready[index].path); err != nil {
			for rollback := index - 1; rollback >= 0; rollback-- {
				if ready[rollback].had {
					if restoreErr := writeFileAtomic(ready[rollback].path, ready[rollback].old); restoreErr != nil {
						log.Printf("回滚续期文件 %s 失败: %v", ready[rollback].path, restoreErr)
					}
				} else {
					_ = os.Remove(ready[rollback].path)
				}
			}
			return err
		}
		ready[index].temp = ""
	}

	return nil
}
