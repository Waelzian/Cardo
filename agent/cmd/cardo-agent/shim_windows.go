//go:build windows

package main

import (
	"context"
	"flag"
	"fmt"
	"log"
	"os"
	"os/exec"
	"os/signal"
	"path/filepath"
	"strconv"
	"strings"
	"sync"
	"syscall"
	"time"

	"golang.org/x/sys/windows/svc"
)

type shimConfig struct {
	Name         string
	LogDir       string
	WorkDir      string
	EnvFile      string
	Restart      string
	RestartDelay time.Duration
	LogMaxBytes  int64
	LogMaxFiles  int
	Exe          string
	Args         []string
}

func runAppShim(args []string) error {
	config, err := parseShimArgs(args)
	if err != nil {
		return err
	}

	isService, err := svc.IsWindowsService()
	if err != nil {
		return err
	}

	if !isService {
		ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
		defer stop()
		return config.supervise(ctx)
	}

	return svc.Run(config.Name, &appShimService{config: config})
}

func parseShimArgs(args []string) (shimConfig, error) {
	flags := flag.NewFlagSet("app-shim", flag.ContinueOnError)
	name := flags.String("name", "", "Windows 服务名")
	logDir := flags.String("log-dir", "", "日志目录")
	workDir := flags.String("workdir", "", "工作目录")
	envFile := flags.String("env-file", "", "环境文件")
	restart := flags.String("restart", "always", "重启策略：always / on-failure / never")
	restartDelay := flags.Int("restart-delay", 5, "重启间隔（秒）")
	logMaxMB := flags.Int("log-max-mb", 50, "单日志文件大小上限（MB）")
	logMaxFiles := flags.Int("log-max-files", 3, "日志轮转保留份数")

	if err := flags.Parse(args); err != nil {
		return shimConfig{}, err
	}

	rest := flags.Args()
	if len(rest) == 0 {
		return shimConfig{}, fmt.Errorf("缺少要托管的可执行文件")
	}

	delay := time.Duration(*restartDelay) * time.Second
	if delay <= 0 {
		delay = 5 * time.Second
	}
	maxMB := *logMaxMB
	if maxMB <= 0 {
		maxMB = 50
	}
	maxFiles := *logMaxFiles
	if maxFiles <= 0 {
		maxFiles = 3
	}

	config := shimConfig{
		Name:         *name,
		LogDir:       *logDir,
		WorkDir:      *workDir,
		EnvFile:      *envFile,
		Restart:      *restart,
		RestartDelay: delay,
		LogMaxBytes:  int64(maxMB) << 20,
		LogMaxFiles:  maxFiles,
		Exe:          rest[0],
		Args:         rest[1:],
	}

	if config.Name == "" || config.LogDir == "" {
		return shimConfig{}, fmt.Errorf("--name 与 --log-dir 必填")
	}

	return config, nil
}

type appShimService struct {
	config shimConfig
}

func (s *appShimService) Execute(
	_ []string,
	requests <-chan svc.ChangeRequest,
	status chan<- svc.Status,
) (bool, uint32) {
	status <- svc.Status{State: svc.StartPending}

	ctx, cancel := context.WithCancel(context.Background())
	done := make(chan error, 1)
	go func() { done <- s.config.supervise(ctx) }()

	status <- svc.Status{State: svc.Running, Accepts: svc.AcceptStop | svc.AcceptShutdown}

	for {
		select {
		case err := <-done:
			cancel()
			if err != nil {
				log.Printf("应用退出: %v", err)
				return false, 1
			}
			return false, 0

		case request := <-requests:
			switch request.Cmd {
			case svc.Stop, svc.Shutdown:
				status <- svc.Status{State: svc.StopPending}
				cancel()
				<-done
				return false, 0
			}
		}
	}
}

// supervise 拉起目标进程、按策略重启，并把输出写入轮转日志。
func (c shimConfig) supervise(ctx context.Context) error {
	if err := os.MkdirAll(c.LogDir, 0o755); err != nil {
		return fmt.Errorf("创建日志目录失败: %w", err)
	}

	writer, err := newRotatingWriter(
		filepath.Join(c.LogDir, c.Name+".log"),
		c.LogMaxBytes,
		c.LogMaxFiles)
	if err != nil {
		return err
	}
	defer writer.Close()

	logger := log.New(writer, "", log.LstdFlags)
	env := append(os.Environ(), readEnvFile(c.EnvFile)...)

	for {
		if ctx.Err() != nil {
			return nil
		}

		command := exec.Command(c.Exe, c.Args...)
		command.Dir = c.WorkDir
		command.Env = env
		command.Stdout = writer
		command.Stderr = writer

		if err := command.Start(); err != nil {
			logger.Printf("启动 %s 失败: %v", c.Exe, err)
			if !waitRetry(ctx, c.RestartDelay) {
				return nil
			}
			continue
		}

		logger.Printf("应用已启动：pid=%d exe=%s", command.Process.Pid, c.Exe)

		waitDone := make(chan error, 1)
		go func() { waitDone <- command.Wait() }()

		select {
		case <-ctx.Done():
			killProcessTree(command)
			<-waitDone
			logger.Printf("应用已停止")
			return nil
		case err := <-waitDone:
			if ctx.Err() != nil {
				return nil
			}

			if c.Restart == "never" {
				logger.Printf("应用退出：%v", err)
				return nil
			}

			if c.Restart == "on-failure" && err == nil {
				logger.Printf("应用正常退出，按策略不再重启")
				return nil
			}

			logger.Printf("应用退出：%v，%s 后重启", err, c.RestartDelay)
			if !waitRetry(ctx, c.RestartDelay) {
				return nil
			}
		}
	}
}

func waitRetry(ctx context.Context, delay time.Duration) bool {
	select {
	case <-ctx.Done():
		return false
	case <-time.After(delay):
		return true
	}
}

func killProcessTree(command *exec.Cmd) {
	if command.Process == nil {
		return
	}

	kill := exec.Command("taskkill", "/T", "/F", "/PID", strconv.Itoa(command.Process.Pid))
	_ = kill.Run()
	_ = command.Process.Kill()
}

// readEnvFile 解析 KEY="value" 形式的环境文件，与 agent 写入格式一致。
func readEnvFile(path string) []string {
	if path == "" {
		return nil
	}

	data, err := os.ReadFile(path)
	if err != nil {
		return nil
	}

	values := make([]string, 0, 8)
	for _, line := range strings.Split(string(data), "\n") {
		line = strings.TrimSpace(line)
		if line == "" || strings.HasPrefix(line, "#") {
			continue
		}

		key, value, ok := strings.Cut(line, "=")
		if !ok || key == "" {
			continue
		}

		if len(value) >= 2 && strings.HasPrefix(value, `"`) && strings.HasSuffix(value, `"`) {
			value = value[1 : len(value)-1]
			value = strings.NewReplacer(`\"`, `"`, `\\`, `\`, `\n`, "\n").Replace(value)
		}

		values = append(values, key+"="+value)
	}

	return values
}

// rotatingWriter 在超过大小时将旧日志改名为 .1，避免无限增长。
type rotatingWriter struct {
	mu       sync.Mutex
	path     string
	max      int64
	maxFiles int
	file     *os.File
	size     int64
}

func newRotatingWriter(path string, max int64, maxFiles int) (*rotatingWriter, error) {
	file, err := os.OpenFile(path, os.O_CREATE|os.O_APPEND|os.O_WRONLY, 0o644)
	if err != nil {
		return nil, fmt.Errorf("打开应用日志失败: %w", err)
	}
	if max <= 0 {
		max = 50 << 20
	}
	if maxFiles <= 0 {
		maxFiles = 3
	}

	info, _ := file.Stat()
	var size int64
	if info != nil {
		size = info.Size()
	}

	return &rotatingWriter{
		path:     path,
		max:      max,
		maxFiles: maxFiles,
		file:     file,
		size:     size,
	}, nil
}

func (w *rotatingWriter) Write(payload []byte) (int, error) {
	w.mu.Lock()
	defer w.mu.Unlock()

	if w.size+int64(len(payload)) > w.max {
		w.rotate()
	}

	written, err := w.file.Write(payload)
	w.size += int64(written)
	return written, err
}

func (w *rotatingWriter) rotate() {
	_ = w.file.Close()
	for index := w.maxFiles - 1; index >= 1; index-- {
		_ = os.Rename(
			fmt.Sprintf("%s.%d", w.path, index),
			fmt.Sprintf("%s.%d", w.path, index+1))
	}
	_ = os.Rename(w.path, w.path+".1")
	file, err := os.OpenFile(w.path, os.O_CREATE|os.O_TRUNC|os.O_WRONLY, 0o644)
	if err != nil {
		return
	}

	w.file = file
	w.size = 0
}

func (w *rotatingWriter) Close() error {
	w.mu.Lock()
	defer w.mu.Unlock()
	return w.file.Close()
}
