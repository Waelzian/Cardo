package dockerapi

import (
	"context"
	"fmt"
	"sort"
	"strconv"
	"strings"
	"time"
)

// Stack 生命周期：部署、详情、启停与销毁。Compose 解析见 compose.go。

func (c *Client) DeployStack(ctx context.Context, name string, request StackDeployRequest) (StackSummary, error) {
	if !stackNamePattern.MatchString(name) {
		return StackSummary{}, fmt.Errorf("invalid_request: Stack 名只允许小写字母、数字、- 与 _")
	}

	file, err := parseCompose(request.Yaml)
	if err != nil {
		return StackSummary{}, err
	}

	network := "cardo-stack-" + name
	if err := c.EnsureNetwork(ctx, network); err != nil {
		return StackSummary{}, err
	}

	existing, err := c.StackDetails(ctx, name)
	if err != nil {
		return StackSummary{}, err
	}
	for _, container := range existing.Containers {
		if err := c.StopContainer(ctx, container.ID, 10); err != nil {
			return StackSummary{}, err
		}
		if err := c.RemoveContainerWithVolumes(ctx, container.ID, true, false); err != nil {
			return StackSummary{}, err
		}
	}

	for volume := range file.Volumes {
		if err := c.EnsureVolume(ctx, volumePrefix(name, volume)); err != nil {
			return StackSummary{}, err
		}
	}

	names := make([]string, 0, len(file.Services))
	for service := range file.Services {
		names = append(names, service)
	}
	sort.Strings(names)

	for _, serviceName := range names {
		service := file.Services[serviceName]
		if err := c.deployComposeService(ctx, name, network, serviceName, service, request.Registry); err != nil {
			return StackSummary{}, err
		}
	}

	return c.StackDetails(ctx, name)
}

func (c *Client) deployComposeService(
	ctx context.Context,
	stack, network, serviceName string,
	service composeService,
	registry *RegistryAuth,
) error {
	if err := c.ensureComposeImage(ctx, service.Image, registry); err != nil {
		return err
	}

	ports, err := parseComposePorts(service.Ports)
	if err != nil {
		return fmt.Errorf("compose_invalid: 服务 %s: %w", serviceName, err)
	}

	volumes, binds, err := parseComposeVolumes(stack, service.Volumes)
	if err != nil {
		return fmt.Errorf("compose_invalid: 服务 %s: %w", serviceName, err)
	}

	labels := map[string]string{
		stackLabel:            stack,
		serviceLabel:          serviceName,
		"cardo.stack.managed": "true",
	}
	for key, value := range service.Labels {
		labels[key] = value
	}

	spec := ContainerSpec{
		Name:          fmt.Sprintf("%s-%s-1", stack, serviceName),
		Image:         service.Image,
		Alias:         serviceName,
		Network:       network,
		Command:       []string(service.Entrypoint),
		Args:          []string(service.Command),
		Env:           map[string]string(service.Environment),
		Ports:         ports,
		Volumes:       volumes,
		Binds:         binds,
		Labels:        labels,
		RestartPolicy: service.Restart,
		WorkingDir:    service.WorkingDir,
		User:          service.User,
	}

	if service.Healthcheck != nil && !service.Healthcheck.Disable {
		spec.HealthCheck = &HealthCheck{
			Test:        []string(service.Healthcheck.Test),
			Interval:    time.Duration(parseDuration(service.Healthcheck.Interval, 0)) * time.Second,
			Timeout:     time.Duration(parseDuration(service.Healthcheck.Timeout, 0)) * time.Second,
			StartPeriod: time.Duration(parseDuration(service.Healthcheck.StartPeriod, 0)) * time.Second,
			Retries:     service.Healthcheck.Retries,
		}
	}

	if service.Deploy != nil && service.Deploy.Resources != nil && service.Deploy.Resources.Limits != nil {
		limits := service.Deploy.Resources.Limits
		if limits.Cpus != "" {
			if value, err := strconv.ParseFloat(limits.Cpus, 64); err == nil {
				spec.NanoCPUs = int64(value * 1e9)
			}
		}
		if limits.Memory != "" {
			if value, err := parseByteSize(limits.Memory); err == nil {
				spec.Memory = value
			}
		}
	}

	id, err := c.CreateContainer(ctx, spec)
	if err != nil {
		return err
	}

	return c.StartContainer(ctx, id)
}

func (c *Client) ensureComposeImage(ctx context.Context, reference string, registry *RegistryAuth) error {
	if registry != nil && registry.Username != "" {
		_, err := c.PullImage(ctx, CreateImagePullRequest{Reference: reference, Registry: registry})
		return err
	}
	return c.EnsureImage(ctx, reference)
}

func parseDuration(value string, fallback int) int {
	value = strings.TrimSpace(value)
	if value == "" {
		return fallback
	}

	seconds := 0
	number := 0

	for _, char := range value {
		if char >= '0' && char <= '9' {
			number = number*10 + int(char-'0')
			continue
		}

		switch char {
		case 'h':
			seconds += number * 3600
		case 'm':
			seconds += number * 60
		case 's':
			seconds += number
		}
		number = 0
	}

	if seconds <= 0 {
		return fallback
	}
	return seconds
}

func parseByteSize(value string) (int64, error) {
	trimmed := strings.ToLower(strings.TrimSpace(value))
	if trimmed == "" {
		return 0, fmt.Errorf("empty")
	}

	multiplier := int64(1)
	switch {
	case strings.HasSuffix(trimmed, "gb"), strings.HasSuffix(trimmed, "g"):
		multiplier = 1 << 30
		trimmed = strings.TrimSuffix(strings.TrimSuffix(trimmed, "gb"), "g")
	case strings.HasSuffix(trimmed, "mb"), strings.HasSuffix(trimmed, "m"):
		multiplier = 1 << 20
		trimmed = strings.TrimSuffix(strings.TrimSuffix(trimmed, "mb"), "m")
	case strings.HasSuffix(trimmed, "kb"), strings.HasSuffix(trimmed, "k"):
		multiplier = 1 << 10
		trimmed = strings.TrimSuffix(strings.TrimSuffix(trimmed, "kb"), "k")
	}

	amount, err := strconv.ParseFloat(strings.TrimSpace(trimmed), 64)
	if err != nil {
		return 0, err
	}
	return int64(amount * float64(multiplier)), nil
}
