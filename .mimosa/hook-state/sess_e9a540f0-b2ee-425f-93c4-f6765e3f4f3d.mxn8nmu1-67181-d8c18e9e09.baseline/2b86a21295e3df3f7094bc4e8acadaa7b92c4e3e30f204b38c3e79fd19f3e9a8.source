package serveragent

import (
	"crypto/sha256"
	"encoding/hex"
	"flag"
	"fmt"
	"io"
	"os"
	"strings"
	"time"
)

// WatchUpdate 是 `cardo-agent update-watch` 的实现：Linux 上 exec 替换成功后由独立进程
// 观察服务是否保持运行；失败则恢复 .bak 并重启旧版本。
func WatchUpdate(args []string) error {
	flags := flag.NewFlagSet("update-watch", flag.ExitOnError)
	target := flags.String("target", "", "目标二进制")
	backup := flags.String("backup", "", "回滚备份")
	service := flags.String("service", "", "服务名")
	expect := flags.String("expect", "", "备份文件 SHA-256（防止误删后续更新的备份）")
	wait := flags.Duration("wait", 30*time.Second, "观察时长")
	_ = flags.Parse(args)

	if *target == "" || *backup == "" {
		return fmt.Errorf("--target 与 --backup 必填")
	}

	time.Sleep(*wait)

	if *service == "" || serviceActive(*service) {
		removeBackupIfCurrent(*backup, *expect)
		return nil
	}

	// 新版本未保持运行：停服务、恢复备份、重启旧版本。
	if *expect != "" {
		actual, err := fileSha256(*backup)
		if err != nil || !strings.EqualFold(actual, *expect) {
			return fmt.Errorf("备份已被后续更新覆盖，跳过回滚")
		}
	}

	_ = stopService(*service)

	if err := replaceWithRetry(*backup, *target, 60*time.Second); err != nil {
		return fmt.Errorf("恢复旧版本失败: %w", err)
	}

	_ = os.Chmod(*target, 0o755)

	if err := startService(*service); err != nil {
		return fmt.Errorf("已恢复旧版本，但重启服务失败: %w", err)
	}

	return fmt.Errorf("新版本在 %s 内未保持运行，已回滚旧版本", *wait)
}

// removeBackupIfCurrent 只清理本次更新的备份；若已被下一次更新覆盖则保留。
func removeBackupIfCurrent(backup, expect string) {
	if expect == "" {
		_ = os.Remove(backup)
		return
	}

	actual, err := fileSha256(backup)
	if err == nil && strings.EqualFold(actual, expect) {
		_ = os.Remove(backup)
	}
}

func fileSha256(path string) (string, error) {
	file, err := os.Open(path)
	if err != nil {
		return "", err
	}
	defer file.Close()

	hasher := sha256.New()
	if _, err := io.Copy(hasher, file); err != nil {
		return "", err
	}

	return hex.EncodeToString(hasher.Sum(nil)), nil
}
