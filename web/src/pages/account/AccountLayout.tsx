import { Outlet, useNavigate } from 'react-router-dom';
import { App as AntApp, Avatar, Button, Dropdown, Layout, Space, Typography } from 'antd';
import { DashboardOutlined, LogoutOutlined, SafetyCertificateOutlined, UserOutlined } from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api';
import { usePlatformInfo, useSession } from '../../hooks';
import { adminHome, hasAdminAccess } from '../../lib/permissions';

const { Header, Content } = Layout;

/** 普通用户的账号中心外壳。管理能力只在控制台提供。 */
export default function AccountLayout() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const session = useSession();
  const info = usePlatformInfo();
  const { message } = AntApp.useApp();

  const logout = useMutation({
    mutationFn: api.logout,
    onSuccess: () => {
      queryClient.setQueryData(['session'], null);
      navigate('/login', { replace: true });
    },
    onError: () => message.error('退出失败，请重试。'),
  });

  const items = hasAdminAccess(session.data)
    ? [
        { key: 'console', icon: <DashboardOutlined />, label: '返回控制台' },
        { type: 'divider' as const },
        { key: 'logout', icon: <LogoutOutlined />, label: '退出登录' },
      ]
    : [{ key: 'logout', icon: <LogoutOutlined />, label: '退出登录' }];

  return (
    <Layout style={{ minHeight: '100vh' }}>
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
          <Typography.Text strong>{info.data?.platformName ?? '统一身份认证平台'}</Typography.Text>
        </Space>

        <Dropdown
          menu={{
            items,
            onClick: ({ key }) => {
              if (key === 'logout') {
                logout.mutate();
              } else if (key === 'console') {
                navigate(adminHome(session.data));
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
  );
}
