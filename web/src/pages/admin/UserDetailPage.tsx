import { useRef, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import {
  Alert,
  App as AntApp,
  Button,
  Descriptions,
  Input,
  Modal,
  Popconfirm,
  Tabs,
  Tag,
} from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { useGroups, useRoles, useSession, useUser, useUserSessions } from '../../hooks';
import type { UserStatus } from '../../api/types';
import UserProfileForm, { type UserProfileFormHandle } from '../../components/admin/UserProfileForm';
import InvitationResultModal from '../../components/InvitationResultModal';
import SessionTable from '../../components/SessionTable';
import PermissionGate from '../../components/PermissionGate';
import Page from '../../components/layout/Page';
import PageHead from '../../components/layout/PageHead';
import StateView from '../../components/layout/StateView';
import Panel from '../../components/layout/Panel';
import { formatDateTime } from '../../lib/format';
import { hasPermission } from '../../lib/permissions';

const statusMeta: Record<UserStatus, { label: string; dot: string }> = {
  pending: { label: '待激活', dot: 'warn' },
  active: { label: '已启用', dot: '' },
  disabled: { label: '已停用', dot: 'danger' },
};

export default function UserDetailPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message, modal } = AntApp.useApp();
  const user = useUser(id);
  const groups = useGroups();
  const roles = useRoles();
  const sessions = useUserSessions(id);
  const session = useSession();
  const [invitation, setInvitation] = useState<{ url: string; expiresAt: string; emailSent: boolean } | null>(null);
  const [deleteOpen, setDeleteOpen] = useState(false);
  const [deleteConfirm, setDeleteConfirm] = useState('');
  const [tab, setTab] = useState('profile');
  const [profileSaving, setProfileSaving] = useState(false);
  const profileRef = useRef<UserProfileFormHandle>(null);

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
      message.success('多因素认证已清除，该用户的会话已结束。');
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

  const confirmResetMfa = () => {
    modal.confirm({
      title: '重置多因素认证？',
      content: '会清除该用户的验证器与全部通行密钥，并结束其所有会话。',
      okText: '重置',
      cancelText: '取消',
      okButtonProps: { danger: true },
      onOk: () => resetMfa.mutateAsync().catch(() => undefined),
    });
  };

  if (user.isLoading) {
    return (
      <Page>
        <PageHead title="用户详情" backTo="/admin/users" />
        <StateView kind="loading" variant="detail" />
      </Page>
    );
  }

  if (user.isError) {
    return (
      <Page>
        <PageHead title="用户详情" backTo="/admin/users" />
        <StateView kind="error" onRetry={() => user.refetch()} />
      </Page>
    );
  }

  if (!user.data) {
    return (
      <Page>
        <PageHead title="用户详情" backTo="/admin/users" />
        <StateView
          kind="empty"
          title="用户不存在"
          action={<Button onClick={() => navigate('/admin/users')}>返回用户列表</Button>}
        />
      </Page>
    );
  }

  const detail = user.data;
  const status = statusMeta[detail.status];
  const canWrite = hasPermission(session.data, 'users.write');
  const canRevoke = hasPermission(session.data, 'sessions.revoke');

  return (
    <Page>
      <PageHead
        backTo="/admin/users"
        title={detail.displayName}
        actions={
          <>
            {detail.status === 'pending' ? (
              <PermissionGate permission="users.write" fallback="hidden">
                <Button onClick={() => resend.mutate()} loading={resend.isPending}>
                  重发邀请
                </Button>
              </PermissionGate>
            ) : null}

            <PermissionGate permission="users.write" fallback="hidden">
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
                <Button onClick={() => setStatus.mutate('active')} loading={setStatus.isPending}>
                  启用账号
                </Button>
              )}
            </PermissionGate>

            {tab === 'profile' ? (
              <PermissionGate permission="users.write" fallback="hidden">
                <Button type="primary" loading={profileSaving} onClick={() => profileRef.current?.submit()}>
                  保存
                </Button>
              </PermissionGate>
            ) : null}
          </>
        }
      />

      {detail.status === 'pending' && detail.invitationExpiresAt ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 20 }}
          message="账号待激活"
        />
      ) : null}

      <div className="detail-grid">
        <Panel flush>
          {/* key 强制在切换用户时重挂载，避免上一个用户的表单状态带进当前用户 */}
          <Tabs
            key={id}
            className="section-tabs"
            activeKey={tab}
            onChange={setTab}
            items={[
              {
                key: 'profile',
                label: '资料与权限',
                children: (
                  <UserProfileForm
                    ref={profileRef}
                    user={detail}
                    groups={groups.data ?? []}
                    roles={roles.data ?? []}
                    onSavingChange={setProfileSaving}
                  />
                ),
              },
              {
                key: 'mfa',
                label: '多因素认证',
                children: (
                  <>
                    <Descriptions column={1} size="middle" colon={false}>
                      <Descriptions.Item label="验证器">
                        <span>
                          <span className={`status-dot${detail.hasTotp ? '' : ' warn'}`} />
                          {detail.hasTotp ? '已绑定' : '未绑定'}
                        </span>
                      </Descriptions.Item>
                      <Descriptions.Item label="通行密钥">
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
                          ? `已锁定，至 ${formatDateTime(detail.lockedUntil)}`
                          : '未锁定'}
                      </Descriptions.Item>
                    </Descriptions>

                    <Alert
                      style={{ marginTop: 16 }}
                      type="warning"
                      showIcon
                      message="重置多因素认证会清除验证器与全部通行密钥，并结束该用户所有会话。"
                    />
                  </>
                ),
              },
              {
                key: 'sessions',
                label: '会话',
                children: (
                  <SessionTable
                    sessions={sessions.data ?? []}
                    loading={sessions.isLoading}
                    error={sessions.isError}
                    onRetry={() => sessions.refetch()}
                    onRevoke={canRevoke ? (sid) => revoke.mutate(sid) : undefined}
                    revoking={revoke.isPending ? revoke.variables ?? null : null}
                  />
                ),
              },
            ]}
          />
        </Panel>

        <aside className="detail-aside">
          <Panel title="账号">
            <ul className="meta-list">
              <li className="meta-row">
                <span className="meta-key">用户 ID</span>
                <span className="meta-value mono">{detail.id}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">创建时间</span>
                <span className="meta-value tabular">{formatDateTime(detail.createdAt)}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">激活时间</span>
                <span className="meta-value tabular">{formatDateTime(detail.activatedAt)}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">邮箱验证</span>
                <span className="meta-value tabular">{formatDateTime(detail.emailVerifiedAt)}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">最后登录</span>
                <span className="meta-value tabular">{formatDateTime(detail.lastLoginAt)}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">更新时间</span>
                <span className="meta-value tabular">{formatDateTime(detail.updatedAt)}</span>
              </li>
            </ul>
          </Panel>

          <PermissionGate permission="users.write" fallback="hidden">
            <Panel title="安全操作">
              <p className="text-secondary" style={{ fontSize: 13, marginBottom: 12 }}>
                重置多因素认证会清除验证器与全部通行密钥，并结束该用户所有会话。
              </p>
              <Button
                block
                onClick={confirmResetMfa}
                loading={resetMfa.isPending}
                disabled={!detail.hasTotp && detail.passkeyCount === 0}
              >
                重置多因素认证
              </Button>
            </Panel>
          </PermissionGate>

          <PermissionGate permission="users.write" fallback="hidden">
            <Panel title="危险操作">
              <p className="text-secondary" style={{ fontSize: 13, marginBottom: 12 }}>
                删除会清理该用户的凭据、通行密钥、用户组关系、邀请与全部会话，审计记录保留。
              </p>
              <Button danger block onClick={() => setDeleteOpen(true)}>
                永久删除用户
              </Button>
            </Panel>
          </PermissionGate>
        </aside>
      </div>

      <InvitationResultModal
        invitation={invitation}
        onClose={() => setInvitation(null)}
        title="邀请已重新生成"
      />

      <Modal
        title="永久删除用户"
        open={deleteOpen}
        maskClosable={false}
        okText="永久删除"
        okButtonProps={{ danger: true, disabled: deleteConfirm !== detail.userName }}
        confirmLoading={remove.isPending}
        onCancel={() => {
          setDeleteOpen(false);
          setDeleteConfirm('');
        }}
        onOk={() => remove.mutate()}
      >
        <div className="stack" style={{ gap: 12 }}>
          <span>删除会清理该用户的凭据、通行密钥、用户组关系、邀请与全部会话。审计记录保留。</span>
          <span className="text-secondary">
            请输入登录名 <span className="mono">{detail.userName}</span> 以确认。
          </span>
          <Input
            value={deleteConfirm}
            onChange={(event) => setDeleteConfirm(event.target.value)}
            placeholder={detail.userName}
          />
        </div>
      </Modal>
    </Page>
  );
}
