import { useState } from 'react';
import { App as AntApp, Button, Popconfirm, Space, Table, Tag } from 'antd';
import { PlusOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type {
  GatewayApplicationDetail,
  GatewayClusterSummary,
  GatewayRoute,
} from '../../../api/types';
import { useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import {
  notifyGatewayApply,
  PROTECTION_LABELS,
  PROTECTION_TAG_COLORS,
  routeMatchText,
} from '../../../lib/gateway';
import Panel from '../../layout/Panel';
import PermissionGate from '../../PermissionGate';
import RouteEditorDrawer from './RouteEditorDrawer';

export default function RoutesCard({
  application,
  clusters,
}: {
  application: GatewayApplicationDetail;
  clusters: GatewayClusterSummary[];
}) {
  const { message } = AntApp.useApp();
  const session = useSession();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(session.data, 'gateway.write');
  const [open, setOpen] = useState(false);
  const [editing, setEditing] = useState<GatewayRoute | null>(null);

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ['gateway-application', application.summary.id] });
    queryClient.invalidateQueries({ queryKey: ['gateway-applications'] });
    queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
    queryClient.invalidateQueries({ queryKey: ['gateway-clusters'] });
  };

  const remove = useMutation({
    mutationFn: (id: string) => api.gateway.routes.remove(id),
    onSuccess: (result) => {
      notifyGatewayApply(message, result.apply);
      invalidate();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  const startCreate = () => {
    setEditing(null);
    setOpen(true);
  };

  const startEdit = (route: GatewayRoute) => {
    setEditing(route);
    setOpen(true);
  };

  const columns: ColumnsType<GatewayRoute> = [
    {
      title: '路由',
      dataIndex: 'displayName',
      render: (value: string, record) => (
        <div>
          <div className="cell-main">{value}</div>
          <div className="cell-sub cell-mono">{record.name}</div>
        </div>
      ),
    },
    {
      title: '匹配',
      width: 240,
      render: (_, record) => <span className="cell-mono">{routeMatchText(record)}</span>,
    },
    {
      title: '集群',
      width: 160,
      render: (_, record) => <span className="cell-sub">{record.clusterDisplayName}</span>,
    },
    {
      title: '保护类型',
      dataIndex: 'protection',
      width: 110,
      render: (value: GatewayRoute['protection']) => (
        <Tag color={PROTECTION_TAG_COLORS[value]}>{PROTECTION_LABELS[value]}</Tag>
      ),
    },
    {
      title: '必需范围',
      width: 160,
      render: (_, record) =>
        record.requiredScopes.length > 0 ? (
          <span className="cell-mono">{record.requiredScopes.join(' ')}</span>
        ) : (
          <span className="text-secondary">—</span>
        ),
    },
    {
      title: '状态',
      dataIndex: 'enabled',
      width: 90,
      render: (value: boolean) => (
        <span className="nowrap">
          <span className={value ? 'status-dot' : 'status-dot danger'} />
          {value ? '启用' : '停用'}
        </span>
      ),
    },
    {
      title: '操作',
      width: 130,
      render: (_, record) => (
        <Space size={4}>
          <Button type="link" size="small" onClick={() => startEdit(record)}>
            {canWrite ? '编辑' : '查看'}
          </Button>
          {canWrite ? (
            <Popconfirm
              title="删除后该路径立即停止转发。"
              okText="删除"
              cancelText="取消"
              onConfirm={() => remove.mutate(record.id)}
            >
              <Button type="link" size="small" danger>
                删除
              </Button>
            </Popconfirm>
          ) : null}
        </Space>
      ),
    },
  ];

  return (
    <Panel
      title="路由"
      extra={
        <PermissionGate permission="gateway.write" fallback="hidden">
          <Button size="small" icon={<PlusOutlined />} onClick={startCreate}>
            新建路由
          </Button>
        </PermissionGate>
      }
    >
      <Table
        rowKey="id"
        size="middle"
        dataSource={application.routes}
        columns={columns}
        pagination={false}
        scroll={{ x: 980 }}
        locale={{ emptyText: '还没有路由。' }}
      />

      <RouteEditorDrawer
        open={open}
        applicationId={application.summary.id}
        route={editing}
        clusters={clusters}
        onClose={() => setOpen(false)}
        onSaved={() => {
          setOpen(false);
          invalidate();
        }}
      />
    </Panel>
  );
}
