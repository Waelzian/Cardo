import { useState } from 'react';
import { App as AntApp, Button, Popconfirm, Space, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { RoleInfo } from '../../api/types';
import { usePermissionCatalog, useRoles, useSession } from '../../hooks';
import { hasPermission } from '../../lib/permissions';
import RoleFormModal from '../../components/admin/roles/RoleFormModal';
import PermissionGate from '../../components/PermissionGate';
import Page from '../../components/layout/Page';
import PageHead from '../../components/layout/PageHead';
import StateView from '../../components/layout/StateView';
import { formatDateTime } from '../../lib/format';

export default function RolesPage() {
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const roles = useRoles();
  const catalog = usePermissionCatalog();
  const session = useSession();
  const canWrite = hasPermission(session.data, 'roles.write');
  const [open, setOpen] = useState(false);
  const [editing, setEditing] = useState<RoleInfo | null>(null);

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ['roles'] });
    queryClient.invalidateQueries({ queryKey: ['role-permissions'] });
  };

  const remove = useMutation({
    mutationFn: (id: string) => api.roles.remove(id),
    onSuccess: () => {
      message.success('角色已删除。');
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  const columns: ColumnsType<RoleInfo> = [
    {
      title: '角色',
      dataIndex: 'name',
      render: (value: string, record) => (
        <Space size={6}>
          <span style={{ fontWeight: 500 }}>{value}</span>
          {record.isBuiltin ? <Tag color="blue">内置</Tag> : <Tag>自定义</Tag>}
        </Space>
      ),
    },
    {
      title: '说明',
      dataIndex: 'description',
      render: (value: string | null) => <span className="text-secondary">{value ?? '—'}</span>,
    },
    {
      title: '权限数',
      dataIndex: 'permissions',
      width: 100,
      render: (value: string[]) => <span className="tabular">{value.length}</span>,
    },
    {
      title: '分配',
      width: 170,
      render: (_, record) => (
        <span className="text-secondary tabular">
          {record.userCount} 个用户 · {record.groupCount} 个组
        </span>
      ),
    },
    {
      title: '创建时间',
      dataIndex: 'createdAt',
      width: 180,
      render: (value: string) => <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>,
    },
    {
      title: '操作',
      width: 150,
      render: (_, record) => (
        <Space size={4}>
          {record.isBuiltin || canWrite ? (
            <Button
              type="link"
              size="small"
              onClick={() => {
                setEditing(record);
                setOpen(true);
              }}
            >
              {record.isBuiltin ? '查看' : '编辑'}
            </Button>
          ) : null}
          {canWrite && !record.isBuiltin ? (
            <Popconfirm
              title="删除前必须移除该角色的全部用户和用户组分配。"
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
    <Page>
      <PageHead
        title="角色与权限"
        actions={
          <>
            <Button onClick={refresh} loading={roles.isFetching}>
              刷新
            </Button>
            <PermissionGate permission="roles.write" fallback="hidden">
              <Button
                type="primary"
                loading={catalog.isLoading}
                disabled={catalog.isError}
                onClick={() => {
                  setEditing(null);
                  setOpen(true);
                }}
              >
                新建角色
              </Button>
            </PermissionGate>
          </>
        }
      />

      {roles.isLoading ? (
        <StateView kind="loading" variant="table" rows={5} />
      ) : roles.isError ? (
        <StateView kind="error" onRetry={() => roles.refetch()} />
      ) : (
        <div className="table-wrap">
          <Table
            rowKey="id"
            size="middle"
            dataSource={roles.data ?? []}
            columns={columns}
            pagination={false}
            scroll={{ x: 900 }}
            locale={{
              emptyText: (
                <StateView
                  kind="empty"
                  title="还没有角色"
                  action={
                    <PermissionGate permission="roles.write" fallback="hidden">
                      <Button
                        type="primary"
                        onClick={() => {
                          setEditing(null);
                          setOpen(true);
                        }}
                      >
                        新建角色
                      </Button>
                    </PermissionGate>
                  }
                />
              ),
            }}
          />
        </div>
      )}

      <RoleFormModal
        open={open}
        role={editing}
        catalog={catalog.data ?? []}
        catalogFailed={catalog.isError}
        onCatalogRetry={() => catalog.refetch()}
        onCancel={() => {
          setOpen(false);
          setEditing(null);
        }}
        onSaved={() => {
          setOpen(false);
          setEditing(null);
          refresh();
        }}
      />
    </Page>
  );
}
