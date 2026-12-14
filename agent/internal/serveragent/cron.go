package serveragent

import (
	"fmt"
	"strings"
)

// cronEntry 是 Cardo 托管的 cron 任务；只允许写入 /etc/cron.d/cardo-<id>。
type cronEntry struct {
	ID       string
	Name     string
	Schedule string
	Command  string
	User     string
	Enabled  bool
	File     string
}

const (
	cronMaxNameLength    = 64
	cronMaxCommandLength = 1024
)

// validateCronSchedule 只接受标准 5 段表达式，防止把用户字段或换行注入 cron.d。
func validateCronSchedule(value string) (string, error) {
	schedule := strings.TrimSpace(value)
	if schedule == "" {
		return "", fmt.Errorf("cron 表达式不能为空")
	}

	fields := strings.Fields(schedule)
	if len(fields) != 5 {
		return "", fmt.Errorf("cron 表达式必须包含 5 段（分 时 日 月 周）")
	}

	for _, field := range fields {
		if len(field) == 0 || len(field) > 32 {
			return "", fmt.Errorf("cron 表达式字段长度不合法")
		}

		for _, char := range field {
			if (char >= '0' && char <= '9') || char == '*' || char == '/' || char == ',' || char == '-' {
				continue
			}

			return "", fmt.Errorf("cron 表达式包含非法字符：%c", char)
		}
	}

	return strings.Join(fields, " "), nil
}

func validateCronCommand(value string) (string, error) {
	command := strings.TrimSpace(value)
	if command == "" {
		return "", fmt.Errorf("命令不能为空")
	}

	if len(command) > cronMaxCommandLength {
		return "", fmt.Errorf("命令长度不能超过 %d 个字符", cronMaxCommandLength)
	}

	if strings.ContainsAny(command, "\r\n\x00") {
		return "", fmt.Errorf("命令不能包含换行或空字符")
	}

	return command, nil
}

func validateCronName(value string) (string, error) {
	name := strings.TrimSpace(value)
	if name == "" {
		return "", fmt.Errorf("名称不能为空")
	}

	if len(name) > cronMaxNameLength {
		return "", fmt.Errorf("名称长度不能超过 %d 个字符", cronMaxNameLength)
	}

	for _, char := range name {
		if char < 0x20 || char == 0x7f {
			return "", fmt.Errorf("名称包含控制字符")
		}
	}

	return name, nil
}

// validateCronID 把文件名限定在字母数字与连字符，杜绝路径穿越。
func validateCronID(value string) error {
	id := strings.ToLower(strings.TrimSpace(value))
	if len(id) < 8 || len(id) > 64 {
		return fmt.Errorf("cron 任务 ID 不合法")
	}

	for _, char := range id {
		if (char >= 'a' && char <= 'z') || (char >= '0' && char <= '9') || char == '-' {
			continue
		}

		return fmt.Errorf("cron 任务 ID 包含非法字符")
	}

	if strings.HasPrefix(id, "-") || strings.HasSuffix(id, "-") {
		return fmt.Errorf("cron 任务 ID 不合法")
	}

	return nil
}
