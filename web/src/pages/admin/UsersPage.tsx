import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { App as AntApp, Button, Form, Input, Modal, Select, Space, Switch, Table, Tag, Tooltip, Typography } from 'antd';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { CreateUserRequest, UserStatus, UserSummary } from '../../api/types';
import { useGroups, useUsers } from '../../hooks';
import InvitationResultModal from '../../components/InvitationResultModal';

interface CreateForm {
  userName: string;
  email?: string;
  displayName?: string;
  isPlatformAdmin: boolean;
  mfaRequired: 'inherit' | 'on' | 'off';
  groupIds: string[];
  sendInvitation: boolean;
}

const statusMeta: Record<UserStatus, { color: string; label: string }> = {
  pending: { color: 'gold', label: '待激活' },
  active: { color: 'green', label: '已启用' },
  disabled: { color: 'default', label: '已停用' },
};

export default function UsersPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState<string | undefined>();
  const [groupId, setGroupId] = useState<string | undefined>();
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [form] = Form.useForm<CreateForm>();
  const [invitation, setInvitation] = useState<{ url: string; expiresAt: string; emailSent: boolean } | null>(null);

  const query = useMemo(
    () => ({ search: search.trim() || undefined, status, groupId, page, pageSize: 20 }),
    [search, status, groupId, page],
  );

  const users = useUsers(query);
  const groups = useGroups();

  const createUser = useMutation({
    mutationFn: (payload: CreateUserRequest) => api.users.create(payload),
    onSuccess: (result) => {
      setCreating(false);
      form.resetFields();
      queryClient.invalidateQueries({ queryKey: ['users'] });
      queryClient.invalidateQueries({ queryKey: ['platform-info'] });
      if (result.invitation) {
        setInvitation(result.invitation);
      } else {
        message.success('用户已创建。');
      }
    },
    onError: (error) => {
      message.error(error instanceof ApiError ? error.message : '创建失败。');
    },
  });

  const columns: ColumnsType<UserSummary> = [
    {
      title: '登录名',
      dataIndex: 'userName',
      render: (_, record) => (
        <Space direction="vertical" size={0}>
          <Typography.Link onClick={() => navigate(`/admin/users/${record.id}`)}>
            {record.userName}
          </Typography.Link>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {record.displayName}
          </Typography.Text>
        </Space>
      ),
    },
    {
      title: '邮箱',
      dataIndex: 'email',
      render: (value: string | null) => value ?? '—',
    },
    {
      title: '状态',
      dataIndex: 'status',
      width: 100,
      render: (value: UserStatus) => (
        <Tag color={statusMeta[value].color}>{statusMeta[value].label}</Tag>
      ),
    },
    {
      title: '角色',
      dataIndex: 'isPlatformAdmin',
      width: 110,
      render: (value: boolean) =>
        value ? <Tag color="blue">平台管理员</Tag> : <Typography.Text type="secondary">普通用户</Typography.Text>,
    },
    {
      title: 'MFA',
      width: 130,
      render: (_, record) => {
        const factors: string[] = [];
        if (record.hasTotp) factors.push('TOTP');
        if (record.passkeyCount > 0) factors.push(`${record.passkeyCount} 个 Passkey`);
        return factors.length > 0 ? (
          <Typography.Text>{factors.join(' / ')}</Typography.Text>
        ) : (
          <Typography.Text type="secondary">未绑定</Typography.Text>
        );
      },
    },
    {
      title: '用户组',
      dataIndex: 'groups',
      render: (value: string[]) =>
        value.length > 0 ? value.map((name) => <Tag key={name}>{name}</Tag>) : '—',
    },
    {
      title: '最后登录',
      dataIndex: 'lastLoginAt',
      width: 170,
      render: (value: string | null) =>
        value ? new Date(value).toLocaleString('zh-CN', { hour12: false }) : '—',
    },
  ];

  async function handleCreate(values: CreateForm) {
    await createUser.mutateAsync({
      userName: values.userName,
      email: values.email?.trim() || null,
      displayName: values.displayName?.trim() || null,
      isPlatformAdmin: values.isPlatformAdmin,
      mfaRequired: values.mfaRequired === 'inherit' ? null : values.mfaRequired === 'on',
      groupIds: values.groupIds ?? [],
      sendInvitation: values.sendInvitation,
    });
  }

  return (
    <Space direction="vertical" size={16} style={{ width: '100%' }}>
      <Space style={{ width: '100%', justifyContent: 'space-between' }} align="center">
        <Typography.Title level={4} style={{ margin: 0 }}>
          用户
        </Typography.Title>
        <Space>
          <Button icon={<ReloadOutlined />} onClick={() => users.refetch()} loading={users.isFetching}>
            刷新
          </Button>
          <Button
            type="primary"
            icon={<PlusOutlined />}
            onClick={() => {
              form.setFieldsValue({
                isPlatformAdmin: false,
                mfaRequired: 'inherit',
                groupIds: [],
                sendInvitation: true,
              });
              setCreating(true);
            }}
          >
            新建用户
          </Button>
        </Space>
      </Space>

      <Space wrap>
        <Input
          allowClear
          prefix={<SearchOutlined />}
          placeholder="搜索登录名、显示名称或邮箱"
          style={{ width: 260 }}
          value={search}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
        />
        <Select
          allowClear
          placeholder="全部状态"
          style={{ width: 140 }}
          value={status}
          onChange={(value) => {
            setStatus(value);
            setPage(1);
          }}
          options={[
            { value: 'pending', label: '待激活' },
            { value: 'active', label: '已启用' },
            { value: 'disabled', label: '已停用' },
          ]}
        />
        <Select
          allowClear
          placeholder="全部用户组"
          style={{ width: 180 }}
          value={groupId}
          onChange={(value) => {
            setGroupId(value);
            setPage(1);
          }}
          options={(groups.data ?? []).map((group) => ({ value: group.id, label: group.name }))}
        />
      </Space>

      <Table
        rowKey="id"
        size="middle"
        loading={users.isLoading}
        dataSource={users.data?.items ?? []}
        columns={columns}
        pagination={{
          current: page,
          pageSize: 20,
          total: users.data?.total ?? 0,
          showSizeChanger: false,
          onChange: setPage,
          showTotal: (total) => `共 ${total} 个用户`,
        }}
      />

      <Modal
        title="新建用户"
        open={creating}
        onCancel={() => setCreating(false)}
        onOk={() => form.submit()}
        okText="创建并生成邀请"
        confirmLoading={createUser.isPending}
        destroyOnHidden
      >
        <Form form={form} layout="vertical" onFinish={handleCreate} requiredMark={false}>
          <Form.Item
            name="userName"
            label="登录名"
            rules={[
              { required: true, message: '请输入登录名。' },
              { min: 3, max: 64, message: '登录名长度需在 3 到 64 个字符之间。' },
              {
                pattern: /^[A-Za-z0-9._-]+$/,
                message: '只能包含字母、数字、点、下划线和连字符。',
              },
            ]}
          >
            <Input placeholder="登录名" autoFocus />
          </Form.Item>

          <Form.Item name="displayName" label="显示名称">
            <Input placeholder="显示名称" />
          </Form.Item>

          <Form.Item name="email" label="邮箱" extra="填写后可直接把邀请发送到该邮箱。">
            <Input placeholder="you@example.com" />
          </Form.Item>

          <Form.Item name="groupIds" label="用户组">
            <Select
              mode="multiple"
              allowClear
              placeholder="可选"
              options={(groups.data ?? []).map((group) => ({ value: group.id, label: group.name }))}
            />
          </Form.Item>

          <Space size={24} wrap>
            <Form.Item name="isPlatformAdmin" label="平台管理员" valuePropName="checked">
              <Switch />
            </Form.Item>

            <Form.Item name="sendInvitation" label="发送邀请邮件" valuePropName="checked">
              <Switch />
            </Form.Item>
          </Space>

          <Form.Item name="mfaRequired" label="多因素认证">
            <Select
              options={[
                { value: 'inherit', label: '跟随平台策略' },
                { value: 'on', label: '强制要求' },
                { value: 'off', label: '不要求' },
              ]}
            />
          </Form.Item>
        </Form>
      </Modal>

      <InvitationResultModal
        invitation={invitation}
        onClose={() => setInvitation(null)}
        title="用户已创建，邀请链接已生成"
      />
    </Space>
  );
}
