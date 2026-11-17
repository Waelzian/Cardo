import { App as AntApp } from 'antd';
import type { MenuProps } from 'antd';
import {
  LockOutlined,
  PlusOutlined,
  SettingOutlined,
  SwapOutlined,
} from '@ant-design/icons';
import { useNavigate } from 'react-router-dom';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { BrowserAccount } from '../../api/types';
import { useAccounts } from '../../hooks';
import { userHome } from '../../lib/permissions';
import { announceSessionChange } from '../../lib/sessionChannel';

type MenuItem = NonNullable<MenuProps['items']>[number];

const ACCOUNT_PREFIX = 'account:';

/** 顶栏账号菜单与选择页共用的切换、添加、退出行为。 */
export function useAccountMenu() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const accounts = useAccounts();

  const loginForSwitch = (account?: BrowserAccount) => {
    const from = `${window.location.pathname}${window.location.search}`;
    const hint = account ? `&login_hint=${encodeURIComponent(account.userName)}` : '';
    navigate(`/login?returnUrl=${encodeURIComponent(from)}&switch=1${hint}`);
  };

  const activate = useMutation({
    mutationFn: api.activateAccount,
    onSuccess: ({ user }) => {
      announceSessionChange();
      queryClient.clear();
      queryClient.setQueryData(['session'], user);
      navigate(userHome(user), { replace: true });
    },
    onError: (error, userId) => {
      if (error instanceof ApiError && error.code === 'reauth_required') {
        loginForSwitch(accounts.data?.accounts.find((account) => account.userId === userId));
        return;
      }

      void queryClient.invalidateQueries({ queryKey: ['accounts'] });
      message.error('切换没有完成，请再试一次。');
    },
  });

  const logout = useMutation({
    mutationFn: api.logout,
    onSuccess: ({ activeUser }) => {
      announceSessionChange();
      queryClient.clear();
      queryClient.setQueryData(['session'], activeUser);
      navigate(activeUser ? userHome(activeUser) : '/login', { replace: true });
    },
    onError: () => message.error('退出没有完成，请再试一次。'),
  });

  const switchTo = (account: BrowserAccount) => {
    if (account.isCurrent) {
      return;
    }

    if (account.requiresReauth) {
      loginForSwitch(account);
      return;
    }

    activate.mutate(account.userId);
  };

  const list = accounts.data?.accounts ?? [];
  const others = list.filter((account) => !account.isCurrent);

  const accountItems: MenuItem[] = [
    ...(others.length > 0
      ? [
          {
            type: 'group' as const,
            label: '切换账号',
            children: others.map((account) => ({
              key: `${ACCOUNT_PREFIX}${account.userId}`,
              icon: account.requiresReauth ? <LockOutlined /> : <SwapOutlined />,
              label: (
                <span className="account-menu-label">
                  <span className="account-menu-name">{account.displayName}</span>
                  <span className="account-menu-username">@{account.userName}</span>
                  {account.requiresReauth ? <span className="account-menu-note">需验证</span> : null}
                </span>
              ),
            })),
          },
        ]
      : []),
    { key: `${ACCOUNT_PREFIX}add`, icon: <PlusOutlined />, label: '添加账号' },
    ...(list.length > 1
      ? [{ key: `${ACCOUNT_PREFIX}manage`, icon: <SettingOutlined />, label: '管理已保存的账号' }]
      : []),
  ];

  /** 返回 true 表示该菜单键属于账号区，调用方不再处理。 */
  const handleAccountKey = (key: string) => {
    if (!key.startsWith(ACCOUNT_PREFIX)) {
      return false;
    }

    const target = key.slice(ACCOUNT_PREFIX.length);
    if (target === 'add') {
      loginForSwitch();
      return true;
    }

    if (target === 'manage') {
      navigate('/select-account');
      return true;
    }

    const account = list.find((candidate) => candidate.userId === target);
    if (account) {
      switchTo(account);
    }

    return true;
  };

  return {
    accountItems,
    handleAccountKey,
    logout,
    busy: activate.isPending || logout.isPending,
  };
}
