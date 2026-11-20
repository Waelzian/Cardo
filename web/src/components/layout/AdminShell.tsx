import { useState } from 'react';
import { NavLink, Outlet, useNavigate } from 'react-router-dom';
import { Button, Drawer, Dropdown, Tag } from 'antd';
import {
  ApiOutlined,
  AppstoreOutlined,
  CloudUploadOutlined,
  ClusterOutlined,
  DashboardOutlined,
  DeploymentUnitOutlined,
  KeyOutlined,
  LogoutOutlined,
  MenuOutlined,
  SafetyCertificateOutlined,
  SettingOutlined,
  TeamOutlined,
  UsergroupAddOutlined,
} from '@ant-design/icons';
import { useSession } from '../../hooks';
import { hasPermission } from '../../lib/permissions';
import Brand from './Brand';
import { useAccountMenu } from './AccountSwitcher';

const groups = [
  {
    label: '通行证',
    items: [
      { to: '/admin', label: '概览', permission: 'platform.read', end: true, icon: <DashboardOutlined /> },
      { to: '/admin/users', label: '用户', permission: 'users.read', icon: <TeamOutlined /> },
      { to: '/admin/groups', label: '用户组', permission: 'groups.read', icon: <UsergroupAddOutlined /> },
    ],
  },
  {
    label: '接入',
    items: [
      { to: '/admin/clients', label: '应用', permission: 'clients.read', icon: <AppstoreOutlined /> },
      { to: '/admin/resources', label: '资源与授权范围', permission: 'resources.read', icon: <ApiOutlined /> },
    ],
  },
  {
    label: '网关',
    items: [
      {
        to: '/admin/gateway/applications',
        label: '业务应用',
        permission: 'gateway.read',
        icon: <DeploymentUnitOutlined />,
      },
      {
        to: '/admin/gateway/clusters',
        label: '上游集群',
        permission: 'gateway.read',
        icon: <ClusterOutlined />,
      },
      {
        to: '/admin/gateway/publish',
        label: '配置发布',
        permission: 'gateway.read',
        icon: <CloudUploadOutlined />,
      },
    ],
  },
  {
    label: '治理',
    items: [
      { to: '/admin/roles', label: '角色与权限', permission: 'roles.read', icon: <SafetyCertificateOutlined /> },
      { to: '/admin/signing-keys', label: '签名密钥', permission: 'signing_keys.read', icon: <KeyOutlined /> },
      { to: '/admin/settings', label: '平台设置', permission: 'platform.settings.read', icon: <SettingOutlined /> },
    ],
  },
];

function isLocalHost() {
  return ['localhost', '127.0.0.1', '::1'].includes(window.location.hostname);
}

export default function AdminShell() {
  const navigate = useNavigate();
  const session = useSession();
  const accountMenu = useAccountMenu();
  const [drawerOpen, setDrawerOpen] = useState(false);

  const nav = (
    <nav className="admin-nav" aria-label="Console 导航">
      {groups.map((group) => {
        const items = group.items.filter((item) => hasPermission(session.data, item.permission));
        if (items.length === 0) {
          return null;
        }

        return (
          <div className="nav-group" key={group.label}>
            <div className="nav-group-label">{group.label}</div>
            {items.map((item) => (
              <NavLink
                key={item.to}
                to={item.to}
                end={item.end}
                className={({ isActive }) => (isActive ? 'nav-item active' : 'nav-item')}
                onClick={() => setDrawerOpen(false)}
              >
                <span className="nav-icon" aria-hidden="true">
                  {item.icon}
                </span>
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
          className="nav-toggle"
        />
        <Brand to="/admin" />

        <div className="topbar-right">
          {isLocalHost() ? <Tag style={{ marginInlineEnd: 0 }}>本地</Tag> : null}

          <Dropdown
            trigger={['click']}
              menu={{
                items: [
                  { key: 'security', icon: <SafetyCertificateOutlined />, label: '账号安全' },
                  { type: 'divider' },
                  ...accountMenu.accountItems,
                  { type: 'divider' },
                  { key: 'logout', icon: <LogoutOutlined />, label: '退出登录', disabled: accountMenu.busy },
                ],
                onClick: ({ key }) => {
                  if (accountMenu.handleAccountKey(key)) {
                    return;
                  }

                  if (key === 'logout') {
                    accountMenu.logout.mutate();
                  } else if (key === 'security') {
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
