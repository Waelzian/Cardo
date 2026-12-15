package main

import (
	"context"
	"crypto/x509"
	"encoding/json"
	"encoding/pem"
	"flag"
	"fmt"
	"os"
	"strings"
	"time"

	"cardo-agent/internal/agent"
	"cardo-agent/internal/client"
	"cardo-agent/internal/config"
	agentruntime "cardo-agent/internal/runtime"
	"cardo-agent/internal/runtime/containercli"
)

type doctorReport struct {
	ConfigPath    string                 `json:"configPath"`
	DataDir       string                 `json:"dataDir"`
	Certificate   string                 `json:"certificate,omitempty"`
	CertExpiresAt string                 `json:"certExpiresAt,omitempty"`
	PanelURL      string                 `json:"panelUrl,omitempty"`
	PanelStatus   string                 `json:"panelStatus,omitempty"`
	Protocol      string                 `json:"protocol,omitempty"`
	Manifest      *agentruntime.Manifest `json:"manifest,omitempty"`
	Error         string                 `json:"error,omitempty"`
}

func doctor(args []string) error {
	flags := flag.NewFlagSet("doctor", flag.ExitOnError)
	configFile := flags.String("config", "", "配置文件路径")
	dataDir := flags.String("data-dir", "", "数据目录")
	runtimeKind := flags.String("runtime", "", "运行时：container.podman / container.docker；留空自动探测")
	binary := flags.String("binary", "", "容器运行时可执行文件路径")
	container := flags.String("container", "cardo-apisix", "APISIX 容器名")
	portRange := flags.String("stream-port-range", "", "四层端口段，例如 9300-9399")
	panel := flags.String("panel", "", "面板代理地址，例如 https://127.0.0.1:5443")
	fingerprint := flags.String("server-cert-sha256", "", "面板代理证书 SHA-256 指纹")
	asJSON := flags.Bool("json", false, "以 JSON 输出能力清单")
	_ = flags.Parse(args)

	dir, err := resolveDataDir(*dataDir)
	if err != nil {
		return err
	}

	path := *configFile
	if path == "" {
		path = config.Path(dir)
	}

	report := doctorReport{ConfigPath: path, DataDir: dir, Protocol: config.ProtocolGRPC}
	options := containercli.Options{
		Kind:         *runtimeKind,
		Binary:       *binary,
		Container:    *container,
		ApisixHome:   "/usr/local/apisix",
		ConfigPath:   "/usr/local/apisix/conf/config.yaml",
		PluginsRoot:  "/usr/local/apisix/cardo/plugins",
		DataDir:      dir,
		AgentVersion: agent.Version,
	}
	rangeStart, rangeEnd, err := parsePortRange(*portRange)
	if err != nil {
		return err
	}
	options.StreamPortRangeStart = rangeStart
	options.StreamPortRangeEnd = rangeEnd

	if cfg, loadErr := config.Load(path); loadErr == nil {
		options = executorOptions(cfg, dir)
		report.Protocol = cfg.Protocol
		if strings.TrimSpace(*runtimeKind) != "" {
			options.Kind = *runtimeKind
		}
		if strings.TrimSpace(*container) != "" && *container != "cardo-apisix" {
			options.Container = *container
		}
		if *panel == "" {
			*panel = cfg.PanelURL
		}
		if *fingerprint == "" {
			*fingerprint = cfg.ServerCertSHA256
		}
		if rangeStart == 0 && cfg.Executor.StreamPortRangeStart > 0 {
			options.StreamPortRangeStart = cfg.Executor.StreamPortRangeStart
			options.StreamPortRangeEnd = cfg.Executor.StreamPortRangeEnd
		}
		if info, certErr := certificateInfo(cfg.CertPath); certErr == nil {
			report.Certificate = cfg.CertPath
			report.CertExpiresAt = info
		}
	}

	selected, manifest, detectErr := containercli.Detect(options)
	if detectErr != nil {
		report.Error = detectErr.Error()
	} else {
		report.Manifest = manifest
	}

	if *panel != "" {
		report.PanelURL = *panel
		report.PanelStatus = pingPanel(*panel, *fingerprint, path)
	}

	if *asJSON {
		data, _ := json.MarshalIndent(report, "", "  ")
		fmt.Println(string(data))
	} else {
		printDoctorReport(report, selected)
	}

	if detectErr != nil {
		return detectErr
	}
	return nil
}

func certificateInfo(path string) (string, error) {
	payload, err := os.ReadFile(path)
	if err != nil {
		return "", err
	}

	block, _ := pem.Decode(payload)
	if block == nil {
		return "", fmt.Errorf("证书 PEM 无效")
	}

	certificate, err := x509.ParseCertificate(block.Bytes)
	if err != nil {
		return "", err
	}
	return certificate.NotAfter.Format(time.RFC3339), nil
}

func pingPanel(panel, fingerprint, configPath string) string {
	certPath := ""
	keyPath := ""
	if cfg, err := config.Load(configPath); err == nil {
		certPath = cfg.CertPath
		keyPath = cfg.KeyPath
	}

	httpClient, err := client.New(panel, fingerprint, certPath, keyPath)
	if err != nil {
		return err.Error()
	}

	body, err := httpClient.GetBytes(context.Background(), "/health")
	if err != nil {
		return err.Error()
	}

	trimmed := strings.TrimSpace(string(body))
	if len(trimmed) > 200 {
		trimmed = trimmed[:200]
	}
	return trimmed
}

func printDoctorReport(report doctorReport, selected *containercli.Executor) {
	fmt.Println("Cardo 网关代理诊断")
	fmt.Printf("  配置: %s\n", report.ConfigPath)
	fmt.Printf("  数据目录: %s\n", report.DataDir)
	if report.Certificate != "" {
		fmt.Printf("  证书: %s（到期 %s）\n", report.Certificate, report.CertExpiresAt)
	}
	if report.PanelURL != "" {
		fmt.Printf("  面板: %s -> %s\n", report.PanelURL, report.PanelStatus)
	}

	if report.Manifest == nil {
		fmt.Printf("  运行时: 不可用（%s）\n", report.Error)
		return
	}

	fmt.Println("  运行时:")
	for _, item := range report.Manifest.Runtimes {
		reason := "-"
		if item.ReasonCode != nil {
			reason = *item.ReasonCode
		}
		fmt.Printf(
			"    %-18s available=%t running=%t reason=%s image=%s\n",
			item.Kind,
			item.Available,
			item.Resource.Running,
			reason,
			item.Resource.Image)
		fmt.Printf(
			"      paths: config=%s plugins=%s\n",
			item.Paths.Config,
			item.Paths.Plugins)
		fmt.Printf(
			"      writable: config=%t plugins=%t\n",
			item.Writable.Config,
			item.Writable.Plugins)
		fmt.Printf("      operations: %s\n", strings.Join(item.Operations, ", "))
		if len(item.Limits.StreamListenerRange) == 2 {
			fmt.Printf(
				"      streamRange: %d-%d\n",
				item.Limits.StreamListenerRange[0],
				item.Limits.StreamListenerRange[1])
		}
	}

	if selected == nil {
		fmt.Printf("  结论: 未找到可管理运行时（%s）\n", report.Error)
		return
	}

	fmt.Printf(
		"  APISIX: %s，已发布端口 %d 个，四层监听 %d 个\n",
		report.Manifest.Apisix.Version,
		len(report.Manifest.Observed.PortMappings),
		len(report.Manifest.Observed.Listeners.TCP)+len(report.Manifest.Observed.Listeners.UDP))
	fmt.Printf("  结论: %s 可用\n", selected.Kind())
}
