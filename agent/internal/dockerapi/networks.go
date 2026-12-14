package dockerapi

import (
	"context"
	"fmt"
	"net/netip"
	"sort"

	"github.com/moby/moby/api/types/network"
	"github.com/moby/moby/client"
)

// ListNetworks 返回本机网络及已连接容器。
func (c *Client) ListNetworks(ctx context.Context) ([]NetworkSummary, error) {
	result, err := c.api.NetworkList(ctx, client.NetworkListOptions{})
	if err != nil {
		return nil, fmt.Errorf("列出网络失败: %w", err)
	}

	networks := make([]NetworkSummary, 0, len(result.Items))
	for _, item := range result.Items {
		subnet, gateway := firstIPAM(item.IPAM)

		containers := c.networkContainers(ctx, item.ID)

		networks = append(networks, NetworkSummary{
			ID:         item.ID,
			Name:       item.Name,
			Driver:     item.Driver,
			Scope:      item.Scope,
			Internal:   item.Internal,
			Subnet:     subnet,
			Gateway:    gateway,
			Containers: containers,
		})
	}

	sort.Slice(networks, func(i, j int) bool { return networks[i].Name < networks[j].Name })
	return networks, nil
}

// networkContainers 读取网络内已连接容器；Summary 不包含 Containers，需要按需 Inspect。
func (c *Client) networkContainers(ctx context.Context, id string) []NetworkContainer {
	inspected, err := c.api.NetworkInspect(ctx, id, client.NetworkInspectOptions{})
	if err != nil {
		return []NetworkContainer{}
	}

	containers := make([]NetworkContainer, 0, len(inspected.Network.Containers))
	for containerID, endpoint := range inspected.Network.Containers {
		containers = append(containers, NetworkContainer{
			ID:   containerID,
			Name: endpoint.Name,
			IPv4: endpoint.IPv4Address.String(),
		})
	}
	sort.Slice(containers, func(i, j int) bool { return containers[i].Name < containers[j].Name })
	return containers
}

func firstIPAM(config network.IPAM) (string, string) {
	for _, entry := range config.Config {
		if entry.Subnet.IsValid() {
			gateway := ""
			if entry.Gateway.IsValid() {
				gateway = entry.Gateway.String()
			}
			return entry.Subnet.String(), gateway
		}
	}
	return "", ""
}

func (c *Client) CreateNetwork(ctx context.Context, request CreateNetworkRequest) (NetworkSummary, error) {
	if request.Name == "" {
		return NetworkSummary{}, fmt.Errorf("invalid_request: 缺少网络名")
	}

	driver := request.Driver
	if driver == "" {
		driver = "bridge"
	}

	options := client.NetworkCreateOptions{
		Driver:   driver,
		Internal: request.Internal,
		Labels:   request.Labels,
	}

	if request.Subnet != "" {
		subnet, err := netip.ParsePrefix(request.Subnet)
		if err != nil {
			return NetworkSummary{}, fmt.Errorf("invalid_request: 子网格式不合法")
		}

		entry := network.IPAMConfig{Subnet: subnet}
		if request.Gateway != "" {
			gateway, err := netip.ParseAddr(request.Gateway)
			if err != nil {
				return NetworkSummary{}, fmt.Errorf("invalid_request: 网关格式不合法")
			}
			entry.Gateway = gateway
		}
		options.IPAM = &network.IPAM{Driver: "default", Config: []network.IPAMConfig{entry}}
	}

	result, err := c.api.NetworkCreate(ctx, request.Name, options)
	if err != nil {
		return NetworkSummary{}, fmt.Errorf("创建网络 %s 失败: %w", request.Name, err)
	}

	return NetworkSummary{
		ID:      result.ID,
		Name:    request.Name,
		Driver:  driver,
		Scope:   "local",
		Subnet:  request.Subnet,
		Gateway: request.Gateway,
	}, nil
}

func (c *Client) AttachNetwork(ctx context.Context, networkID, containerID string) error {
	if networkID == "" || containerID == "" {
		return fmt.Errorf("invalid_request: 缺少网络或容器标识")
	}

	if _, err := c.api.NetworkConnect(ctx, networkID, client.NetworkConnectOptions{Container: containerID}); err != nil {
		return fmt.Errorf("连接网络失败: %w", err)
	}
	return nil
}

func (c *Client) DisconnectNetwork(ctx context.Context, networkID, containerID string, force bool) error {
	if networkID == "" || containerID == "" {
		return fmt.Errorf("invalid_request: 缺少网络或容器标识")
	}

	if _, err := c.api.NetworkDisconnect(ctx, networkID, client.NetworkDisconnectOptions{
		Container: containerID,
		Force:     force,
	}); err != nil && !isNotFound(err) {
		return fmt.Errorf("断开网络失败: %w", err)
	}
	return nil
}

func (c *Client) PruneNetworks(ctx context.Context) (OperationResult, error) {
	result, err := c.api.NetworkPrune(ctx, client.NetworkPruneOptions{})
	if err != nil {
		return OperationResult{}, fmt.Errorf("清理网络失败: %w", err)
	}

	deleted := append([]string(nil), result.Report.NetworksDeleted...)
	return OperationResult{
		Message: fmt.Sprintf("已清理 %d 个网络", len(deleted)),
		Deleted: deleted,
	}, nil
}
