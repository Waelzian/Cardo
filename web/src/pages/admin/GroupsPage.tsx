import { useState } from 'react';
import { App as AntApp, Button, Card, Form, Input, Modal, Popconfirm, Space, Table, Typography } from 'antd';
import { PlusOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { Group } from '../../api/types';
import { useGroups, useRoles } from '../../hooks';
import GroupRolesModal from '../../components/admin/groups/GroupRolesModal';

interface GroupForm {
  name: string;
  description?: string;
}

export default function GroupsPage() {
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const groups = useGroups();
  const roles = useRoles();
  const [editing, setEditing] = useState<Group | null>(null);
  const [rolesFor, setRolesFor] = useState<Group | null>(null);
  const [creating, setCreating] = useState(false);
  const [form] = Form.useForm<GroupForm>();

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ['groups'] });
    queryClient.invalidateQueries({ queryKey: ['users'] });
  };

  const create = useMutation({
    mutationFn: (values: GroupForm) => api.groups.create(values.name, values.description?.trim() || null),
    onSuccess: () => {
      message.success('用户组已创建。');
      setCreating(false);
      form.resetFields();
      invalidate();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '创建失败。'),
  });

  const update = useMutation({
    mutationFn: (values: GroupForm) =>
      api.groups.update(editing!.id, values.name, values.description?.trim() || null),
    onSuccess: () => {
      message.success('用户组已更新。');
      setEditing(null);
      invalidate();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '保存失败。'),
  });

  const remove = useMutation({
    mutationFn: (id: string) => api.groups.remove(id),
    onSuccess: () => {
      message.success('用户组已删除。');
      invalidate();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  const columns: ColumnsType<Group> = [
    { title: '组名', dataIndex: 'name' },
    {
      title: '描述',
      dataIndex: 'description',
      render: (value: string | null) => value ?? '—',
    },
    { title: '成员数', dataIndex: 'memberCount', width: 100 },
    {
      title: '创建时间',
      dataIndex: 'createdAt',
      width: 180,
      render: (value: string) => new Date(value).toLocaleString('zh-CN', { hour12: false }),
    },
    {
      title: '操作',
      width: 220,
      render: (_, record) => (
        <Space size={4}>
          <Button type="link" size="small" onClick={() => setRolesFor(record)}>
            角色
          </Button>
          <Button
            type="link"
            size="small"
            onClick={() => {
              form.setFieldsValue({ name: record.name, description: record.description ?? undefined });
              setEditing(record);
            }}
          >
            编辑
          </Button>
          <Popconfirm
            title="删除用户组会同时移除其成员关系，不影响用户本身。"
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
  ];

  return (
    <Space direction="vertical" size={16} style={{ width: '100%' }}>
      <Space style={{ width: '100%', justifyContent: 'space-between' }}>
        <Typography.Title level={4} style={{ margin: 0 }}>
          用户组
        </Typography.Title>
        <Button
          type="primary"
          icon={<PlusOutlined />}
          onClick={() => {
            form.resetFields();
            setCreating(true);
          }}
        >
          新建用户组
        </Button>
      </Space>

      <Card styles={{ body: { padding: 0 } }}>
        <Table
          rowKey="id"
          size="middle"
          loading={groups.isLoading}
          dataSource={groups.data ?? []}
          columns={columns}
          pagination={false}
          locale={{ emptyText: '还没有用户组' }}
        />
      </Card>

      <Modal
        title={editing ? '编辑用户组' : '新建用户组'}
        open={creating || Boolean(editing)}
        onCancel={() => {
          setCreating(false);
          setEditing(null);
        }}
        onOk={() => form.submit()}
        okText="保存"
        confirmLoading={create.isPending || update.isPending}
        destroyOnHidden
      >
        <Form
          form={form}
          layout="vertical"
          onFinish={(values) => (editing ? update.mutate(values) : create.mutate(values))}
          requiredMark={false}
        >
          <Form.Item
            name="name"
            label="组名"
            rules={[{ required: true, message: '请输入组名。' }, { max: 64 }]}
          >
            <Input autoFocus />
          </Form.Item>
          <Form.Item name="description" label="描述">
            <Input.TextArea rows={2} maxLength={256} showCount />
          </Form.Item>
        </Form>
      </Modal>

      <GroupRolesModal
        open={Boolean(rolesFor)}
        group={rolesFor}
        roles={roles.data ?? []}
        onCancel={() => setRolesFor(null)}
        onSaved={() => setRolesFor(null)}
      />
    </Space>
  );
}
