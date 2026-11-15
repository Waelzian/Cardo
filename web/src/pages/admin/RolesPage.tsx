import { useState } from 'react';
import {
  Alert,
  App as AntApp,
  Button,
  Card,
  Popconfirm,
  Space,
  Table,
  Tag,
  Typography,
} from 'antd';
import { PlusOutlined, ReloadOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { RoleInfo } from '../../api/types';
import { usePermissionCatalog, useRoles } from '../../hooks';
import RoleFormModal from '../../components/admin/roles/RoleFormModal';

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
          <Typography.Text strong>{value}</Typography.Text>
          {record.isBuiltin ? <Tag color="blue">内置</Tag> : <Tag>自定义</Tag>}
        </Space>
      ),
    },
    {
      title: '说明',
      dataIndex: 'description',
      render: (value: string | null) => value ?? '—',
    },
    {
      title: '权限数',
      dataIndex: 'permissions',
      width: 100,
      render: (value: string[]) => value.length,
    },
    {
      title: '分配',
      width: 160,
      render: (_, record) => (
        <Typography.Text type="secondary">
          {record.userCount} 个用户 · {record.groupCount} 个组
        </Typography.Text>
      ),
    },
    {
      title: '创建时间',
      dataIndex: 'createdAt',
      width: 180,
      render: (value: string) => new Date(value).toLocaleString('zh-CN', { hour12: false }),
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
    <Space direction="vertical" size={16} style={{ width: '100%' }}>
      <Space style={{ width: '100%', justifyContent: 'space-between' }}>
        <Typography.Title level={4} style={{ margin: 0 }}>
          角色与权限
        </Typography.Title>
        <Space>
          <Button icon={<ReloadOutlined />} onClick={refresh} loading={roles.isFetching}>
            刷新
          </Button>
          <Button
            type="primary"
            icon={<PlusOutlined />}
            onClick={() => {
              setEditing(null);
              setOpen(true);
            }}
          >
            新建角色
          </Button>
        </Space>
      </Space>

      <Alert
        type="info"
        showIcon
        message="角色可分配给用户或用户组。"
        description="用户在“用户详情”中分配角色；用户组在“用户组”页面分配。内置平台管理员拥有全部权限。"
      />

      <Card styles={{ body: { padding: 0 } }}>
        <Table
          rowKey="id"
          size="middle"
          loading={roles.isLoading}
          dataSource={roles.data ?? []}
          columns={columns}
          pagination={false}
          locale={{ emptyText: '还没有角色' }}
        />
      </Card>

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
    </Space>
  );
}
