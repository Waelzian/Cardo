package main

import (
	"context"
	"crypto/ecdsa"
	"crypto/elliptic"
	"crypto/rand"
	"crypto/x509"
	"crypto/x509/pkix"
	"encoding/json"
	"encoding/pem"
	"flag"
	"fmt"
	"io"
	"net/http"
	_ "net/http/pprof"
	"os"
	"os/signal"
	"path/filepath"
	"runtime"
	"strings"
	"syscall"

	"cardo-agent/internal/agent"
	"cardo-agent/internal/api"
	"cardo-agent/internal/client"
	"cardo-agent/internal/config"
	agentruntime "cardo-agent/internal/runtime"
	"cardo-agent/internal/runtime/containercli"
	"cardo-agent/internal/serveragent"
)

func main() {
	if len(os.Args) < 2 {
		usage()
		os.Exit(2)
	}

	switch os.Args[1] {
	case "enroll":
		if err := enroll(os.Args[2:]); err != nil {
			fmt.Fprintln(os.Stderr, "入网失败:", err)
			os.Exit(1)
		}
	case "run":
		if err := run(os.Args[2:]); err != nil {
			fmt.Fprintln(os.Stderr, "代理退出:", err)
			os.Exit(1)
		}
	case "update-apply":
		if err := serveragent.ApplyUpdate(os.Args[2:]); err != nil {
			fmt.Fprintln(os.Stderr, "更新失败:", err)
			os.Exit(1)
		}
	case "update-watch":
		if err := serveragent.WatchUpdate(os.Args[2:]); err != nil {
			fmt.Fprintln(os.Stderr, "更新观察失败:", err)
			os.Exit(1)
		}
	case "app-shim":
		if err := runAppShim(os.Args[2:]); err != nil {
			fmt.Fprintln(os.Stderr, "应用服务宿主退出:", err)
			os.Exit(1)
		}
	case "doctor":
		if err := doctor(os.Args[2:]); err != nil {
			fmt.Fprintln(os.Stderr, "诊断失败:", err)
			os.Exit(1)
		}
	case "version":
		fmt.Println(agent.Version)
	default:
		usage()
		os.Exit(2)
	}
}

func usage() {
	fmt.Println("cardo-agent enroll|run|doctor|version")
	fmt.Println("  enroll --role gateway|server --panel <url> [--token <token>|--token-stdin] [--name <name>]")
	fmt.Println("  网关角色可加 --runtime container.podman|container.docker、--instance <id>、--stream-port-range 9300-9399。")
	fmt.Println("  也可用环境变量 CARDO_ENROLL_TOKEN 提供 token，避免出现在进程列表与 shell 历史中。")
	fmt.Println("  doctor [--config <agent.json>] [--runtime <kind>] 打印运行时、路径、端口与证书状态。")
	fmt.Println("  app-shim 为 Windows 原生程序服务宿主，由 cardo-agent 自动注册，无需手工调用。")
}

func enroll(args []string) error {
	flags := flag.NewFlagSet("enroll", flag.ExitOnError)
	panel := flags.String("panel", "", "面板代理地址，例如 https://127.0.0.1:5443")
	token := flags.String("token", os.Getenv("CARDO_ENROLL_TOKEN"), "一次性入网 token（也可用 CARDO_ENROLL_TOKEN）")
	tokenStdin := flags.Bool("token-stdin", false, "从标准输入读取一次性入网 token")
	name := flags.String("name", "", "代理名称")
	role := flags.String("role", config.RoleGateway, "代理角色：gateway 或 server")
	fingerprint := flags.String("server-cert-sha256", "", "面板代理证书 SHA-256 指纹")
	dataDir := flags.String("data-dir", "", "数据目录")
	container := flags.String("container", "cardo-apisix", "APISIX 容器名")
	podmanPath := flags.String("podman", "", "podman 可执行文件路径（兼容旧参数）")
	binary := flags.String("binary", "", "容器运行时可执行文件路径")
	runtimeKind := flags.String("runtime", "", "运行时：container.podman / container.docker；留空自动探测")
	instance := flags.String("instance", "", "预先绑定的网关实例 ID")
	portRange := flags.String("stream-port-range", "", "四层端口段，例如 9300-9399")
	_ = flags.Parse(args)

	if *tokenStdin {
		payload, err := io.ReadAll(os.Stdin)
		if err != nil {
			return fmt.Errorf("读取标准输入失败: %w", err)
		}
		*token = strings.TrimSpace(string(payload))
	}

	if *panel == "" || *token == "" {
		return fmt.Errorf("--panel 与 token（--token / --token-stdin / CARDO_ENROLL_TOKEN）必填")
	}
	if *role != config.RoleGateway && *role != config.RoleServer {
		return fmt.Errorf("--role 只能是 gateway 或 server")
	}
	if *role == config.RoleGateway && *name == "" {
		return fmt.Errorf("网关代理 --name 必填")
	}

	dir, err := resolveDataDir(*dataDir)
	if err != nil {
		return err
	}
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return err
	}

	key, err := ecdsa.GenerateKey(elliptic.P256(), rand.Reader)
	if err != nil {
		return err
	}

	csr := &x509.CertificateRequest{
		Subject: pkix.Name{CommonName: *name},
	}
	der, err := x509.CreateCertificateRequest(rand.Reader, csr, key)
	if err != nil {
		return err
	}
	csrPem := pem.EncodeToMemory(&pem.Block{Type: "CERTIFICATE REQUEST", Bytes: der})
	keyDer, err := x509.MarshalPKCS8PrivateKey(key)
	if err != nil {
		return err
	}
	keyPem := pem.EncodeToMemory(&pem.Block{Type: "PRIVATE KEY", Bytes: keyDer})

	httpClient, err := client.New(*panel, *fingerprint, "", "")
	if err != nil {
		return err
	}

	var (
		runtimeExecutor *containercli.Executor
		runtimeManifest *agentruntime.Manifest
		runtimeRaw      json.RawMessage
		rangeStart      int
		rangeEnd        int
	)

	if *role == config.RoleGateway {
		rangeStart, rangeEnd, err = parsePortRange(*portRange)
		if err != nil {
			return err
		}

		runtimeExecutor, runtimeManifest, err = containercli.Detect(containercli.Options{
			Kind:                 *runtimeKind,
			Binary:               firstNonEmpty(*binary, *podmanPath),
			Container:            *container,
			ApisixHome:           "/usr/local/apisix",
			ConfigPath:           "/usr/local/apisix/conf/config.yaml",
			PluginsRoot:          "/usr/local/apisix/cardo/plugins",
			StreamPortRangeStart: rangeStart,
			StreamPortRangeEnd:   rangeEnd,
			DataDir:              dir,
			AgentVersion:         agent.Version,
		})
		if err != nil {
			return fmt.Errorf("运行时预检失败: %w", err)
		}

		runtimeRaw, err = json.Marshal(runtimeManifest)
		if err != nil {
			return err
		}

		fmt.Printf(
			"运行时预检通过：%s（容器 %s，已发布端口 %d 个）\n",
			runtimeExecutor.Kind(),
			*container,
			len(runtimeManifest.Observed.PortMappings))
	}

	certPath := filepath.Join(dir, "client.pem")
	keyPath := filepath.Join(dir, "client-key.pem")

	if *role == config.RoleServer {
		var response api.ServerEnrollResponse
		if err := httpClient.PostJSON(
			context.Background(),
			"/server-agent/v1/enroll",
			api.ServerEnrollRequest{
				Token:        *token,
				Name:         *name,
				AgentVersion: agent.Version,
				OS:           runtime.GOOS,
				Arch:         runtime.GOARCH,
				CsrPem:       string(csrPem),
			},
			&response); err != nil {
			return err
		}

		caPath := filepath.Join(dir, "ca.pem")
		if err := os.WriteFile(keyPath, keyPem, 0o600); err != nil {
			return err
		}
		if err := os.WriteFile(certPath, []byte(response.CertificatePem), 0o600); err != nil {
			return err
		}
		if err := os.WriteFile(caPath, []byte(response.CaPem), 0o600); err != nil {
			return err
		}

		cfg := &config.Config{
			PanelURL:         *panel,
			Role:             config.RoleServer,
			ServerID:         response.ServerID,
			Name:             *name,
			CertPath:         certPath,
			KeyPath:          keyPath,
			CAPath:           caPath,
			ServerCertSHA256: *fingerprint,
		}

		if err := cfg.Save(config.Path(dir)); err != nil {
			return err
		}

		fmt.Printf("入网成功：serverId=%s\n数据目录：%s\n", cfg.ServerID, dir)
		return nil
	}

	var response api.EnrollResponse
	if err := httpClient.PostJSON(context.Background(), "/agent/v1/enroll", api.EnrollRequest{
		Token:           *token,
		Name:            *name,
		AgentVersion:    agent.Version,
		OS:              runtime.GOOS,
		Arch:            runtime.GOARCH,
		CsrPem:          string(csrPem),
		InstanceID:      *instance,
		RuntimeKind:     runtimeExecutor.Kind(),
		RuntimeManifest: runtimeRaw,
	}, &response); err != nil {
		return err
	}

	if response.StreamPortRangeStart > 0 {
		rangeStart = response.StreamPortRangeStart
		rangeEnd = response.StreamPortRangeEnd
	}

	if err := os.WriteFile(keyPath, keyPem, 0o600); err != nil {
		return err
	}
	if err := os.WriteFile(certPath, []byte(response.CertificatePem), 0o600); err != nil {
		return err
	}

	cfg := &config.Config{
		PanelURL:         *panel,
		Role:             config.RoleGateway,
		AgentID:          response.AgentID,
		DeploymentID:     response.DeploymentID,
		InstanceID:       firstNonEmpty(response.InstanceID, *instance),
		Name:             *name,
		CertPath:         certPath,
		KeyPath:          keyPath,
		ServerCertSHA256: *fingerprint,
		HeartbeatSeconds: response.HeartbeatSeconds,
		Executor: config.Executor{
			Kind:                 runtimeExecutor.Kind(),
			PodmanPath:           *podmanPath,
			Binary:               *binary,
			Container:            *container,
			ApisixHome:           "/usr/local/apisix",
			ConfigPath:           "/usr/local/apisix/conf/config.yaml",
			PluginsRoot:          "/usr/local/apisix/cardo/plugins",
			StreamPortRangeStart: rangeStart,
			StreamPortRangeEnd:   rangeEnd,
		},
	}

	if cfg.HeartbeatSeconds <= 0 {
		cfg.HeartbeatSeconds = 15
	}

	if err := cfg.Save(config.Path(dir)); err != nil {
		return err
	}

	fmt.Printf(
		"入网成功：agentId=%s deploymentId=%s instanceId=%s\n数据目录：%s\n",
		cfg.AgentID,
		cfg.DeploymentID,
		cfg.InstanceID,
		dir)
	return nil
}

func run(args []string) error {
	// Windows 服务由 SCM 启动时没有控制台信号，交给服务处理器管理生命周期。
	if handled, err := maybeRunService(args); handled {
		return err
	}

	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer stop()

	return runWithContext(ctx, args)
}

func runWithContext(ctx context.Context, args []string) error {
	flags := flag.NewFlagSet("run", flag.ExitOnError)
	dataDir := flags.String("data-dir", "", "数据目录")
	configFile := flags.String("config", "", "配置文件路径")
	autoEnroll := flags.Bool("auto-enroll", false, "未入网时按环境变量自动入网")
	_ = flags.Parse(args)

	dir, err := resolveDataDir(*dataDir)
	if err != nil {
		return err
	}
	path := *configFile
	if path == "" {
		path = config.Path(dir)
	}

	if err := maybeAutoEnroll(dir, path, *autoEnroll); err != nil {
		return fmt.Errorf("自动入网失败: %w", err)
	}

	cfg, err := config.Load(path)
	if err != nil {
		return err
	}

	// 仅在显式设置地址时开启 pprof，生产默认关闭。
	if addr := os.Getenv("CARDO_PPROF_ADDR"); addr != "" {
		go func() {
			if err := http.ListenAndServe(addr, nil); err != nil {
				fmt.Fprintf(os.Stderr, "pprof 监听失败: %v\n", err)
			}
		}()
	}

	if cfg.IsServer() {
		if err := serveragent.SetAllowedRoots(cfg.FilesRoots); err != nil {
			return err
		}

		return serveragent.New(cfg, dir).Run(ctx)
	}

	httpClient, err := client.New(cfg.PanelURL, cfg.ServerCertSHA256, cfg.CertPath, cfg.KeyPath)
	if err != nil {
		return err
	}
	instanceRuntime, err := executorRuntime(cfg, dir)
	if err != nil {
		return err
	}

	return agent.New(cfg, httpClient, instanceRuntime, dir).Run(ctx)
}

func resolveDataDir(value string) (string, error) {
	if value != "" {
		return value, nil
	}
	return config.DefaultDir()
}
