import { useState } from 'react';
import { Alert, App as AntApp, Button, Popconfirm, Space, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { RoleInfo } from '../../api/types';
import { usePermissionCatalog, useRoles } from '../../hooks';
import RoleFormModal from '../../components/admin/roles/RoleFormModal';
import Page from '../../components/layout/Page';
import StationHead from '../../components/layout/StationHead';
import StateView from '../../components/layout/StateView';
import { formatDateTime } from '../../lib/format';

export default function RolesPage() {
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const roles = useRoles();
  const catalog = usePermissionCatalog();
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
          {record.isBuiltin ? null : (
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
          )}
        </Space>
      ),
    },
  ];

  return (
    <Page>
      <StationHead
        title="角色与权限"
        code="C-06"
        description={`共 ${roles.data?.length ?? 0} 个角色。`}
        actions={
          <>
            <Button onClick={refresh} loading={roles.isFetching}>
              刷新
            </Button>
            <Button
              type="primary"
              onClick={() => {
                setEditing(null);
                setOpen(true);
              }}
            >
              新建角色
            </Button>
          </>
        }
      />

      <Alert
        type="info"
        showIcon
        style={{ margin: '0 0 16px' }}
        message="角色可以分给人，也可以分给组。"
        description="在用户的详情页分配给人，在用户组页面分配给整组。内置的平台管理员拥有全部权限。"
      />

      {roles.isLoading ? (
        <StateView kind="loading" rows={5} columns={5} />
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
                  description="创建角色并勾选权限后，就能分给人或组。"
                  action={
                    <Button
                      type="primary"
                      onClick={() => {
                        setEditing(null);
                        setOpen(true);
                      }}
                    >
                      新建角色
                    </Button>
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
