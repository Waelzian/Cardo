import { Tabs } from 'antd';
import OidcSettingsCard from '../../components/admin/OidcSettingsCard';
import PlatformSettingsCard from '../../components/admin/PlatformSettingsCard';
import SecuritySettingsCard from '../../components/admin/SecuritySettingsCard';
import Page from '../../components/layout/Page';
import PageHead from '../../components/layout/PageHead';

export default function SettingsPage() {
  return (
    <Page>
      <PageHead title="平台设置" />

      <div className="section section-tabs">
        <Tabs
          items={[
            { key: 'platform', label: '平台与邮件', children: <PlatformSettingsCard /> },
            { key: 'security', label: '登录与安全', children: <SecuritySettingsCard /> },
            { key: 'oidc', label: '令牌与授权', children: <OidcSettingsCard /> },
          ]}
        />
      </div>
    </Page>
  );
}
