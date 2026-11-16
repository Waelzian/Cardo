import { NavLink, Outlet, useNavigate } from 'react-router-dom';
import { App as AntApp, Dropdown, Tag } from 'antd';
import { DashboardOutlined, LogoutOutlined, SafetyCertificateOutlined, UserOutlined } from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api';
import { useSession } from '../../hooks';
import { hasAdminAccess } from '../../lib/permissions';
import Brand from './Brand';

const navItems = [
  { to: '/account/security', label: '账号安全', end: true },
  { to: '/account/profile', label: '个人资料', end: true },
  { to: '/account/authorizations', label: '已授权客户端', end: true },
];

function isLocalHost() {
  return ['localhost', '127.0.0.1', '::1'].includes(window.location.hostname);
}

export default function PortalShell() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const session = useSession();
  const { message } = AntApp.useApp();

  const logout = useMutation({
    mutationFn: api.logout,
    onSuccess: () => {
      queryClient.setQueryData(['session'], null);
      navigate('/login', { replace: true });
    },
    onError: () => message.error('退出没有成功，请再试一次。'),
  });

  const displayName = session.data?.displayName ?? session.data?.userName ?? '';
  const initial = displayName.slice(0, 1) || 'M';
  const admin = hasAdminAccess(session.data);

  return (
    <div className="portal-shell">
      <header className="portal-topbar">
        <div className="portal-topbar-inner">
          <Brand to="/account/security" />

          <nav className="portal-nav" aria-label="门户导航">
            {navItems.map((item) => (
              <NavLink
                key={item.to}
                to={item.to}
                end={item.end}
                className={({ isActive }) => (isActive ? 'portal-link active' : 'portal-link')}
              >
                {item.label}
              </NavLink>
            ))}
          </nav>

          <div className="topbar-right">
            {isLocalHost() ? <Tag style={{ marginInlineEnd: 0 }}>本地</Tag> : null}

            <Dropdown
              trigger={['click']}
              menu={{
                items: [
                  ...(admin
                    ? [
                        { key: 'console', icon: <DashboardOutlined />, label: '返回 Console' },
                        { type: 'divider' as const },
                      ]
                    : []),
                  { key: 'security', icon: <UserOutlined />, label: '账号安全' },
                  { key: 'profile', icon: <UserOutlined />, label: '个人资料' },
                  { key: 'authorizations', icon: <SafetyCertificateOutlined />, label: '已授权客户端' },
                  { type: 'divider' },
                  { key: 'logout', icon: <LogoutOutlined />, label: '退出登录' },
                ],
                onClick: ({ key }) => {
                  if (key === 'logout') {
                    logout.mutate();
                  } else if (key === 'console') {
                    navigate('/admin');
                  } else if (key === 'security') {
                    navigate('/account/security');
                  } else if (key === 'profile') {
                    navigate('/account/profile');
                  } else if (key === 'authorizations') {
                    navigate('/account/authorizations');
                  }
                },
              }}
            >
              <button type="button" className="topbar-user">
                <span className="avatar">{initial}</span>
                <span className="topbar-name">{displayName}</span>
              </button>
            </Dropdown>
          </div>
        </div>
      </header>

      <main className="portal-main">
        <Outlet />
      </main>
    </div>
  );
}
