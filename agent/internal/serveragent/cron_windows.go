//go:build windows

package serveragent

import (
	"context"
	"fmt"
)

func listCronEntries(context.Context) ([]cronEntry, error) {
	return nil, fmt.Errorf("not_supported: Windows 暂不支持托管 Cron")
}

func saveCronEntry(context.Context, cronEntry) (*cronEntry, error) {
	return nil, fmt.Errorf("not_supported: Windows 暂不支持托管 Cron")
}

func deleteCronEntry(context.Context, string) error {
	return fmt.Errorf("not_supported: Windows 暂不支持托管 Cron")
}
