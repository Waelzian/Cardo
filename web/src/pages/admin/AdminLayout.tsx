import { useState } from 'react';
import { Outlet, useLocation, useNavigate } from 'react-router-dom';
import { App as AntApp, Avatar, Dropdown, Layout, Menu, Space, Typography } from 'antd';
import {
  ApartmentOutlined,
  ApiOutlined,
  DashboardOutlined,
  KeyOutlined,
  LogoutOutlined,
  SafetyCertificateOutlined,
  SafetyOutlined,
  SettingOutlined,
  TeamOutlined,
  UserOutlined,
  UsergroupAddOutlined,
} from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api';
import { usePlatformInfo, useSession } from '../../hooks';
import { hasPermission } from '../../lib/permissions';

const { Header, Sider, Content } = Layout;

const menuItems = [
  { key: '/admin', icon: <DashboardOutlined />, label: '概览', permission: 'platform.read' },
  { key: '/admin/users', icon: <TeamOutlined />, label: '用户', permission: 'users.read' },
  { key: '/admin/groups', icon: <UsergroupAddOutlined />, label: '用户组', permission: 'groups.read' },
  { key: '/admin/clients', icon: <ApiOutlined />, label: '客户端', permission: 'clients.read' },
  { key: '/admin/resources', icon: <ApartmentOutlined />, label: '资源与 Scope', permission: 'resources.read' },
  { key: '/admin/roles', icon: <SafetyOutlined />, label: '角色与权限', permission: 'roles.read' },
  { key: '/admin/signing-keys', icon: <KeyOutlined />, label: '签名密钥', permission: 'signing_keys.read' },
  { key: '/admin/settings', icon: <SettingOutlined />, label: '平台设置', permission: 'platform.settings.read' },
];

function resolveSelectedKey(pathname: string, keys: string[]) {
  const match = keys
    .filter((key) => key !== '/admin' && pathname.startsWith(key))
    .sort((left, right) => right.length - left.length)[0];

  return match ?? '/admin';
}

export default function AdminLayout() {
  const location = useLocation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const session = useSession();
  const info = usePlatformInfo();
  const { message } = AntApp.useApp();
  const [collapsed, setCollapsed] = useState(false);

  const visibleItems = menuItems
    .filter((item) => hasPermission(session.data, item.permission))
    .map((item) => ({ key: item.key, icon: item.icon, label: item.label }));
  const visibleKeys = visibleItems.map((item) => item.key);

  const logout = useMutation({
    mutationFn: api.logout,
    onSuccess: () => {
      queryClient.setQueryData(['session'], null);
      navigate('/login', { replace: true });
    },
    onError: () => message.error('退出失败，请重试。'),
  });

  return (
    <Layout style={{ minHeight: '100vh' }}>
      <Sider collapsible collapsed={collapsed} onCollapse={setCollapsed} theme="dark" width={220}>
        <div
          style={{
            height: 56,
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'center',
            color: '#fff',
            fontWeight: 600,
            letterSpacing: 1,
          }}
        >
          {collapsed ? 'MC' : 'MC609'}
        </div>

        <Menu
          theme="dark"
          mode="inline"
          selectedKeys={[resolveSelectedKey(location.pathname, visibleKeys)]}
          onClick={({ key }) => navigate(key)}
          items={visibleItems}
        />
      </Sider>

      <Layout>
        <Header
          style={{
            background: '#fff',
            padding: '0 24px',
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'space-between',
          }}
        >
          <Space>
            <SafetyCertificateOutlined style={{ color: '#1f6feb' }} />
            <Typography.Text strong>
              {info.data?.platformName ?? '统一身份认证平台'}
            </Typography.Text>
          </Space>

          <Dropdown
            menu={{
              items: [
                { key: 'security', icon: <SafetyCertificateOutlined />, label: '账号安全' },
                { type: 'divider' },
                { key: 'logout', icon: <LogoutOutlined />, label: '退出登录' },
              ],
              onClick: ({ key }) => {
                if (key === 'logout') {
                  logout.mutate();
                } else if (key === 'security') {
                  navigate('/account/security');
                }
              },
            }}
          >
            <Space style={{ cursor: 'pointer' }}>
              <Avatar size="small" icon={<UserOutlined />} />
              <span>{session.data?.displayName ?? session.data?.userName}</span>
            </Space>
          </Dropdown>
        </Header>

        <Content style={{ padding: 24 }}>
          <Outlet />
        </Content>
      </Layout>
    </Layout>
  );
}
