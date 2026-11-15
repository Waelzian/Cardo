import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { App as AntApp, Button, Input, Select, Space, Table, Tag, Typography } from 'antd';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import type { InvitationInfo, UserStatus, UserSummary } from '../../api/types';
import { useGroups, useRoles, useUsers } from '../../hooks';
import CreateUserModal from '../../components/admin/users/CreateUserModal';
import InvitationResultModal from '../../components/InvitationResultModal';

const statusMeta: Record<UserStatus, { color: string; label: string }> = {
  pending: { color: 'gold', label: '待激活' },
  active: { color: 'green', label: '已启用' },
  disabled: { color: 'default', label: '已停用' },
};

export default function UsersPage() {
  const navigate = useNavigate();
  const { message } = AntApp.useApp();
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState<string | undefined>();
  const [groupId, setGroupId] = useState<string | undefined>();
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [invitation, setInvitation] = useState<InvitationInfo | null>(null);

  const query = useMemo(
    () => ({ search: search.trim() || undefined, status, groupId, page, pageSize: 20 }),
    [search, status, groupId, page],
  );

  const users = useUsers(query);
  const groups = useGroups();
  const roles = useRoles();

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
      title: '直接角色',
      dataIndex: 'roles',
      width: 180,
      render: (_, record) =>
        record.roles.length > 0 ? (
          record.roles.map((role) => (
            <Tag key={role.id} color={role.isBuiltin ? 'blue' : 'default'}>
              {role.name}
            </Tag>
          ))
        ) : (
          <Typography.Text type="secondary">普通用户</Typography.Text>
        ),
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
          <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>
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

      <CreateUserModal
        open={creating}
        groups={groups.data ?? []}
        roles={roles.data ?? []}
        onCancel={() => setCreating(false)}
        onCreated={(result) => {
          setCreating(false);
          if (result) {
            setInvitation(result);
          } else {
            message.success('用户已创建。');
          }
        }}
      />

      <InvitationResultModal
        invitation={invitation}
        onClose={() => setInvitation(null)}
        title="用户已创建，邀请链接已生成"
      />
    </Space>
  );
}
