import { Tabs, Typography } from 'antd';
import OidcSettingsCard from '../../components/admin/OidcSettingsCard';
import PlatformSettingsCard from '../../components/admin/PlatformSettingsCard';
import SecuritySettingsCard from '../../components/admin/SecuritySettingsCard';

export default function SettingsPage() {
  return (
    <div style={{ maxWidth: 860 }}>
      <Typography.Title level={4} style={{ marginTop: 0 }}>
        平台设置
      </Typography.Title>

      <Tabs
        items={[
          { key: 'platform', label: '平台与邮件', children: <PlatformSettingsCard /> },
          { key: 'security', label: '登录与安全', children: <SecuritySettingsCard /> },
          { key: 'oidc', label: '令牌与授权', children: <OidcSettingsCard /> },
        ]}
      />
    </div>
  );
}
