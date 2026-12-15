package main

import (
	"fmt"
	"log"
	"strconv"
	"strings"

	"cardo-agent/internal/agent"
	"cardo-agent/internal/config"
	agentruntime "cardo-agent/internal/runtime"
	"cardo-agent/internal/runtime/containercli"
)

func executorOptions(cfg *config.Config, dataDir string) containercli.Options {
	binary := cfg.Executor.Binary
	if binary == "" {
		binary = cfg.Executor.PodmanPath
	}

	return containercli.Options{
		Kind:                 cfg.Executor.Kind,
		Binary:               binary,
		Container:            cfg.Executor.Container,
		ApisixHome:           cfg.Executor.ApisixHome,
		ConfigPath:           cfg.Executor.ConfigPath,
		PluginsRoot:          cfg.Executor.PluginsRoot,
		StreamPortRangeStart: cfg.Executor.StreamPortRangeStart,
		StreamPortRangeEnd:   cfg.Executor.StreamPortRangeEnd,
		DataDir:              dataDir,
		AgentVersion:         agent.Version,
	}
}

func executorRuntime(cfg *config.Config, dataDir string) (agentruntime.Runtime, error) {
	options := executorOptions(cfg, dataDir)

	if agentruntime.NormalizeKind(options.Kind) == agentruntime.KindAuto {
		selected, _, err := containercli.Detect(options)
		if err != nil {
			return nil, err
		}
		return selected, nil
	}

	instanceRuntime, err := containercli.New(options)
	if err != nil {
		return nil, err
	}

	manifest, err := instanceRuntime.Manifest()
	if err != nil {
		log.Printf("运行时探测失败，将继续以有限能力运行: %v", err)
		return instanceRuntime, nil
	}

	available := false
	for _, item := range manifest.Runtimes {
		if item.Available {
			available = true
			break
		}
	}
	if !available {
		log.Printf("运行时暂不可用，将在心跳中上报原因码。")
	}

	return instanceRuntime, nil
}

func parsePortRange(value string) (int, int, error) {
	value = strings.TrimSpace(value)
	if value == "" {
		return 0, 0, nil
	}

	parts := strings.SplitN(value, "-", 2)
	start, err := strconv.Atoi(strings.TrimSpace(parts[0]))
	if err != nil || start < 1 || start > 65535 {
		return 0, 0, fmt.Errorf("--stream-port-range 起始端口不合法: %s", value)
	}

	end := start
	if len(parts) == 2 {
		end, err = strconv.Atoi(strings.TrimSpace(parts[1]))
		if err != nil || end < start || end > 65535 {
			return 0, 0, fmt.Errorf("--stream-port-range 结束端口不合法: %s", value)
		}
	}

	return start, end, nil
}

func firstNonEmpty(values ...string) string {
	for _, value := range values {
		if strings.TrimSpace(value) != "" {
			return value
		}
	}
	return ""
}
