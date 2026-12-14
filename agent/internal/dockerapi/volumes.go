package dockerapi

import (
	"context"
	"fmt"
	"sort"

	"github.com/moby/moby/client"
)

// ListVolumes 返回命名卷与引用计数；引用计数按运行中/停止容器挂载计算。
func (c *Client) ListVolumes(ctx context.Context) ([]VolumeSummary, error) {
	result, err := c.api.VolumeList(ctx, client.VolumeListOptions{})
	if err != nil {
		return nil, fmt.Errorf("列出卷失败: %w", err)
	}

	usage, err := c.volumeUsage(ctx)
	if err != nil {
		return nil, err
	}

	volumes := make([]VolumeSummary, 0, len(result.Items))
	for _, item := range result.Items {
		used := usage[item.Name]
		volumes = append(volumes, VolumeSummary{
			Name:       item.Name,
			Driver:     item.Driver,
			Mountpoint: item.Mountpoint,
			CreatedAt:  item.CreatedAt,
			Labels:     item.Labels,
			RefCount:   len(used),
			UsedBy:     used,
		})
	}

	sort.Slice(volumes, func(i, j int) bool { return volumes[i].Name < volumes[j].Name })
	return volumes, nil
}

func (c *Client) volumeUsage(ctx context.Context) (map[string][]string, error) {
	containers, err := c.api.ContainerList(ctx, client.ContainerListOptions{All: true})
	if err != nil {
		return nil, fmt.Errorf("列出容器失败: %w", err)
	}

	usage := map[string][]string{}
	for _, item := range containers.Items {
		name := item.ID[:12]
		if len(item.Names) > 0 {
			name = item.Names[0]
		}
		for _, mount := range item.Mounts {
			if mount.Type == "volume" && mount.Name != "" {
				usage[mount.Name] = append(usage[mount.Name], name)
			}
		}
	}
	return usage, nil
}

func (c *Client) CreateVolume(ctx context.Context, request CreateVolumeRequest) (VolumeSummary, error) {
	if request.Name == "" {
		return VolumeSummary{}, fmt.Errorf("invalid_request: 缺少卷名")
	}

	driver := request.Driver
	if driver == "" {
		driver = "local"
	}

	result, err := c.api.VolumeCreate(ctx, client.VolumeCreateOptions{
		Name:   request.Name,
		Driver: driver,
		Labels: request.Labels,
	})
	if err != nil {
		return VolumeSummary{}, fmt.Errorf("创建卷 %s 失败: %w", request.Name, err)
	}

	return VolumeSummary{
		Name:       result.Volume.Name,
		Driver:     result.Volume.Driver,
		Mountpoint: result.Volume.Mountpoint,
		CreatedAt:  result.Volume.CreatedAt,
		Labels:     result.Volume.Labels,
	}, nil
}

func (c *Client) PruneVolumes(ctx context.Context) (OperationResult, error) {
	result, err := c.api.VolumePrune(ctx, client.VolumePruneOptions{})
	if err != nil {
		return OperationResult{}, fmt.Errorf("清理卷失败: %w", err)
	}

	deleted := make([]string, 0, len(result.Report.VolumesDeleted))
	deleted = append(deleted, result.Report.VolumesDeleted...)

	return OperationResult{
		Message: fmt.Sprintf("已清理 %d 个卷，释放 %s", len(deleted), humanBytes(int64(result.Report.SpaceReclaimed))),
		Deleted: deleted,
	}, nil
}
