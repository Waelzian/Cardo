//go:build windows

package serveragent

import "context"

func listCronEntries(context.Context) ([]cronEntry, error) {
	return nil, &agentError{code: "not_supported", message: "Windows 暂不支持托管 Cron"}
}

func saveCronEntry(context.Context, cronEntry) (*cronEntry, error) {
	return nil, &agentError{code: "not_supported", message: "Windows 暂不支持托管 Cron"}
}

func deleteCronEntry(context.Context, string) error {
	return &agentError{code: "not_supported", message: "Windows 暂不支持托管 Cron"}
}
