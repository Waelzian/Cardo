import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { Alert, App as AntApp, Button, Card, Select, Space, Typography } from 'antd';
import { useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { ClientDetail } from '../../../api/types';
import { useAllScopes, useResources } from '../../../hooks';
import { buildUpdatePayload } from './clientPayload';

export default function ClientScopesCard({
  client,
  onSaved,
}: {
  client: ClientDetail;
  onSaved: () => void;
}) {
  const { message } = AntApp.useApp();
  const resources = useResources();
  const allScopes = useAllScopes();

  const [resourceIds, setResourceIds] = useState<string[]>(client.allowedResources.map((item) => item.id));
  const [scopeIds, setScopeIds] = useState<string[]>(
    client.allowedScopes.filter((scope) => scope.name !== 'offline_access').map((scope) => scope.id),
  );

  const resourceOptions = useMemo(
    () =>
      (resources.data ?? []).map((resource) => ({
        value: resource.id,
        label: `${resource.identifier} · ${resource.displayName}`,
        disabled: !resource.enabled,
      })),
    [resources.data],
  );

  const scopeOptions = useMemo(() => {
    const scopes = allScopes.data ?? [];
    const platform = scopes.filter((scope) => scope.resourceId === null && scope.name !== 'offline_access');
    const groups = [
      {
        label: '平台身份 Scope',
        options: platform.map((scope) => ({
          value: scope.id,
          label: `${scope.name} · ${scope.displayName}`,
        })),
      },
    ];

    for (const resourceId of resourceIds) {
      const resource = resources.data?.find((item) => item.id === resourceId);
      if (!resource) {
        continue;
      }

      const options = scopes
        .filter((scope) => scope.resourceId === resourceId)
        .map((scope) => ({ value: scope.id, label: `${scope.name} · ${scope.displayName}` }));

      if (options.length > 0) {
        groups.push({ label: resource.displayName, options });
      }
    }

    return groups;
  }, [allScopes.data, resourceIds, resources.data]);

  const save = useMutation({
    mutationFn: () =>
      api.clients.update(
        client.summary.id,
        buildUpdatePayload(client, {
          allowedResourceIds: resourceIds,
          allowedScopeIds: scopeIds,
        }),
      ),
    onSuccess: () => {
      message.success('资源与 Scope 已更新。');
      onSaved();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '保存失败。'),
  });

  function changeResources(next: string[]) {
    setResourceIds(next);
    const allowed = new Set(
      (allScopes.data ?? [])
        .filter((scope) => scope.resourceId === null || next.includes(scope.resourceId))
        .map((scope) => scope.id),
    );
    setScopeIds((current) => current.filter((id) => allowed.has(id)));
  }

  return (
    <Card>
      <Space direction="vertical" size={16} style={{ width: '100%' }}>
        <Alert
          type="info"
          showIcon
          message="这里配置的是管理员上限。用户或管理员实际授予的 Scope 不能超过这个范围。"
          description="一个 access token 只面向一个资源；客户端访问多个 API 时，需要按资源分别发起授权。offline_access 由“允许离线访问”开关控制。"
        />

        {(resources.data ?? []).length === 0 ? (
          <Alert
            type="warning"
            showIcon
            message="还没有业务资源"
            description={
              <span>
                先到 <Link to="/admin/resources">资源与 Scope</Link> 创建资源，才能给客户端授予业务 Scope。
              </span>
            }
          />
        ) : null}

        <div>
          <Typography.Text strong>允许的资源</Typography.Text>
          <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>
            客户端只能为选中的资源申请令牌。
          </Typography.Paragraph>
          <Select
            mode="multiple"
            allowClear
            style={{ width: '100%' }}
            placeholder="选择资源"
            value={resourceIds}
            options={resourceOptions}
            onChange={changeResources}
            loading={resources.isLoading}
          />
        </div>

        <div>
          <Typography.Text strong>允许的 Scope</Typography.Text>
          <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>
            业务 Scope 必须属于已选择的资源；平台 Scope 可直接授予。
          </Typography.Paragraph>
          <Select
            mode="multiple"
            allowClear
            style={{ width: '100%' }}
            placeholder="选择 Scope"
            value={scopeIds}
            options={scopeOptions}
            onChange={setScopeIds}
            loading={allScopes.isLoading}
          />
        </div>

        <Space>
          <Button type="primary" onClick={() => save.mutate()} loading={save.isPending}>
            保存资源与 Scope
          </Button>
          <Typography.Text type="secondary">
            当前 {resourceIds.length} 个资源，{scopeIds.length} 个 Scope。
          </Typography.Text>
        </Space>
      </Space>
    </Card>
  );
}
