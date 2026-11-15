import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import {
  Alert,
  App as AntApp,
  Button,
  Card,
  Descriptions,
  Empty,
  Input,
  Modal,
  Popconfirm,
  Space,
  Spin,
  Tabs,
  Tag,
  Typography,
} from 'antd';
import { ArrowLeftOutlined, DeleteOutlined, SafetyOutlined } from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { useGroups, useRoles, useUser, useUserSessions } from '../../hooks';
import type { UserStatus } from '../../api/types';
import UserProfileForm from '../../components/admin/UserProfileForm';
import InvitationResultModal from '../../components/InvitationResultModal';
import SessionTable from '../../components/SessionTable';

const statusMeta: Record<UserStatus, { color: string; label: string }> = {
  pending: { color: 'gold', label: '待激活' },
  active: { color: 'green', label: '已启用' },
  disabled: { color: 'default', label: '已停用' },
};

function formatDate(value: string | null | undefined) {
  return value ? new Date(value).toLocaleString('zh-CN', { hour12: false }) : '—';
}

export default function UserDetailPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const user = useUser(id);
  const groups = useGroups();
  const roles = useRoles();
  const sessions = useUserSessions(id);
  const [invitation, setInvitation] = useState<{ url: string; expiresAt: string; emailSent: boolean } | null>(null);
  const [deleteOpen, setDeleteOpen] = useState(false);
  const [deleteConfirm, setDeleteConfirm] = useState('');

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ['user', id] });
    queryClient.invalidateQueries({ queryKey: ['users'] });
    queryClient.invalidateQueries({ queryKey: ['user-sessions', id] });
  };

  const setStatus = useMutation({
    mutationFn: (status: 'active' | 'disabled') => api.users.setStatus(id!, status),
    onSuccess: (_data, status) => {
      message.success(status === 'disabled' ? '账号已停用，会话已清理。' : '账号已启用。');
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '操作失败。'),
  });

  const resetMfa = useMutation({
    mutationFn: () => api.users.resetMfa(id!),
    onSuccess: () => {
      message.success('MFA 绑定已清除，该用户的会话已结束。');
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '操作失败。'),
  });

  const resend = useMutation({
    mutationFn: () => api.users.resendInvitation(id!),
    onSuccess: (data) => {
      setInvitation(data);
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '重发失败。'),
  });

  const remove = useMutation({
    mutationFn: () => api.users.remove(id!),
    onSuccess: () => {
      message.success('用户已永久删除。');
      navigate('/admin/users', { replace: true });
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  const revoke = useMutation({
    mutationFn: (sid: string) => api.users.revokeSession(id!, sid),
    onSuccess: () => {
      message.success('会话已结束。');
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '操作失败。'),
  });

  if (user.isLoading) {
    return (
      <div style={{ padding: 48, textAlign: 'center' }}>
        <Spin />
      </div>
    );
  }

  if (!user.data) {
    return <Empty description="用户不存在" />;
  }

  const detail = user.data;
  const status = statusMeta[detail.status];

  return (
    <Space direction="vertical" size={16} style={{ width: '100%' }}>
      <Space style={{ width: '100%', justifyContent: 'space-between' }} align="center" wrap>
        <Space align="center">
          <Button type="text" icon={<ArrowLeftOutlined />} onClick={() => navigate('/admin/users')} />
          <Typography.Title level={4} style={{ margin: 0 }}>
            {detail.displayName}
          </Typography.Title>
          <Typography.Text type="secondary">{detail.userName}</Typography.Text>
          <Tag color={status.color}>{status.label}</Tag>
          {detail.roles.map((role) => (
            <Tag key={role.id} color={role.isBuiltin ? 'blue' : 'default'}>
              {role.name}
            </Tag>
          ))}
        </Space>

        <Space wrap>
          {detail.status === 'pending' ? (
            <Button onClick={() => resend.mutate()} loading={resend.isPending}>
              重发邀请
            </Button>
          ) : null}

          {detail.status === 'active' ? (
            <Popconfirm
              title="停用后该用户的所有会话会立即失效。"
              okText="停用"
              cancelText="取消"
              onConfirm={() => setStatus.mutate('disabled')}
            >
              <Button danger loading={setStatus.isPending}>
                停用账号
              </Button>
            </Popconfirm>
          ) : (
            <Button type="primary" ghost onClick={() => setStatus.mutate('active')} loading={setStatus.isPending}>
              启用账号
            </Button>
          )}

          <Button
            icon={<SafetyOutlined />}
            onClick={() => resetMfa.mutate()}
            loading={resetMfa.isPending}
            disabled={!detail.hasTotp && detail.passkeyCount === 0}
          >
            重置 MFA
          </Button>

          <Button danger icon={<DeleteOutlined />} onClick={() => setDeleteOpen(true)}>
            删除
          </Button>
        </Space>
      </Space>

      {detail.status === 'pending' && detail.invitationExpiresAt ? (
        <Alert
          type="info"
          showIcon
          message="账号待激活"
          description={`邀请链接有效期至 ${formatDate(detail.invitationExpiresAt)}。重发邀请会让旧链接失效。`}
        />
      ) : null}

      <Tabs
        items={[
          {
            key: 'profile',
            label: '资料与权限',
            children: (
              <Card>
                <UserProfileForm
                  user={detail}
                  groups={groups.data ?? []}
                  roles={roles.data ?? []}
                />
              </Card>
            ),
          },
          {
            key: 'mfa',
            label: 'MFA',
            children: (
              <Card>
                <Descriptions column={1} bordered size="middle">
                  <Descriptions.Item label="TOTP">
                    {detail.hasTotp ? <Tag color="green">已绑定</Tag> : <Tag>未绑定</Tag>}
                  </Descriptions.Item>
                  <Descriptions.Item label="Passkey">
                    {detail.passkeyCount > 0 ? `${detail.passkeyCount} 个` : '未绑定'}
                  </Descriptions.Item>
                  <Descriptions.Item label="要求">
                    {detail.mfaRequired === null
                      ? '跟随平台策略'
                      : detail.mfaRequired
                        ? '强制要求'
                        : '不要求'}
                  </Descriptions.Item>
                  <Descriptions.Item label="失败锁定">
                    {detail.isLocked
                      ? `已锁定，至 ${formatDate(detail.lockedUntil)}`
                      : '未锁定'}
                  </Descriptions.Item>
                </Descriptions>

                <Alert
                  style={{ marginTop: 16 }}
                  type="warning"
                  showIcon
                  message="重置 MFA 会清除 TOTP 与全部 Passkey，并结束该用户所有会话。"
                />
              </Card>
            ),
          },
          {
            key: 'sessions',
            label: '会话',
            children: (
              <Card>
                <SessionTable
                  sessions={sessions.data ?? []}
                  loading={sessions.isLoading}
                  onRevoke={(sid) => revoke.mutate(sid)}
                  revoking={revoke.isPending ? revoke.variables ?? null : null}
                />
              </Card>
            ),
          },
          {
            key: 'meta',
            label: '账号信息',
            children: (
              <Card>
                <Descriptions column={2} bordered size="middle">
                  <Descriptions.Item label="用户 ID" span={2}>
                    {detail.id}
                  </Descriptions.Item>
                  <Descriptions.Item label="创建时间">{formatDate(detail.createdAt)}</Descriptions.Item>
                  <Descriptions.Item label="激活时间">{formatDate(detail.activatedAt)}</Descriptions.Item>
                  <Descriptions.Item label="邮箱验证">{formatDate(detail.emailVerifiedAt)}</Descriptions.Item>
                  <Descriptions.Item label="最后登录">{formatDate(detail.lastLoginAt)}</Descriptions.Item>
                  <Descriptions.Item label="更新时间">{formatDate(detail.updatedAt)}</Descriptions.Item>
                </Descriptions>
              </Card>
            ),
          },
        ]}
      />

      <InvitationResultModal
        invitation={invitation}
        onClose={() => setInvitation(null)}
        title="邀请已重新生成"
      />

      <Modal
        title="永久删除用户"
        open={deleteOpen}
        okText="永久删除"
        okButtonProps={{ danger: true, disabled: deleteConfirm !== detail.userName }}
        confirmLoading={remove.isPending}
        onCancel={() => {
          setDeleteOpen(false);
          setDeleteConfirm('');
        }}
        onOk={() => remove.mutate()}
      >
        <Space direction="vertical" size={12} style={{ width: '100%' }}>
          <Typography.Text>
            删除会清理该用户的凭据、Passkey、用户组关系、邀请与全部会话。审计记录保留。
          </Typography.Text>
          <Typography.Text type="secondary">
            请输入登录名 <Typography.Text code>{detail.userName}</Typography.Text> 以确认。
          </Typography.Text>
          <Input
            value={deleteConfirm}
            onChange={(event) => setDeleteConfirm(event.target.value)}
            placeholder={detail.userName}
          />
        </Space>
      </Modal>
    </Space>
  );
}
