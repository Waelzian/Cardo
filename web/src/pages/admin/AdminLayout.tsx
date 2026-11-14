import { useState } from 'react';
import { Outlet, useLocation, useNavigate } from 'react-router-dom';
import { App as AntApp, Avatar, Dropdown, Layout, Menu, Space, Typography } from 'antd';
import {
  DashboardOutlined,
  LogoutOutlined,
  SafetyCertificateOutlined,
  SettingOutlined,
  TeamOutlined,
  UserOutlined,
  UsergroupAddOutlined,
} from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api';
import { usePlatformInfo, useSession } from '../../hooks';

const { Header, Sider, Content } = Layout;

const menuItems = [
  { key: '/admin', icon: <DashboardOutlined />, label: '概览' },
  { key: '/admin/users', icon: <TeamOutlined />, label: '用户' },
  { key: '/admin/groups', icon: <UsergroupAddOutlined />, label: '用户组' },
  { key: '/admin/settings', icon: <SettingOutlined />, label: '平台设置' },
];

function resolveSelectedKey(pathname: string) {
  const match = menuItems
    .map((item) => item.key)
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
          selectedKeys={[resolveSelectedKey(location.pathname)]}
          onClick={({ key }) => navigate(key)}
          items={menuItems}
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
