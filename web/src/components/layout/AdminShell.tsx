import { useState } from 'react';
import { NavLink, Outlet, useNavigate } from 'react-router-dom';
import { App as AntApp, Button, Drawer, Dropdown, Tag } from 'antd';
import { LogoutOutlined, MenuOutlined, SafetyCertificateOutlined, UserOutlined } from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api';
import { usePlatformInfo, useSession } from '../../hooks';
import { hasPermission } from '../../lib/permissions';
import Brand from './Brand';

const groups = [
  {
    label: '通行证',
    items: [
      { to: '/admin', label: '概览', permission: 'platform.read', end: true },
      { to: '/admin/users', label: '用户', permission: 'users.read' },
      { to: '/admin/groups', label: '用户组', permission: 'groups.read' },
    ],
  },
  {
    label: '接入',
    items: [
      { to: '/admin/clients', label: '应用', permission: 'clients.read' },
      { to: '/admin/resources', label: '资源与授权范围', permission: 'resources.read' },
    ],
  },
  {
    label: '治理',
    items: [
      { to: '/admin/roles', label: '角色与权限', permission: 'roles.read' },
      { to: '/admin/signing-keys', label: '签名密钥', permission: 'signing_keys.read' },
      { to: '/admin/settings', label: '平台设置', permission: 'platform.settings.read' },
    ],
  },
];

function isLocalHost() {
  return ['localhost', '127.0.0.1', '::1'].includes(window.location.hostname);
}

export default function AdminShell() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const session = useSession();
  const info = usePlatformInfo();
  const { message } = AntApp.useApp();
  const [drawerOpen, setDrawerOpen] = useState(false);

  const logout = useMutation({
    mutationFn: api.logout,
    onSuccess: () => {
      queryClient.setQueryData(['session'], null);
      navigate('/login', { replace: true });
    },
    onError: () => message.error('退出没有成功，请再试一次。'),
  });

  const nav = (
    <nav className="rail-net" aria-label="Console 导航">
      <span className="rail-track" aria-hidden="true" />
      {groups.map((group) => {
        const items = group.items.filter((item) => hasPermission(session.data, item.permission));
        if (items.length === 0) {
          return null;
        }

        return (
          <div key={group.label}>
            <div className="rail-group">{group.label}</div>
            {items.map((item) => (
              <NavLink
                key={item.to}
                to={item.to}
                end={item.end}
                className={({ isActive }) => (isActive ? 'rail-link active' : 'rail-link')}
                onClick={() => setDrawerOpen(false)}
              >
                <span className="rail-stop" aria-hidden="true" />
                {item.label}
              </NavLink>
            ))}
          </div>
        );
      })}
    </nav>
  );

  const displayName = session.data?.displayName ?? session.data?.userName ?? '';
  const initial = displayName.slice(0, 1) || 'M';

  return (
    <div className="admin-shell">
      <header className="admin-topbar">
        <Button
          type="text"
          icon={<MenuOutlined />}
          aria-label="打开导航"
          onClick={() => setDrawerOpen(true)}
          className="rail-toggle"
        />
        <Brand to="/admin" />
        <span className="brand-platform">{info.data?.platformName ?? 'MC609 通行证'}</span>

        <div className="topbar-right">
          {isLocalHost() ? <Tag style={{ marginInlineEnd: 0 }}>本地</Tag> : null}

          <Dropdown
            trigger={['click']}
            menu={{
              items: [
                { key: 'security', icon: <SafetyCertificateOutlined />, label: '账号安全' },
                { key: 'portal', icon: <UserOutlined />, label: '进入门户' },
                { type: 'divider' },
                { key: 'logout', icon: <LogoutOutlined />, label: '退出登录' },
              ],
              onClick: ({ key }) => {
                if (key === 'logout') {
                  logout.mutate();
                } else if (key === 'security' || key === 'portal') {
                  navigate('/account/security');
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
      </header>

      <div className="admin-body">
        <aside className="admin-rail">{nav}</aside>
        <main className="admin-main">
          <div className="admin-main-inner">
            <Outlet />
          </div>
        </main>
      </div>

      <Drawer
        open={drawerOpen}
        placement="left"
        width={248}
        onClose={() => setDrawerOpen(false)}
        title={<Brand to="/admin" />}
        styles={{ body: { padding: '16px 0' } }}
      >
        {nav}
      </Drawer>
    </div>
  );
}
