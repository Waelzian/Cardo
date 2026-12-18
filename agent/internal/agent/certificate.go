package agent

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

// renewalLoop 在证书剩余寿命低于 1/3 时调用面板续期；失败按指数退避重试。
func (r *Runner) renewalLoop(ctx context.Context) {
	backoff := renewalMinBackoff

	for {
		renewed, err := r.maybeRenew(ctx)
		if err != nil {
			log.Printf("证书续期失败: %v", err)
			r.setLastFailureCode("certificate.renew_failed", err)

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
			log.Printf("证书续期完成。")
		}

		select {
		case <-ctx.Done():
			return
		case <-time.After(renewalCheckInterval):
		}
	}
}

func (r *Runner) maybeRenew(ctx context.Context) (bool, error) {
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

	lifetime := certificate.NotAfter.Sub(certificate.NotBefore)
	if lifetime <= 0 {
		lifetime = 30 * 24 * time.Hour
	}
	if time.Until(certificate.NotAfter) > lifetime/3 {
		return false, nil
	}

	key, err := ecdsa.GenerateKey(elliptic.P256(), rand.Reader)
	if err != nil {
		return false, err
	}

	request := &x509.CertificateRequest{Subject: pkix.Name{CommonName: r.cfg.Name}}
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

	requestCtx, cancel := context.WithTimeout(ctx, 30*time.Second)
	defer cancel()

	certificatePem, err := r.renewCertificate(requestCtx, string(csrPem))
	if err != nil {
		return false, err
	}

	if _, err := tls.X509KeyPair([]byte(certificatePem), keyPem); err != nil {
		return false, fmt.Errorf("续期证书与私钥不匹配: %w", err)
	}

	if err := replacePairAtomically(
		r.cfg.KeyPath,
		keyPem,
		r.cfg.CertPath,
		[]byte(certificatePem),
	); err != nil {
		return false, err
	}
	if err := r.client.ReloadCertificate([]byte(certificatePem), keyPem); err != nil {
		return false, err
	}

	return true, nil
}

func (r *Runner) renewCertificate(ctx context.Context, csrPem string) (string, error) {
	creds, err := gatewayCredentials(r.cfg)
	if err != nil {
		return "", err
	}
	target, err := gatewayTarget(r.cfg.PanelURL)
	if err != nil {
		return "", err
	}
	conn, err := grpc.NewClient(target, grpc.WithTransportCredentials(creds))
	if err != nil {
		return "", err
	}
	defer conn.Close()

	client := agentv1.NewAgentControlClient(conn)
	response, err := client.RenewCertificate(ctx, &agentv1.RenewCertificateRequest{
		AgentId: r.cfg.AgentID,
		CsrPem:  csrPem,
	})
	if err != nil {
		return "", classifySessionError(err)
	}
	return response.CertificatePem, nil
}

// replacePairAtomically 先写入临时文件，再替换目标文件；任一步 Rename 失败时恢复已替换文件。
func replacePairAtomically(keyPath string, keyData []byte, certPath string, certData []byte) error {
	type update struct {
		path string
		data []byte
		temp string
		old  []byte
		had  bool
	}
	updates := []update{
		{path: keyPath, data: keyData},
		{path: certPath, data: certData},
	}

	cleanup := func() {
		for _, item := range updates {
			if item.temp != "" {
				_ = os.Remove(item.temp)
			}
		}
	}
	defer cleanup()

	for index := range updates {
		dir := filepath.Dir(updates[index].path)
		if err := os.MkdirAll(dir, 0o700); err != nil {
			return err
		}
		if old, err := os.ReadFile(updates[index].path); err == nil {
			updates[index].old = old
			updates[index].had = true
		}
		temp, err := os.CreateTemp(dir, ".renew-*")
		if err != nil {
			return err
		}
		name := temp.Name()
		updates[index].temp = name
		if err := temp.Chmod(0o600); err != nil {
			_ = temp.Close()
			return err
		}
		if _, err := temp.Write(updates[index].data); err != nil {
			_ = temp.Close()
			return err
		}
		if err := temp.Close(); err != nil {
			return err
		}
	}

	for index := range updates {
		if err := os.Rename(updates[index].temp, updates[index].path); err != nil {
			for rollback := index - 1; rollback >= 0; rollback-- {
				restoreErr := restoreFile(updates[rollback].path, updates[rollback].old, updates[rollback].had)
				if restoreErr != nil {
					log.Printf("回滚证书文件 %s 失败: %v", updates[rollback].path, restoreErr)
				}
			}
			return err
		}
		updates[index].temp = ""
	}

	return nil
}

func restoreFile(path string, old []byte, had bool) error {
	if !had {
		return os.Remove(path)
	}
	return writeFileAtomic(path, old)
}

func writeFileAtomic(path string, data []byte) error {
	dir := filepath.Dir(path)
	temp, err := os.CreateTemp(dir, filepath.Base(path)+".*")
	if err != nil {
		return err
	}
	name := temp.Name()
	defer os.Remove(name)

	if err := temp.Chmod(0o600); err != nil {
		_ = temp.Close()
		return err
	}
	if _, err := temp.Write(data); err != nil {
		_ = temp.Close()
		return err
	}
	if err := temp.Close(); err != nil {
		return err
	}
	return os.Rename(name, path)
}
