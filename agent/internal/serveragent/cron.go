package serveragent

import (
	"strconv"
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

var cronFieldRanges = []struct {
	min int
	max int
}{
	{0, 59},
	{0, 23},
	{1, 31},
	{1, 12},
	{0, 7},
}

func cronValidationError(message string) error {
	return &agentError{code: "invalid_request", message: message}
}

// validateCronSchedule 只接受标准 5 段表达式并校验各字段范围，防止把用户字段或换行注入 cron.d。
func validateCronSchedule(value string) (string, error) {
	schedule := strings.TrimSpace(value)
	if schedule == "" {
		return "", cronValidationError("cron 表达式不能为空")
	}

	fields := strings.Fields(schedule)
	if len(fields) != 5 {
		return "", cronValidationError("cron 表达式必须包含 5 段（分 时 日 月 周）")
	}

	for index, field := range fields {
		if len(field) == 0 || len(field) > 32 {
			return "", cronValidationError("cron 表达式字段长度不合法")
		}

		if err := validateCronField(field, cronFieldRanges[index].min, cronFieldRanges[index].max); err != nil {
			return "", err
		}
	}

	return strings.Join(fields, " "), nil
}

func validateCronField(field string, minValue, maxValue int) error {
	for _, item := range strings.Split(field, ",") {
		if item == "" {
			return cronValidationError("cron 表达式包含空的列表项")
		}

		parts := strings.Split(item, "/")
		if len(parts) > 2 {
			return cronValidationError("cron 表达式步长语法不合法")
		}

		if len(parts) == 2 {
			step, ok := parseCronNumber(parts[1])
			if !ok || step <= 0 || step > maxValue {
				return cronValidationError("cron 表达式步长必须是范围内的正整数")
			}
		}

		base := parts[0]
		if base == "*" {
			continue
		}

		if strings.Contains(base, "-") {
			bounds := strings.Split(base, "-")
			if len(bounds) != 2 {
				return cronValidationError("cron 表达式范围不合法")
			}

			start, okStart := parseCronNumber(bounds[0])
			end, okEnd := parseCronNumber(bounds[1])
			if !okStart || !okEnd || start < minValue || end > maxValue || start > end {
				return cronValidationError("cron 表达式范围不合法")
			}

			continue
		}

		number, ok := parseCronNumber(base)
		if !ok || number < minValue || number > maxValue {
			return cronValidationError("cron 表达式数值超出范围")
		}
	}

	return nil
}

func parseCronNumber(value string) (int, bool) {
	if value == "" || len(value) > 4 {
		return 0, false
	}

	for _, char := range value {
		if char < '0' || char > '9' {
			return 0, false
		}
	}

	number, err := strconv.Atoi(value)
	if err != nil {
		return 0, false
	}

	return number, true
}

func validateCronCommand(value string) (string, error) {
	command := strings.TrimSpace(value)
	if command == "" {
		return "", cronValidationError("命令不能为空")
	}

	if len(command) > cronMaxCommandLength {
		return "", cronValidationError("命令长度不能超过 " + strconv.Itoa(cronMaxCommandLength) + " 个字符")
	}

	if strings.ContainsAny(command, "\r\n\x00") {
		return "", cronValidationError("命令不能包含换行或空字符")
	}

	return command, nil
}

func validateCronName(value string) (string, error) {
	name := strings.TrimSpace(value)
	if name == "" {
		return "", cronValidationError("名称不能为空")
	}

	if len(name) > cronMaxNameLength {
		return "", cronValidationError("名称长度不能超过 " + strconv.Itoa(cronMaxNameLength) + " 个字符")
	}

	for _, char := range name {
		if char < 0x20 || char == 0x7f {
			return "", cronValidationError("名称包含控制字符")
		}
	}

	return name, nil
}

// validateCronID 把文件名限定在字母数字与连字符，杜绝路径穿越。
func validateCronID(value string) error {
	id := strings.ToLower(strings.TrimSpace(value))
	if len(id) < 8 || len(id) > 64 {
		return cronValidationError("cron 任务 ID 不合法")
	}

	for _, char := range id {
		if (char >= 'a' && char <= 'z') || (char >= '0' && char <= '9') || char == '-' {
			continue
		}

		return cronValidationError("cron 任务 ID 包含非法字符")
	}

	if strings.HasPrefix(id, "-") || strings.HasSuffix(id, "-") {
		return cronValidationError("cron 任务 ID 不合法")
	}

	return nil
}
