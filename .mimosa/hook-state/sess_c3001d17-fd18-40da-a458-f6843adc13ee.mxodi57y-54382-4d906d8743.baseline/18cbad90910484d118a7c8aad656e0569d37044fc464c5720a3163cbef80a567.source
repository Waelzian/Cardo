package dockerapi

import (
	"context"
	"encoding/base64"
	"encoding/json"
	"fmt"
	"io"
	"sort"

	"github.com/moby/moby/api/types/registry"
	"github.com/moby/moby/client"
)

// ListImages 返回本机镜像；悬空镜像没有 tag，按 <none> 展示。
func (c *Client) ListImages(ctx context.Context) ([]ImageSummary, error) {
	result, err := c.api.ImageList(ctx, client.ImageListOptions{})
	if err != nil {
		return nil, fmt.Errorf("列出镜像失败: %w", err)
	}

	images := make([]ImageSummary, 0, len(result.Items))
	for _, item := range result.Items {
		tags := append([]string(nil), item.RepoTags...)
		sort.Strings(tags)
		images = append(images, ImageSummary{
			ID:         item.ID,
			Tags:       tags,
			Size:       item.Size,
			CreatedAt:  item.Created,
			Labels:     item.Labels,
			Containers: item.Containers,
		})
	}

	sort.Slice(images, func(i, j int) bool { return images[i].CreatedAt > images[j].CreatedAt })
	return images, nil
}

// PullImage 拉取镜像并消费进度流；私有仓库凭据只在请求内使用，不记录。
func (c *Client) PullImage(ctx context.Context, request CreateImagePullRequest) (OperationResult, error) {
	reference := request.Reference
	if reference == "" {
		return OperationResult{}, fmt.Errorf("invalid_request: 缺少镜像引用")
	}

	options := client.ImagePullOptions{}
	if request.Registry != nil && request.Registry.Username != "" {
		encoded, err := encodeRegistryAuth(request.Registry)
		if err != nil {
			return OperationResult{}, err
		}
		options.RegistryAuth = encoded
	}

	reader, err := c.api.ImagePull(ctx, reference, options)
	if err != nil {
		return OperationResult{}, fmt.Errorf("拉取镜像 %s 失败: %w", reference, err)
	}
	defer reader.Close()

	if _, err := io.Copy(io.Discard, reader); err != nil {
		return OperationResult{}, fmt.Errorf("拉取镜像 %s 中断: %w", reference, err)
	}

	return OperationResult{Message: "镜像已拉取: " + reference}, nil
}

func encodeRegistryAuth(auth *RegistryAuth) (string, error) {
	payload, err := json.Marshal(registry.AuthConfig{
		Username:      auth.Username,
		Password:      auth.Password,
		ServerAddress: auth.ServerAddress,
	})
	if err != nil {
		return "", fmt.Errorf("编码仓库凭据失败: %w", err)
	}
	return base64.URLEncoding.EncodeToString(payload), nil
}

func (c *Client) TagImage(ctx context.Context, source, target string) (OperationResult, error) {
	if source == "" || target == "" {
		return OperationResult{}, fmt.Errorf("invalid_request: 缺少源或目标镜像引用")
	}

	if _, err := c.api.ImageTag(ctx, client.ImageTagOptions{Source: source, Target: target}); err != nil {
		return OperationResult{}, fmt.Errorf("标记镜像失败: %w", err)
	}
	return OperationResult{Message: fmt.Sprintf("%s → %s", source, target)}, nil
}

// RemoveImage 删除镜像；force 允许删除被容器引用的镜像。
func (c *Client) RemoveImage(ctx context.Context, reference string, force bool) (OperationResult, error) {
	if reference == "" {
		return OperationResult{}, fmt.Errorf("invalid_request: 缺少镜像引用")
	}

	if _, err := c.api.ImageRemove(ctx, reference, client.ImageRemoveOptions{Force: force}); err != nil && !isNotFound(err) {
		return OperationResult{}, fmt.Errorf("删除镜像失败: %w", err)
	}
	return OperationResult{Message: "镜像已删除: " + reference, Deleted: []string{reference}}, nil
}

// PruneImages 清理悬空镜像。
func (c *Client) PruneImages(ctx context.Context) (OperationResult, error) {
	result, err := c.api.ImagePrune(ctx, client.ImagePruneOptions{})
	if err != nil {
		return OperationResult{}, fmt.Errorf("清理镜像失败: %w", err)
	}

	deleted := make([]string, 0, len(result.Report.ImagesDeleted))
	for _, item := range result.Report.ImagesDeleted {
		if item.Deleted != "" {
			deleted = append(deleted, item.Deleted)
		}
	}
	reclaimed := int64(result.Report.SpaceReclaimed)

	return OperationResult{
		Message: fmt.Sprintf("已清理 %d 个镜像，释放 %s", len(deleted), humanBytes(reclaimed)),
		Deleted: deleted,
	}, nil
}

// ContainerImages 汇总镜像被哪些容器引用，用于工作台展示。
func (c *Client) ContainerImages(ctx context.Context) (map[string][]string, error) {
	containers, err := c.api.ContainerList(ctx, client.ContainerListOptions{All: true})
	if err != nil {
		return nil, fmt.Errorf("列出容器失败: %w", err)
	}

	usage := map[string][]string{}
	for _, item := range containers.Items {
		name := ""
		if len(item.Names) > 0 {
			name = item.Names[0]
		}
		usage[item.ImageID] = append(usage[item.ImageID], name)
	}
	return usage, nil
}

func humanBytes(value int64) string {
	const unit = 1024
	if value < unit {
		return fmt.Sprintf("%dB", value)
	}

	div, exp := int64(unit), 0
	for n := value / unit; n >= unit; n /= unit {
		div *= unit
		exp++
	}
	return fmt.Sprintf("%.1f%cB", float64(value)/float64(div), "KMGTPE"[exp])
}
