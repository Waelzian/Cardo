import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { Alert, App as AntApp, Button, Select, Space, Typography } from 'antd';
import { useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { ClientDetail } from '../../../api/types';
import { useAllScopes, useResources, useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import { buildUpdatePayload } from './clientPayload';
import Panel from '../../layout/Panel';
import PermissionGate from '../../PermissionGate';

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
  const session = useSession();
  const readOnly = !hasPermission(session.data, 'clients.write');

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
        label: '平台身份授权范围',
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
      message.success('资源与授权范围已更新。');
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
    <Panel title="授权范围">
      <Space direction="vertical" size={16} style={{ width: '100%' }}>
        <Alert
          type="info"
          showIcon
          message="这里配置的是管理员上限。用户或管理员实际授予的授权范围不能超过这个范围。"
        />

        {client.warnings.length > 0 ? (
          <Alert
            type="warning"
            showIcon
            message="部分资源没有任何业务授权范围"
            description={
              <ul style={{ margin: 0, paddingInlineStart: 18 }}>
                {client.warnings.map((warning) => (
                  <li key={warning}>{warning}</li>
                ))}
              </ul>
            }
          />
        ) : null}

        {(resources.data ?? []).length === 0 ? (
          <Alert
            type="warning"
            showIcon
            message="还没有业务资源"
          />
        ) : null}

        <div>
          <Typography.Text strong>允许的资源</Typography.Text>
          <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>
            应用只能为选中的资源申请令牌。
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
            disabled={readOnly}
          />
        </div>

        <div>
          <Typography.Text strong>允许的授权范围</Typography.Text>
          <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>
            业务授权范围必须属于已选择的资源；平台授权范围可直接授予。
          </Typography.Paragraph>
          <Select
            mode="multiple"
            allowClear
            style={{ width: '100%' }}
            placeholder="选择授权范围"
            value={scopeIds}
            options={scopeOptions}
            onChange={setScopeIds}
            loading={allScopes.isLoading}
            disabled={readOnly}
          />
        </div>

        <Space>
          <PermissionGate permission="clients.write" fallback="hidden">
            <Button type="primary" onClick={() => save.mutate()} loading={save.isPending}>
              保存资源与授权范围
            </Button>
          </PermissionGate>
          <Typography.Text type="secondary">
            当前 {resourceIds.length} 个资源，{scopeIds.length} 个授权范围。
          </Typography.Text>
        </Space>
      </Space>
    </Panel>
  );
}
