package appdeploy

import (
	"context"
	"fmt"
	"time"
)

// waitContainerHealth 等待已配置健康检查的容器通过初始健康检查；未配置时立即返回。
func (e *Executor) waitContainerHealth(ctx context.Context, plan *Plan, created []string) error {
	for index, container := range plan.Containers {
		if index >= len(created) {
			break
		}
		if containerHealth(container.HealthCheck) == nil {
			continue
		}

		interval, _, _, budget := healthTiming(container.HealthCheck)
		poll := interval
		if poll > 2*time.Second {
			poll = 2 * time.Second
		}
		if poll < 500*time.Millisecond {
			poll = 500 * time.Millisecond
		}

		if err := waitUntil(ctx, budget, poll, func() (bool, error) {
			inspected, inspectErr := e.docker.Inspect(ctx, created[index])
			if inspectErr != nil {
				return false, nil
			}
			switch inspected.Health {
			case "healthy":
				return true, nil
			case "unhealthy":
				return false, fmt.Errorf("health_check_failed: 容器 %s 健康检查失败", container.Alias)
			default:
				return false, nil
			}
		}); err != nil {
			return fmt.Errorf("health_check_failed: 容器 %s 未在等待时间内通过健康检查: %w", container.Alias, err)
		}
	}

	return nil
}

// waitProcessHealth 等待已配置健康检查的进程通过检查；未配置时立即返回。
func waitProcessHealth(ctx context.Context, metas []processMeta) error {
	for _, item := range metas {
		if item.HealthCheck == nil {
			continue
		}
		if item.HealthCheck.Type != "http" && item.HealthCheck.Type != "tcp" &&
			len(item.HealthCheck.Command) == 0 {
			continue
		}

		interval, _, _, budget := healthTiming(item.HealthCheck)
		poll := interval
		if poll > 2*time.Second {
			poll = 2 * time.Second
		}
		if poll < 500*time.Millisecond {
			poll = 500 * time.Millisecond
		}

		var last string
		err := waitUntil(ctx, budget, poll, func() (bool, error) {
			last = probeHealth(ctx, item)
			if last == "healthy" {
				return true, nil
			}
			return false, nil
		})
		if err != nil {
			return fmt.Errorf(
				"health_check_failed: 进程 %s 未在等待时间内通过健康检查（%s）: %w",
				item.Alias,
				last,
				err)
		}
	}

	return nil
}

func healthTiming(health *HealthCheck) (time.Duration, time.Duration, int, time.Duration) {
	interval := seconds(health.IntervalSeconds, 10)
	timeout := seconds(health.TimeoutSeconds, 3)
	startPeriod := seconds(health.StartPeriodSeconds, 0)
	retries := health.Retries
	if retries <= 0 {
		retries = 3
	}
	budget := startPeriod + (interval+timeout)*time.Duration(retries)
	if budget < time.Second {
		budget = time.Second
	}
	return interval, timeout, retries, budget
}

func waitUntil(
	ctx context.Context,
	budget, poll time.Duration,
	check func() (bool, error),
) error {
	waitCtx, cancel := context.WithTimeout(ctx, budget)
	defer cancel()

	timer := time.NewTimer(0)
	defer timer.Stop()
	for {
		select {
		case <-waitCtx.Done():
			if ctx.Err() != nil {
				return ctx.Err()
			}
			return fmt.Errorf("健康检查等待超时")
		case <-timer.C:
			ok, err := check()
			if err != nil {
				return err
			}
			if ok {
				return nil
			}
			timer.Reset(poll)
		}
	}
}
