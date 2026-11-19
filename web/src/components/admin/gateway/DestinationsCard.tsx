import { useState } from 'react';
import { App as AntApp, Button, Popconfirm, Space, Table } from 'antd';
import { PlusOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { GatewayClusterDetail, GatewayDestination } from '../../../api/types';
import { useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import { notifyGatewayApply } from '../../../lib/gateway';
import { formatDateTime } from '../../../lib/format';
import Panel from '../../layout/Panel';
import PermissionGate from '../../PermissionGate';
import DestinationEditorModal from './DestinationEditorModal';

export default function DestinationsCard({ cluster }: { cluster: GatewayClusterDetail }) {
  const { message } = AntApp.useApp();
  const session = useSession();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(session.data, 'gateway.write');
  const [open, setOpen] = useState(false);
  const [editing, setEditing] = useState<GatewayDestination | null>(null);

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ['gateway-cluster', cluster.summary.id] });
    queryClient.invalidateQueries({ queryKey: ['gateway-clusters'] });
    queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
  };

  const remove = useMutation({
    mutationFn: (id: string) => api.gateway.clusters.removeDestination(id),
    onSuccess: (result) => {
      notifyGatewayApply(message, result.apply);
      invalidate();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  const columns: ColumnsType<GatewayDestination> = [
    {
      title: '名称',
      dataIndex: 'name',
      render: (value: string) => <span className="cell-main cell-mono">{value}</span>,
    },
    {
      title: '地址',
      dataIndex: 'address',
      render: (value: string) => <span className="cell-mono">{value}</span>,
    },
    {
      title: 'Host 覆盖',
      dataIndex: 'host',
      width: 180,
      render: (value: string | null) =>
        value ? <span className="cell-mono">{value}</span> : <span className="text-secondary">—</span>,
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
      title: '更新时间',
      dataIndex: 'updatedAt',
      width: 180,
      render: (value: string) => (
        <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>
      ),
    },
    ...(canWrite
      ? [
          {
            title: '操作',
            width: 130,
            render: (_: unknown, record: GatewayDestination) => (
              <Space size={4}>
                <Button
                  type="link"
                  size="small"
                  onClick={() => {
                    setEditing(record);
                    setOpen(true);
                  }}
                >
                  编辑
                </Button>
                <Popconfirm
                  title="集群被路由引用时，不能移除最后一个启用中的目标实例。"
                  okText="删除"
                  cancelText="取消"
                  onConfirm={() => remove.mutate(record.id)}
                >
                  <Button type="link" size="small" danger>
                    删除
                  </Button>
                </Popconfirm>
              </Space>
            ),
          },
        ]
      : []),
  ];

  return (
    <Panel
      title="目标实例"
      extra={
        <PermissionGate permission="gateway.write" fallback="hidden">
          <Button
            size="small"
            icon={<PlusOutlined />}
            onClick={() => {
              setEditing(null);
              setOpen(true);
            }}
          >
            新建目标实例
          </Button>
        </PermissionGate>
      }
    >
      <Table
        rowKey="id"
        size="middle"
        dataSource={cluster.destinations}
        columns={columns}
        pagination={false}
        scroll={{ x: 900 }}
        locale={{ emptyText: '还没有目标实例；被路由引用前至少需要一个启用实例。' }}
      />

      <DestinationEditorModal
        open={open}
        clusterId={cluster.summary.id}
        destination={editing}
        onClose={() => setOpen(false)}
        onSaved={() => {
          setOpen(false);
          invalidate();
        }}
      />
    </Panel>
  );
}
