package serveragent

import (
	"flag"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"time"
)

// ApplyUpdate 是 `cardo-agent update-apply` 的实现：等待旧进程退出，替换二进制并重启服务。
// 任何一步失败都必须把旧版本拉起来，避免节点失去 Agent。
func ApplyUpdate(args []string) error {
	flags := flag.NewFlagSet("update-apply", flag.ExitOnError)
	target := flags.String("target", "", "目标二进制")
	source := flags.String("source", "", "新二进制")
	pid := flags.Int("pid", 0, "父进程 PID")
	service := flags.String("service", "", "服务名")
	dataDir := flags.String("data-dir", "", "数据目录")
	_ = flags.Parse(args)

	if *target == "" || *source == "" {
		return fmt.Errorf("--target 与 --source 必填")
	}

	waitForExit(*pid, 20*time.Second)

	backup := *target + ".bak"
	if err := copyFile(*target, backup); err != nil {
		_ = startService(*service)
		return fmt.Errorf("备份旧版本失败，已重启旧版本: %w", err)
	}

	if err := replaceWithRetry(*source, *target, 60*time.Second); err != nil {
		// 替换失败时 target 仍是旧二进制：直接重启旧版本。
		_ = startService(*service)
		return fmt.Errorf("替换二进制失败，已重启旧版本: %w", err)
	}

	_ = os.Chmod(*target, 0o755)
	_ = os.Remove(*source)

	started := *service != "" && startService(*service) == nil
	if started && verifyServiceRunning(*service, 15*time.Second) == nil {
		_ = os.Remove(backup)
		return nil
	}

	// 启动失败或服务未保持运行：先停服务再恢复备份，否则运行中的新二进制会锁住目标文件。
	if *service != "" {
		_ = stopService(*service)
	}

	restoreErr := replaceWithRetry(backup, *target, 60*time.Second)
	if restoreErr != nil {
		restoreErr = copyFile(backup, *target)
	}
	_ = os.Chmod(*target, 0o755)

	if *service != "" {
		_ = startService(*service)
	} else {
		_ = startFallback(*target, *dataDir)
	}

	if restoreErr != nil {
		return fmt.Errorf("新版本启动失败，回滚旧版本也失败: %w", restoreErr)
	}
	return fmt.Errorf("新版本启动失败，已回滚旧版本")
}

func replaceWithRetry(source, target string, timeout time.Duration) error {
	deadline := time.Now().Add(timeout)
	var last error

	for time.Now().Before(deadline) {
		if err := os.Rename(source, target); err == nil {
			return nil
		} else {
			last = err
		}

		// Windows 上旧进程退出后句柄释放有延迟；复制覆盖比重命名更可靠。
		if err := copyFile(source, target); err == nil {
			return nil
		} else {
			last = err
		}

		time.Sleep(500 * time.Millisecond)
	}

	return last
}

func copyFile(source, target string) error {
	input, err := os.Open(source)
	if err != nil {
		return err
	}
	defer input.Close()

	output, err := os.Create(target)
	if err != nil {
		return err
	}

	if _, err := io.Copy(output, input); err != nil {
		_ = output.Close()
		return err
	}

	return output.Close()
}

func startFallback(target, dataDir string) error {
	args := []string{"run"}
	if dataDir != "" {
		args = append(args, "--data-dir", dataDir)
	}

	command := exec.Command(target, args...)
	command.Dir = filepath.Dir(target)
	return command.Start()
}
