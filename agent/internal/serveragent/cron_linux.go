//go:build linux

package serveragent

import (
	"context"
	"crypto/rand"
	"encoding/hex"
	"errors"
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
			return nil, &agentError{code: "not_found", message: "系统没有 /etc/cron.d 目录"}
		}
		return nil, &agentError{code: "internal", message: "读取 cron 目录失败: " + err.Error()}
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
			var coded *agentError
			if errors.As(err, &coded) {
				return nil, &agentError{
					code:    coded.code,
					message: "cron 文件 " + item.Name() + " 解析失败: " + coded.message,
				}
			}
			return nil, &agentError{code: "internal", message: "读取 cron 文件 " + item.Name() + " 失败: " + err.Error()}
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

	if os.Geteuid() != 0 {
		return nil, &agentError{code: "permission_denied", message: "需要 root 权限才能管理 cron 任务"}
	}

	info, err := os.Stat(cronDirectory)
	if err != nil {
		if os.IsNotExist(err) {
			return nil, &agentError{code: "not_supported", message: "系统没有 /etc/cron.d 目录"}
		}
		if os.IsPermission(err) {
			return nil, &agentError{code: "permission_denied", message: "无权访问 /etc/cron.d 目录"}
		}
		return nil, &agentError{code: "internal", message: "读取 cron 目录失败: " + err.Error()}
	}

	if !info.IsDir() {
		return nil, &agentError{code: "not_supported", message: "/etc/cron.d 不是目录"}
	}

	path := filepath.Join(cronDirectory, "cardo-"+id)
	jobLine := schedule + " root " + escapeCronPercent(command)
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
		if os.IsPermission(err) {
			return nil, &agentError{code: "permission_denied", message: "无权写入 /etc/cron.d 目录"}
		}
		return nil, &agentError{code: "internal", message: "写入 cron 文件失败: " + err.Error()}
	}

	tempPath := temp.Name()
	defer os.Remove(tempPath)

	if _, err := temp.WriteString(content); err != nil {
		temp.Close()
		return nil, &agentError{code: "internal", message: "写入 cron 文件失败: " + err.Error()}
	}

	if err := temp.Chmod(0o644); err != nil {
		temp.Close()
		return nil, &agentError{code: "internal", message: "设置 cron 文件权限失败: " + err.Error()}
	}

	if err := temp.Close(); err != nil {
		return nil, &agentError{code: "internal", message: "关闭 cron 文件失败: " + err.Error()}
	}

	if err := os.Rename(tempPath, path); err != nil {
		if os.IsPermission(err) {
			return nil, &agentError{code: "permission_denied", message: "无权写入 /etc/cron.d 目录"}
		}
		return nil, &agentError{code: "internal", message: "保存 cron 文件失败: " + err.Error()}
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
			return &agentError{code: "not_found", message: "cron 任务不存在"}
		}
		if os.IsPermission(err) {
			return &agentError{code: "permission_denied", message: "无权删除 /etc/cron.d 中的 cron 文件"}
		}
		return &agentError{code: "internal", message: "删除 cron 文件失败: " + err.Error()}
	}

	return nil
}

func parseCronFile(path, fallbackID string) (*cronEntry, error) {
	payload, err := os.ReadFile(path)
	if err != nil {
		return nil, err
	}

	fileName := filepath.Base(path)
	fallbackID = strings.ToLower(strings.TrimSpace(fallbackID))
	entry := &cronEntry{ID: fallbackID, User: "root", File: fileName}
	var jobLine string
	var commentID string

	for _, line := range strings.Split(string(payload), "\n") {
		trimmed := strings.TrimSpace(line)

		switch {
		case strings.HasPrefix(trimmed, "# id: "):
			commentID = strings.TrimSpace(strings.TrimPrefix(trimmed, "# id: "))
		case strings.HasPrefix(trimmed, "# name: "):
			entry.Name = strings.TrimSpace(strings.TrimPrefix(trimmed, "# name: "))
		case strings.HasPrefix(trimmed, "# schedule: "):
			entry.Schedule = strings.TrimSpace(strings.TrimPrefix(trimmed, "# schedule: "))
		case strings.HasPrefix(trimmed, cronDisabledPrefix):
			jobLine = strings.TrimPrefix(trimmed, cronDisabledPrefix)
		case trimmed != "" && !strings.HasPrefix(trimmed, "#"):
			jobLine = trimmed
			entry.Enabled = true
		}
	}

	// 文件名为 ID 唯一权威来源；注释里的 ID 只能与文件名一致，不能覆盖。
	if commentID != "" && !strings.EqualFold(commentID, fallbackID) {
		return nil, &agentError{code: "invalid_request", message: "cron 文件 ID 与文件名不一致"}
	}

	entry.ID = fallbackID

	if entry.Name == "" {
		entry.Name = entry.ID
	}

	if jobLine != "" {
		schedule, user, command, ok := splitCronJobLine(jobLine)
		if !ok {
			return nil, &agentError{code: "invalid_request", message: "无法解析托管 cron 文件"}
		}

		entry.Schedule = schedule
		entry.User = user
		entry.Command = unescapeCronPercent(command)
	}

	if entry.Schedule == "" || entry.Command == "" {
		return nil, &agentError{code: "invalid_request", message: "无法解析托管 cron 文件"}
	}

	normalizedSchedule, err := validateCronSchedule(entry.Schedule)
	if err != nil {
		return nil, &agentError{code: "invalid_request", message: "cron 文件内容不合法: " + err.Error()}
	}
	entry.Schedule = normalizedSchedule

	if err := validateCronID(entry.ID); err != nil {
		return nil, err
	}

	return entry, nil
}

// splitCronJobLine 保留命令部分的原始空白；只切出前 6 个字段（分 时 日 月 周 用户）。
func splitCronJobLine(line string) (string, string, string, bool) {
	line = strings.TrimLeft(line, " \t")
	tokens := make([]string, 0, 6)
	pos := 0

	for len(tokens) < 6 {
		for pos < len(line) && (line[pos] == ' ' || line[pos] == '\t') {
			pos++
		}
		if pos >= len(line) {
			return "", "", "", false
		}

		start := pos
		for pos < len(line) && line[pos] != ' ' && line[pos] != '\t' {
			pos++
		}
		tokens = append(tokens, line[start:pos])
	}

	for pos < len(line) && (line[pos] == ' ' || line[pos] == '\t') {
		pos++
	}

	command := strings.TrimRight(line[pos:], "\r")
	if command == "" {
		return "", "", "", false
	}

	return strings.Join(tokens[:5], " "), tokens[5], command, true
}

// escapeCronPercent 把 crontab 中会触发时间替换的 % 转义为 \%；已有奇数个反斜杠时不重复转义。
func escapeCronPercent(command string) string {
	var builder strings.Builder
	builder.Grow(len(command) + 8)
	backslashes := 0

	for index := 0; index < len(command); index++ {
		char := command[index]
		if char == '%' {
			if backslashes%2 == 0 {
				builder.WriteByte('\\')
			}
			builder.WriteByte('%')
			backslashes = 0
			continue
		}

		if char == '\\' {
			backslashes++
		} else {
			backslashes = 0
		}
		builder.WriteByte(char)
	}

	return builder.String()
}

func unescapeCronPercent(command string) string {
	return strings.ReplaceAll(command, `\%`, `%`)
}

func newCronID() (string, error) {
	buffer := make([]byte, 8)
	if _, err := rand.Read(buffer); err != nil {
		return "", &agentError{code: "internal", message: "生成 cron 任务 ID 失败: " + err.Error()}
	}

	return hex.EncodeToString(buffer), nil
}
