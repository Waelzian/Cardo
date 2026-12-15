//go:build !windows

package appdeploy

import (
	"context"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"strconv"
	"strings"

	"github.com/coreos/go-systemd/v22/dbus"
)

const systemdUnitDir = "/etc/systemd/system"

// installUnit 写入 systemd unit 并 reload；开机自启由 EnableOnBoot 决定。
func installUnit(ctx context.Context, item processMeta) error {
	unit := item.Unit + ".service"
	path := filepath.Join(systemdUnitDir, unit)

	if err := os.WriteFile(path, []byte(buildUnitFile(item)), 0o644); err != nil {
		return fmt.Errorf("写入 systemd unit 失败: %w", err)
	}

	conn, err := dbus.NewSystemdConnectionContext(ctx)
	if err != nil {
		return fmt.Errorf("连接 systemd 失败: %w", err)
	}
	defer conn.Close()

	if err := conn.ReloadContext(ctx); err != nil {
		return fmt.Errorf("systemd daemon-reload 失败: %w", err)
	}

	if item.EnableOnBoot {
		_, _, _ = conn.EnableUnitFilesContext(ctx, []string{unit}, false, true)
	} else {
		_, _ = conn.DisableUnitFilesContext(ctx, []string{unit}, false)
	}
	return nil
}

func startUnit(ctx context.Context, unit string) error {
	return runUnitJob(ctx, unit, "start")
}

func stopUnit(ctx context.Context, unit string) error {
	err := runUnitJob(ctx, unit, "stop")
	if err != nil && strings.Contains(err.Error(), "not loaded") {
		return nil
	}
	return err
}

func restartUnit(ctx context.Context, unit string) error {
	return runUnitJob(ctx, unit, "restart")
}

func removeUnit(ctx context.Context, unit string) error {
	name := unit + ".service"
	conn, err := dbus.NewSystemdConnectionContext(ctx)
	if err != nil {
		return fmt.Errorf("连接 systemd 失败: %w", err)
	}
	defer conn.Close()

	_, _ = conn.DisableUnitFilesContext(ctx, []string{name}, false)
	if err := os.Remove(filepath.Join(systemdUnitDir, name)); err != nil && !os.IsNotExist(err) {
		return fmt.Errorf("删除 systemd unit 失败: %w", err)
	}

	if err := conn.ReloadContext(ctx); err != nil {
		return fmt.Errorf("systemd daemon-reload 失败: %w", err)
	}

	return nil
}

func runUnitJob(ctx context.Context, unit, action string) error {
	name := unit + ".service"
	conn, err := dbus.NewSystemdConnectionContext(ctx)
	if err != nil {
		return fmt.Errorf("连接 systemd 失败: %w", err)
	}
	defer conn.Close()

	result := make(chan string, 1)
	switch action {
	case "start":
		_, err = conn.StartUnitContext(ctx, name, "replace", result)
	case "restart":
		_, err = conn.RestartUnitContext(ctx, name, "replace", result)
	default:
		_, err = conn.StopUnitContext(ctx, name, "replace", result)
	}
	if err != nil {
		return fmt.Errorf("systemd %s %s 失败: %w", action, name, err)
	}

	select {
	case value := <-result:
		if value != "done" {
			return fmt.Errorf("systemd %s %s 未完成: %s", action, name, value)
		}
		return nil
	case <-ctx.Done():
		return ctx.Err()
	}
}

func unitStatus(ctx context.Context, unit string) (bool, int64, error) {
	conn, err := dbus.NewSystemdConnectionContext(ctx)
	if err != nil {
		return false, 0, fmt.Errorf("连接 systemd 失败: %w", err)
	}
	defer conn.Close()

	properties, err := conn.GetUnitPropertiesContext(ctx, unit+".service")
	if err != nil {
		return false, 0, fmt.Errorf("读取 unit 状态失败: %w", err)
	}

	active, _ := properties["ActiveState"].(string)
	running := active == "active" || active == "activating" || active == "reloading"

	var startedAt int64
	if timestamp, ok := properties["ActiveEnterTimestamp"].(uint64); ok {
		startedAt = int64(timestamp / 1_000_000)
	}

	return running, startedAt, nil
}

// openUnitLogs 优先读取文件日志；journal 模式回落到 journalctl 最后 N 行。
func openUnitLogs(ctx context.Context, item processMeta, tail int) (io.ReadCloser, error) {
	if tail < 1 {
		tail = 200
	}

	if item.LogMode == "file" && item.LogFile != "" {
		return tailFile(ctx, item.LogFile, tail)
	}

	cmd := exec.CommandContext(
		ctx,
		"journalctl",
		"-u", item.Unit+".service",
		"-n", strconv.Itoa(tail),
		"--no-pager",
		"-o", "cat")

	reader, writer := io.Pipe()
	cmd.Stdout = writer
	cmd.Stderr = writer

	if err := cmd.Start(); err != nil {
		_ = writer.Close()
		return nil, fmt.Errorf("读取应用日志失败: %w", err)
	}

	go func() {
		_ = writer.CloseWithError(cmd.Wait())
	}()

	return reader, nil
}

// tailFile 使用 tail 读取文件末尾；不依赖 Go 侧随机读文件。
func tailFile(ctx context.Context, path string, tail int) (io.ReadCloser, error) {
	binary, err := exec.LookPath("tail")
	if err != nil {
		return nil, fmt.Errorf("服务器上没有 tail")
	}

	cmd := exec.CommandContext(ctx, binary, "-n", strconv.Itoa(tail), "--", path)
	reader, writer := io.Pipe()
	cmd.Stdout = writer
	cmd.Stderr = writer

	if err := cmd.Start(); err != nil {
		_ = writer.Close()
		return nil, fmt.Errorf("读取应用日志失败: %w", err)
	}

	go func() {
		_ = writer.CloseWithError(cmd.Wait())
	}()

	return reader, nil
}

func buildUnitFile(item processMeta) string {
	var builder strings.Builder

	builder.WriteString("[Unit]\n")
	fmt.Fprintf(&builder, "Description=Cardo app %s\n", item.Name)
	builder.WriteString("After=network-online.target")
	for _, unit := range item.After {
		builder.WriteString(" ")
		builder.WriteString(unit)
	}
	builder.WriteString("\n")
	builder.WriteString("Wants=network-online.target\n")
	if len(item.Requires) > 0 {
		fmt.Fprintf(&builder, "Requires=%s\n", strings.Join(item.Requires, " "))
	}
	builder.WriteString("\n")

	builder.WriteString("[Service]\n")
	builder.WriteString("Type=simple\n")
	fmt.Fprintf(&builder, "WorkingDirectory=%s\n", quoteUnitValue(item.WorkDir))

	var execStart strings.Builder
	execStart.WriteString(quoteUnitValue(item.Exe))
	for _, arg := range item.Args {
		execStart.WriteString(" ")
		execStart.WriteString(quoteUnitValue(arg))
	}
	fmt.Fprintf(&builder, "ExecStart=%s\n", execStart.String())

	if item.ExecReload != "" {
		fmt.Fprintf(&builder, "ExecReload=%s\n", quoteUnitValue(item.ExecReload))
	}

	switch item.RestartPolicy {
	case "never":
		builder.WriteString("Restart=no\n")
	case "on-failure":
		builder.WriteString("Restart=on-failure\n")
	default:
		builder.WriteString("Restart=always\n")
	}

	fmt.Fprintf(&builder, "RestartSec=%d\n", item.RestartDelaySec)
	builder.WriteString("KillMode=mixed\n")
	if item.KillSignal != "" {
		fmt.Fprintf(&builder, "KillSignal=%s\n", item.KillSignal)
	}
	fmt.Fprintf(&builder, "TimeoutStopSec=%d\n", item.TimeoutStopSec)
	fmt.Fprintf(&builder, "EnvironmentFile=-%s\n", item.EnvFile)

	if item.User != "" {
		fmt.Fprintf(&builder, "User=%s\n", item.User)
	}

	if item.CPUQuota != "" {
		fmt.Fprintf(&builder, "CPUQuota=%s\n", item.CPUQuota)
	}
	if item.MemoryMax != "" {
		fmt.Fprintf(&builder, "MemoryMax=%s\n", item.MemoryMax)
	}
	if item.MemoryHigh != "" {
		fmt.Fprintf(&builder, "MemoryHigh=%s\n", item.MemoryHigh)
	}
	if item.TasksMax != nil {
		fmt.Fprintf(&builder, "TasksMax=%d\n", *item.TasksMax)
	}
	if item.LimitNOFILE != nil {
		fmt.Fprintf(&builder, "LimitNOFILE=%d\n", *item.LimitNOFILE)
	}

	if item.NoNewPrivileges {
		builder.WriteString("NoNewPrivileges=true\n")
	}
	if item.ProtectSystem != "" {
		fmt.Fprintf(&builder, "ProtectSystem=%s\n", item.ProtectSystem)
	}
	if len(item.ReadWritePaths) > 0 {
		quoted := make([]string, 0, len(item.ReadWritePaths))
		for _, path := range item.ReadWritePaths {
			quoted = append(quoted, quoteUnitValue(path))
		}
		fmt.Fprintf(&builder, "ReadWritePaths=%s\n", strings.Join(quoted, " "))
	}

	if item.LogMode == "file" && item.LogFile != "" {
		fmt.Fprintf(&builder, "StandardOutput=append:%s\n", item.LogFile)
		fmt.Fprintf(&builder, "StandardError=append:%s\n", item.LogFile)
	} else {
		builder.WriteString("StandardOutput=journal\n")
		builder.WriteString("StandardError=journal\n")
	}

	builder.WriteString("\n[Install]\n")
	builder.WriteString("WantedBy=multi-user.target\n")
	return builder.String()
}

func quoteUnitValue(value string) string {
	escaped := strings.NewReplacer(
		`\`, `\\`,
		`"`, `\"`,
		`%`, `%%`,
		`$`, `$$`,
	).Replace(value)
	return `"` + escaped + `"`
}
