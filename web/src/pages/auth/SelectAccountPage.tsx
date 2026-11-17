import { useMemo } from 'react';
import { App as AntApp, Button } from 'antd';
import { LockOutlined } from '@ant-design/icons';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { BrowserAccount } from '../../api/types';
import AuthShell from '../../components/layout/AuthShell';
import StateView from '../../components/layout/StateView';
import { useAccounts } from '../../hooks';
import { userHome } from '../../lib/permissions';
import { announceSessionChange } from '../../lib/sessionChannel';

const GUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** prompt=select_account 的落点；不带 request_id 时兼作已保存账号的管理页。 */
export default function SelectAccountPage() {
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const accounts = useAccounts();

  const requestIdParam = searchParams.get('request_id');
  const requestId = requestIdParam && GUID_PATTERN.test(requestIdParam) ? requestIdParam : null;
  const requestInvalid = Boolean(requestIdParam) && !requestId;
  const continueUrl = requestId
    ? `/connect/authorize?request_id=${encodeURIComponent(requestId)}`
    : null;

  const title = requestId ? '选择账号' : '已保存的账号';

  const loginForSwitch = (account?: BrowserAccount) => {
    const target = continueUrl ?? '/select-account';
    const hint = account ? `&login_hint=${encodeURIComponent(account.userName)}` : '';
    navigate(`/login?returnUrl=${encodeURIComponent(target)}&switch=1${hint}`);
  };

  const activate = useMutation({
    mutationFn: api.activateAccount,
    onSuccess: ({ user }) => {
      announceSessionChange();
      queryClient.clear();
      queryClient.setQueryData(['session'], user);

      // 授权请求必须整页跳到服务端端点；管理页则留在 SPA 内。
      if (continueUrl) {
        window.location.assign(continueUrl);
      } else {
        navigate(userHome(user), { replace: true });
      }
    },
    onError: (error, userId) => {
      if (error instanceof ApiError && error.code === 'reauth_required') {
        loginForSwitch(accounts.data?.accounts.find((account) => account.userId === userId));
        return;
      }

      void accounts.refetch();
      message.error('切换没有完成，请再试一次。');
    },
  });

  const remove = useMutation({
    mutationFn: api.removeAccount,
    onSuccess: (result) => {
      announceSessionChange();
      queryClient.clear();
      if (result.activeUser) {
        queryClient.setQueryData(['session'], result.activeUser);
      }

      void accounts.refetch();
      message.success('已移除。');
    },
    onError: () => message.error('移除没有完成，请再试一次。'),
  });

  const rows = useMemo(() => accounts.data?.accounts ?? [], [accounts.data]);

  const choose = (account: BrowserAccount) => {
    if (account.isCurrent) {
      if (continueUrl) {
        window.location.assign(continueUrl);
      } else {
        navigate('/', { replace: true });
      }
      return;
    }

    if (account.requiresReauth) {
      loginForSwitch(account);
      return;
    }

    activate.mutate(account.userId);
  };

  if (requestInvalid) {
    return (
      <AuthShell title="选择账号">
        <StateView
          kind="error"
          title="授权请求无效"
          action={<Button type="primary" onClick={() => navigate('/login')}>重新登录</Button>}
        />
      </AuthShell>
    );
  }

  if (accounts.isLoading) {
    return (
      <AuthShell title={title}>
        <StateView kind="loading" variant="auth" />
      </AuthShell>
    );
  }

  if (accounts.isError) {
    return (
      <AuthShell title={title}>
        <StateView kind="error" onRetry={() => accounts.refetch()} />
      </AuthShell>
    );
  }

  return (
    <AuthShell title={title}>
      {rows.length === 0 ? (
        <StateView
          kind="empty"
          title="还没有已保存的账号。"
          action={<Button type="primary" onClick={() => loginForSwitch()}>登录</Button>}
        />
      ) : (
        <>
          <div className="account-choices">
            {rows.map((account) => {
              const activating = activate.isPending && activate.variables === account.userId;
              const removing = remove.isPending && remove.variables === account.userId;

              return (
                <div className="account-choice-row" key={account.userId}>
                  <Button
                    type="text"
                    className="account-choice"
                    aria-current={account.isCurrent ? 'true' : undefined}
                    onClick={() => choose(account)}
                    loading={activating}
                    disabled={removing}
                  >
                    <span className="account-choice-inner">
                      <span className="avatar" aria-hidden="true">
                        {(account.displayName || account.userName).slice(0, 1)}
                      </span>
                      <span className="account-choice-body">
                        <span className="account-choice-name">{account.displayName}</span>
                        <span className="account-choice-meta">
                          @{account.userName}
                          {account.requiresReauth ? ' · 需要重新验证' : ''}
                        </span>
                      </span>
                      {account.isCurrent ? <span className="account-choice-badge">当前</span> : null}
                      {account.requiresReauth ? (
                        <LockOutlined className="account-choice-lock" aria-hidden="true" />
                      ) : null}
                    </span>
                  </Button>

                  {account.isCurrent ? null : (
                    <Button
                      type="text"
                      danger
                      className="account-choice-remove"
                      onClick={() => remove.mutate(account.userId)}
                      loading={removing}
                      disabled={activate.isPending}
                    >
                      移除
                    </Button>
                  )}
                </div>
              );
            })}
          </div>

          <Button block className="account-add" onClick={() => loginForSwitch()}>
            使用其他账号
          </Button>
        </>
      )}
    </AuthShell>
  );
}
