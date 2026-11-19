import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { App as AntApp, Button, Input, Select, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { InvitationInfo, UserStatus, UserSummary } from '../../api/types';
import { useGroups, useRoles, useUsers } from '../../hooks';
import { useDebouncedValue } from '../../hooks/useDebouncedValue';
import CreateUserModal from '../../components/admin/users/CreateUserModal';
import InvitationResultModal from '../../components/InvitationResultModal';
import PermissionGate from '../../components/PermissionGate';
import Page from '../../components/layout/Page';
import PageHead from '../../components/layout/PageHead';
import StateView from '../../components/layout/StateView';
import { formatDateTime } from '../../lib/format';
import { userStatusMeta as statusMeta } from '../../lib/userStatus';

export default function UsersPage() {
  const navigate = useNavigate();
  const { message } = AntApp.useApp();
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState<string | undefined>();
  const [groupId, setGroupId] = useState<string | undefined>();
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [invitation, setInvitation] = useState<InvitationInfo | null>(null);
  const debouncedSearch = useDebouncedValue(search);

  const query = useMemo(
    () => ({ search: debouncedSearch.trim() || undefined, status, groupId, page, pageSize: 20 }),
    [debouncedSearch, status, groupId, page],
  );

  const users = useUsers(query);
  const groups = useGroups();
  const roles = useRoles();
  const filtered = Boolean(debouncedSearch.trim() || status !== undefined || groupId !== undefined);

  const clearFilters = () => {
    setSearch('');
    setStatus(undefined);
    setGroupId(undefined);
    setPage(1);
  };

  const columns: ColumnsType<UserSummary> = [
    {
      title: '登录名',
      dataIndex: 'userName',
      render: (value: string, record) => (
        <div>
          <a
            className="cell-main"
            href={`/admin/users/${record.id}`}
            onClick={(event) => {
              event.preventDefault();
              navigate(`/admin/users/${record.id}`);
            }}
          >
            {value}
          </a>
          <div className="cell-sub">{record.displayName}</div>
        </div>
      ),
    },
    {
      title: '邮箱',
      dataIndex: 'email',
      render: (value: string | null) => <span className="text-secondary">{value ?? '—'}</span>,
    },
    {
      title: '状态',
      dataIndex: 'status',
      width: 100,
      render: (value: UserStatus) => (
        <span className="nowrap">
          <span className={`status-dot ${statusMeta[value].dot}`} />
          {statusMeta[value].label}
        </span>
      ),
    },
    {
      title: '多因素认证',
      width: 170,
      render: (_, record) => {
        const factors: string[] = [];
        if (record.hasTotp) {
          factors.push('验证器');
        }
        if (record.passkeyCount > 0) {
          factors.push(`通行密钥 × ${record.passkeyCount}`);
        }
        return factors.length > 0 ? (
          <span>{factors.join(' / ')}</span>
        ) : (
          <span className="text-tertiary">未绑定</span>
        );
      },
    },
    {
      title: '用户组',
      dataIndex: 'groups',
      render: (value: string[]) =>
        value.length > 0 ? (
          value.map((name) => <Tag key={name}>{name}</Tag>)
        ) : (
          <span className="text-tertiary">—</span>
        ),
    },
    {
      title: '最后登录',
      dataIndex: 'lastLoginAt',
      width: 170,
      render: (value: string | null) => (
        <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>
      ),
    },
  ];

  return (
    <Page>
      <PageHead
        title="用户"
        actions={
          <>
            <Button onClick={() => users.refetch()} loading={users.isFetching}>
              刷新
            </Button>
            <PermissionGate permission="users.write" fallback="hidden">
              <Button type="primary" onClick={() => setCreating(true)}>
                新建用户
              </Button>
            </PermissionGate>
          </>
        }
      />

      <div className="filters">
        <Input
          allowClear
          placeholder="搜索登录名、显示名称或邮箱"
          style={{ width: 280 }}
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
        <span className="filter-count">{users.data?.total ?? 0} 个用户</span>
      </div>

      {users.isLoading ? (
        <StateView kind="loading" variant="table" />
      ) : users.isError ? (
        <StateView kind="error" onRetry={() => users.refetch()} />
      ) : (
        <div className="table-wrap">
          <Table
            rowKey="id"
            size="middle"
            dataSource={users.data?.items ?? []}
            columns={columns}
            scroll={{ x: 960 }}
            locale={{
              emptyText:
                filtered && !users.isLoading ? (
                  <StateView
                    kind="empty"
                    title="没有匹配的用户"
                    action={<Button onClick={clearFilters}>清除筛选</Button>}
                  />
                ) : (
                  <StateView
                    kind="empty"
                    title="还没有用户"
                    action={
                      <PermissionGate permission="users.write" fallback="hidden">
                        <Button type="primary" onClick={() => setCreating(true)}>
                          新建用户
                        </Button>
                      </PermissionGate>
                    }
                  />
                ),
            }}
            pagination={{
              current: page,
              pageSize: 20,
              total: users.data?.total ?? 0,
              showSizeChanger: false,
              onChange: setPage,
              showTotal: (total) => `共 ${total} 个用户`,
            }}
          />
        </div>
      )}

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
    </Page>
  );
}
