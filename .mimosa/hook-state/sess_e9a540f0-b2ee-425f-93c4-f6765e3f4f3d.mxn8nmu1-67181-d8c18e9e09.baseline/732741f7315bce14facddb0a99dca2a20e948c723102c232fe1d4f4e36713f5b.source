package dockerapi

import (
	"context"
	"fmt"
	"sort"
	"strings"
)

// Stack 详情与生命周期：按 com.docker.compose.project 标签聚合与操作。

func (c *Client) StackDetails(ctx context.Context, name string) (StackSummary, error) {
	items, err := c.ListWorkspace(ctx)
	if err != nil {
		return StackSummary{}, err
	}

	summary := StackSummary{Name: name, Services: []StackService{}, Containers: []StackContainer{}}
	byService := map[string][]StackContainer{}

	for _, item := range items {
		if item.Stack != name {
			continue
		}

		container := StackContainer{
			ID:      item.ID,
			Name:    item.Name,
			State:   item.State,
			Health:  item.Health,
			Image:   item.Image,
			Service: item.Service,
		}
		summary.Containers = append(summary.Containers, container)
		byService[item.Service] = append(byService[item.Service], container)

		summary.Total++
		if item.State == "running" {
			summary.Running++
		}
	}

	names := make([]string, 0, len(byService))
	for service := range byService {
		names = append(names, service)
	}
	sort.Strings(names)

	for _, serviceName := range names {
		containers := byService[serviceName]
		image := ""
		if len(containers) > 0 {
			image = containers[0].Image
		}
		summary.Services = append(summary.Services, StackService{
			Name:      serviceName,
			Image:     image,
			Container: containers,
		})
	}

	return summary, nil
}

func (c *Client) ListStacks(ctx context.Context) ([]StackSummary, error) {
	items, err := c.ListWorkspace(ctx)
	if err != nil {
		return nil, err
	}

	names := []string{}
	seen := map[string]bool{}

	for _, item := range items {
		if item.Stack == "" || seen[item.Stack] {
			continue
		}
		seen[item.Stack] = true
		names = append(names, item.Stack)
	}

	sort.Strings(names)

	stacks := make([]StackSummary, 0, len(names))
	for _, name := range names {
		stack, err := c.StackDetails(ctx, name)
		if err != nil {
			return nil, err
		}
		stacks = append(stacks, stack)
	}

	return stacks, nil
}

// StopStack / StartStack 只切换容器状态，不重建。
func (c *Client) StopStack(ctx context.Context, name string) (OperationResult, error) {
	stack, err := c.StackDetails(ctx, name)
	if err != nil {
		return OperationResult{}, err
	}

	for _, container := range stack.Containers {
		if err := c.StopContainer(ctx, container.ID, 10); err != nil {
			return OperationResult{}, err
		}
	}

	return OperationResult{Message: fmt.Sprintf("已停止 %d 个容器", len(stack.Containers))}, nil
}

func (c *Client) StartStack(ctx context.Context, name string) (OperationResult, error) {
	stack, err := c.StackDetails(ctx, name)
	if err != nil {
		return OperationResult{}, err
	}

	for _, container := range stack.Containers {
		if err := c.StartContainer(ctx, container.ID); err != nil {
			return OperationResult{}, err
		}
	}

	return OperationResult{Message: fmt.Sprintf("已启动 %d 个容器", len(stack.Containers))}, nil
}

// RemoveStack 删除容器与网络；purgeVolumes 时同时清理 Stack 命名卷。
func (c *Client) RemoveStack(ctx context.Context, name string, purgeVolumes bool) (OperationResult, error) {
	stack, err := c.StackDetails(ctx, name)
	if err != nil {
		return OperationResult{}, err
	}

	deleted := make([]string, 0, len(stack.Containers))
	for _, container := range stack.Containers {
		if err := c.StopContainer(ctx, container.ID, 10); err != nil {
			return OperationResult{}, err
		}
		if err := c.RemoveContainerWithVolumes(ctx, container.ID, true, false); err != nil {
			return OperationResult{}, err
		}
		deleted = append(deleted, container.Name)
	}

	if err := c.RemoveNetwork(ctx, "cardo-stack-"+name); err != nil {
		return OperationResult{}, err
	}

	if purgeVolumes {
		volumes, err := c.ListVolumes(ctx)
		if err != nil {
			return OperationResult{}, err
		}
		for _, volume := range volumes {
			if strings.HasPrefix(volume.Name, "cardo-stack-"+name+"-") {
				if err := c.RemoveVolume(ctx, volume.Name); err != nil {
					return OperationResult{}, err
				}
				deleted = append(deleted, volume.Name)
			}
		}
	}

	return OperationResult{Message: "Stack 已删除: " + name, Deleted: deleted}, nil
}
