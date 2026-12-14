//go:build linux

package serveragent

import (
	"context"
	"crypto/rand"
	"encoding/hex"
	"fmt"
	"os"
	"path/filepath"
	"strings"
)

const cronDirectory = "/etc/cron.d"

const cronDisabledPrefix = "#CARDO-DISABLED# "

// listCronEntries 只读取 cardo-<id> 命名的托管文件，不触碰系统自带任务。
func listCronEntries(ctx context.Context) ([]cronEntry, error) {
	entries, err := os.ReadDir(cronDirectory)
	if err != nil {
		if os.IsNotExist(err) {
			return nil, fmt.Errorf("系统没有 /etc/cron.d 目录")
		}
		return nil, fmt.Errorf("读取 cron 目录失败: %w", err)
	}

	result := make([]cronEntry, 0, 16)
	for _, item := range entries {
		select {
		case <-ctx.Done():
			return nil, ctx.Err()
		default:
		}

		if item.IsDir() || !strings.HasPrefix(item.Name(), "cardo-") {
			continue
		}

		path := filepath.Join(cronDirectory, item.Name())
		entry, err := parseCronFile(path, strings.TrimPrefix(item.Name(), "cardo-"))
		if err != nil {
			continue
		}

		result = append(result, *entry)
	}

	return result, nil
}

func saveCronEntry(ctx context.Context, entry cronEntry) (*cronEntry, error) {
	schedule, err := validateCronSchedule(entry.Schedule)
	if err != nil {
		return nil, err
	}

	command, err := validateCronCommand(entry.Command)
	if err != nil {
		return nil, err
	}

	name, err := validateCronName(entry.Name)
	if err != nil {
		return nil, err
	}

	id := strings.ToLower(strings.TrimSpace(entry.ID))
	if id == "" {
		id, err = newCronID()
		if err != nil {
			return nil, err
		}
	} else if err := validateCronID(id); err != nil {
		return nil, err
	}

	if err := os.MkdirAll(cronDirectory, 0o755); err != nil {
		return nil, fmt.Errorf("创建 cron 目录失败: %w", err)
	}

	path := filepath.Join(cronDirectory, "cardo-"+id)
	jobLine := fmt.Sprintf("%s root %s", schedule, command)
	if !entry.Enabled {
		jobLine = cronDisabledPrefix + jobLine
	}

	content := strings.Join([]string{
		"# Managed by Cardo. Manual edits will be overwritten.",
		"# id: " + id,
		"# name: " + name,
		"# schedule: " + schedule,
		jobLine,
		"",
	}, "\n")

	select {
	case <-ctx.Done():
		return nil, ctx.Err()
	default:
	}

	temp, err := os.CreateTemp(cronDirectory, ".cardo-*")
	if err != nil {
		return nil, fmt.Errorf("写入 cron 文件失败: %w", err)
	}

	tempPath := temp.Name()
	defer os.Remove(tempPath)

	if _, err := temp.WriteString(content); err != nil {
		temp.Close()
		return nil, fmt.Errorf("写入 cron 文件失败: %w", err)
	}

	if err := temp.Chmod(0o644); err != nil {
		temp.Close()
		return nil, fmt.Errorf("设置 cron 文件权限失败: %w", err)
	}

	if err := temp.Close(); err != nil {
		return nil, fmt.Errorf("关闭 cron 文件失败: %w", err)
	}

	if err := os.Rename(tempPath, path); err != nil {
		return nil, fmt.Errorf("保存 cron 文件失败: %w", err)
	}

	return &cronEntry{
		ID:       id,
		Name:     name,
		Schedule: schedule,
		Command:  command,
		User:     "root",
		Enabled:  entry.Enabled,
		File:     filepath.Base(path),
	}, nil
}

func deleteCronEntry(_ context.Context, id string) error {
	if err := validateCronID(id); err != nil {
		return err
	}

	path := filepath.Join(cronDirectory, "cardo-"+strings.ToLower(id))
	if err := os.Remove(path); err != nil {
		if os.IsNotExist(err) {
			return fmt.Errorf("cron 任务不存在")
		}
		return fmt.Errorf("删除 cron 文件失败: %w", err)
	}

	return nil
}

func parseCronFile(path, fallbackID string) (*cronEntry, error) {
	payload, err := os.ReadFile(path)
	if err != nil {
		return nil, err
	}

	entry := &cronEntry{ID: fallbackID, User: "root", File: filepath.Base(path)}
	var jobLine string

	for _, line := range strings.Split(string(payload), "\n") {
		trimmed := strings.TrimSpace(line)

		switch {
		case strings.HasPrefix(trimmed, "# id: "):
			entry.ID = strings.TrimPrefix(trimmed, "# id: ")
		case strings.HasPrefix(trimmed, "# name: "):
			entry.Name = strings.TrimPrefix(trimmed, "# name: ")
		case strings.HasPrefix(trimmed, "# schedule: "):
			entry.Schedule = strings.TrimPrefix(trimmed, "# schedule: ")
		case strings.HasPrefix(trimmed, cronDisabledPrefix):
			jobLine = strings.TrimPrefix(trimmed, cronDisabledPrefix)
		case trimmed != "" && !strings.HasPrefix(trimmed, "#"):
			jobLine = trimmed
			entry.Enabled = true
		}
	}

	if entry.Name == "" {
		entry.Name = entry.ID
	}

	if jobLine != "" {
		fields := strings.Fields(jobLine)
		// 6 段：分 时 日 月 周 用户 命令...
		if len(fields) >= 7 {
			entry.Schedule = strings.Join(fields[:5], " ")
			entry.User = fields[5]
			entry.Command = strings.Join(fields[6:], " ")
		}
	}

	if entry.Schedule == "" || entry.Command == "" {
		return nil, fmt.Errorf("无法解析托管 cron 文件")
	}

	if err := validateCronID(entry.ID); err != nil {
		return nil, err
	}

	return entry, nil
}

func newCronID() (string, error) {
	buffer := make([]byte, 8)
	if _, err := rand.Read(buffer); err != nil {
		return "", fmt.Errorf("生成 cron 任务 ID 失败: %w", err)
	}

	return hex.EncodeToString(buffer), nil
}
