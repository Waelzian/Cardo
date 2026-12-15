package containercli

import (
	"fmt"
	"sort"
	"strconv"
	"strings"

	"cardo-agent/internal/runtime"
)

func portMappings(info *inspectResult) []runtime.PortMapping {
	var mappings []runtime.PortMapping
	for key, bindings := range info.HostConfig.PortBindings {
		protocol := "tcp"
		if slash := strings.LastIndex(key, "/"); slash >= 0 {
			protocol = key[slash+1:]
			key = key[:slash]
		}

		containerStart, containerEnd := parseRange(key)
		if containerStart == 0 {
			continue
		}

		for _, binding := range bindings {
			hostStart, hostEnd := parseRange(binding.HostPort)
			if hostStart == 0 {
				hostStart, hostEnd = containerStart, containerEnd
			}

			for port := containerStart; port <= containerEnd; port++ {
				offset := port - containerStart
				hostPort := hostStart + offset
				if hostEnd-hostStart < containerEnd-containerStart {
					hostPort = hostStart
				}

				hostIP := binding.HostIP
				if hostIP == "" {
					hostIP = "0.0.0.0"
				}

				mappings = append(mappings, runtime.PortMapping{
					ContainerPort: port,
					HostIP:        hostIP,
					HostPort:      hostPort,
					Protocol:      protocol,
				})
			}
		}
	}

	sort.Slice(mappings, func(i, j int) bool {
		if mappings[i].ContainerPort != mappings[j].ContainerPort {
			return mappings[i].ContainerPort < mappings[j].ContainerPort
		}
		return mappings[i].Protocol < mappings[j].Protocol
	})
	return mappings
}

func parseRange(value string) (int, int) {
	value = strings.TrimSpace(value)
	if value == "" {
		return 0, 0
	}

	parts := strings.SplitN(value, "-", 2)
	start, err := strconv.Atoi(strings.TrimSpace(parts[0]))
	if err != nil {
		return 0, 0
	}
	end := start
	if len(parts) == 2 {
		if parsed, err := strconv.Atoi(strings.TrimSpace(parts[1])); err == nil {
			end = parsed
		}
	}
	if end < start {
		end = start
	}
	return start, end
}

// listenerMappings 返回容器端口到宿主地址的映射索引。
func listenerMappings(ports []runtime.PortMapping) map[string]runtime.PortMapping {
	result := make(map[string]runtime.PortMapping, len(ports))
	for _, mapping := range ports {
		result[fmt.Sprintf("%s/%d", mapping.Protocol, mapping.ContainerPort)] = mapping
	}
	return result
}

func dialAddress(mapping runtime.PortMapping) string {
	host := mapping.HostIP
	if host == "" || host == "0.0.0.0" || host == "::" {
		host = "127.0.0.1"
	}
	return fmt.Sprintf("%s:%d", host, mapping.HostPort)
}
