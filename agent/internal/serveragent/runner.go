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
	"encoding/hex"
	"encoding/pem"
	"fmt"
	"log"
	"net/url"
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"time"

	"cardo-agent/internal/agent"
	"cardo-agent/internal/config"
	agentv1 "cardo-agent/internal/proto/agentv1"

	"github.com/shirou/gopsutil/v4/cpu"
	"github.com/shirou/gopsutil/v4/disk"
	"github.com/shirou/gopsutil/v4/host"
	"github.com/shirou/gopsutil/v4/load"
	"github.com/shirou/gopsutil/v4/mem"
	gnet "github.com/shirou/gopsutil/v4/net"
	"google.golang.org/grpc"
	"google.golang.org/grpc/credentials"
)

const (
	reportInterval = 10 * time.Second
	renewThreshold = 7 * 24 * time.Hour
	minBackoff     = time.Second
	maxBackoff     = 30 * time.Second
)

type Runner struct {
	cfg     *config.Config
	dataDir string
}

func New(cfg *config.Config, dataDir string) *Runner {
	return &Runner{cfg: cfg, dataDir: dataDir}
}

// Run 保持 gRPC 长连接，断线按 1s→30s 指数退避重连。
func (r *Runner) Run(ctx context.Context) error {
	backoff := minBackoff

	for {
		started := time.Now()
		err := r.session(ctx)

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
	specs := collectSpecs()
	sampler := &sampler{}
	ticker := time.NewTicker(reportInterval)
	defer ticker.Stop()

	for {
		report := buildReport(r.cfg.ServerID, specs, sampler)

		rpcCtx, cancel := context.WithTimeout(ctx, 8*time.Second)
		_, err := client.ReportTelemetry(rpcCtx, report)
		cancel()

		if err != nil {
			return fmt.Errorf("上报遥测失败: %w", err)
		}

		renewed, err := r.maybeRenew(ctx, client)
		if err != nil {
			log.Printf("证书续期失败: %v", err)
		} else if renewed {
			// 新证书已落盘，关闭连接让下一轮用新证书重新握手。
			return nil
		}

		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-ticker.C:
		}
	}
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

func collectSpecs() *agentv1.TelemetryReport {
	report := &agentv1.TelemetryReport{
		AgentVersion:     agent.Version,
		Os:               runtime.GOOS,
		Arch:             runtime.GOARCH,
		Capabilities:     []string{"telemetry", "certificate-renew"},
		HostInstance:     "",
		MemoryTotalBytes: 0,
	}

	if info, err := host.Info(); err == nil {
		report.Kernel = info.KernelVersion
		report.HostInstance = info.HostID
		if report.HostInstance == "" {
			report.HostInstance = info.Hostname
		}
	}

	if cores, err := cpu.Counts(true); err == nil {
		report.CpuCores = int32(cores)
	}

	if memory, err := mem.VirtualMemory(); err == nil {
		report.MemoryTotalBytes = int64(memory.Total)
	}

	return report
}

func buildReport(serverID string, specs *agentv1.TelemetryReport, sampler *sampler) *agentv1.TelemetryReport {
	report := &agentv1.TelemetryReport{
		ServerId:         serverID,
		AgentVersion:     specs.AgentVersion,
		Os:               specs.Os,
		Arch:             specs.Arch,
		Kernel:           specs.Kernel,
		CpuCores:         specs.CpuCores,
		MemoryTotalBytes: specs.MemoryTotalBytes,
		Capabilities:     specs.Capabilities,
		HostInstance:     specs.HostInstance,
	}

	if uptime, err := host.Uptime(); err == nil {
		report.UptimeSeconds = int64(uptime)
	}

	if percent, err := cpu.Percent(0, false); err == nil && len(percent) > 0 {
		report.CpuPercent = percent[0]
	}

	if memory, err := mem.VirtualMemory(); err == nil {
		report.MemoryUsedBytes = int64(memory.Used)
		report.MemoryTotalBytes = int64(memory.Total)
	}

	if average, err := load.Avg(); err == nil {
		report.Load_1M = average.Load1
	}

	report.NetRxBytesSec, report.NetTxBytesSec = sampler.rates()
	report.Disks = collectDisks()
	return report
}

type sampler struct {
	lastRx uint64
	lastTx uint64
	lastAt time.Time
}

func (s *sampler) rates() (float64, float64) {
	counters, err := gnet.IOCounters(false)
	now := time.Now()

	var rx, tx uint64
	if err == nil && len(counters) > 0 {
		rx = counters[0].BytesRecv
		tx = counters[0].BytesSent
	}

	var rxRate, txRate float64
	if !s.lastAt.IsZero() {
		seconds := now.Sub(s.lastAt).Seconds()
		if seconds > 0 {
			if rx >= s.lastRx {
				rxRate = float64(rx-s.lastRx) / seconds
			}
			if tx >= s.lastTx {
				txRate = float64(tx-s.lastTx) / seconds
			}
		}
	}

	s.lastRx, s.lastTx, s.lastAt = rx, tx, now
	return rxRate, txRate
}

func collectDisks() []*agentv1.DiskUsage {
	partitions, err := disk.Partitions(false)
	if err != nil {
		return nil
	}

	usages := make([]*agentv1.DiskUsage, 0, len(partitions))
	for _, partition := range partitions {
		usage, err := disk.Usage(partition.Mountpoint)
		if err != nil {
			continue
		}

		usages = append(usages, &agentv1.DiskUsage{
			Mount:      partition.Mountpoint,
			Device:     partition.Device,
			TotalBytes: int64(usage.Total),
			UsedBytes:  int64(usage.Used),
		})

		if len(usages) >= 16 {
			break
		}
	}

	return usages
}

func grpcTarget(panelURL string) (string, error) {
	parsed, err := url.Parse(panelURL)
	if err != nil || parsed.Host == "" {
		return "", fmt.Errorf("面板地址不合法: %s", panelURL)
	}

	return parsed.Host, nil
}

func writeFileAtomic(path string, data []byte) error {
	dir := filepath.Dir(path)
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return err
	}

	temp, err := os.CreateTemp(dir, ".tmp-*")
	if err != nil {
		return err
	}
	tempName := temp.Name()

	if _, err := temp.Write(data); err != nil {
		temp.Close()
		os.Remove(tempName)
		return err
	}
	if err := temp.Close(); err != nil {
		os.Remove(tempName)
		return err
	}
	if err := os.Chmod(tempName, 0o600); err != nil {
		os.Remove(tempName)
		return err
	}

	return os.Rename(tempName, path)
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
