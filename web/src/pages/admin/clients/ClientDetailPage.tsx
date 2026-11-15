import { useParams } from 'react-router-dom';
import { Alert, Space, Spin, Tabs, Tag, Typography } from 'antd';
import { useQueryClient } from '@tanstack/react-query';
import { useClient } from '../../../hooks';
import ClientBasicsCard from '../../../components/admin/clients/ClientBasicsCard';
import ClientRedirectsCard from '../../../components/admin/clients/ClientRedirectsCard';
import ClientScopesCard from '../../../components/admin/clients/ClientScopesCard';
import ClientSecretsCard from '../../../components/admin/clients/ClientSecretsCard';

const typeLabels: Record<string, string> = {
  web: '服务端 Web',
  spa: '浏览器 SPA',
  native: '原生应用',
  device: '设备',
  service: '服务',
};

export default function ClientDetailPage() {
  const { id } = useParams();
  const queryClient = useQueryClient();
  const client = useClient(id);

  if (client.isLoading) {
    return <Spin size="large" />;
  }

  if (!client.data) {
    return <Alert type="error" showIcon message="客户端不存在或无权查看。" />;
  }

  const detail = client.data;
  const onSaved = () => {
    queryClient.invalidateQueries({ queryKey: ['client', id] });
    queryClient.invalidateQueries({ queryKey: ['clients'] });
  };

  return (
    <Space direction="vertical" size={16} style={{ width: '100%' }}>
      <Space direction="vertical" size={2}>
        <Space align="center" wrap>
          <Typography.Title level={4} style={{ margin: 0 }}>
            {detail.summary.displayName}
          </Typography.Title>
          <Tag color="blue">{typeLabels[detail.summary.type] ?? detail.summary.type}</Tag>
          <Tag color={detail.summary.enabled ? 'green' : 'default'}>
            {detail.summary.enabled ? '启用' : '停用'}
          </Tag>
        </Space>
        <Typography.Text type="secondary" code>
          {detail.summary.clientId}
        </Typography.Text>
      </Space>

      <Tabs
        items={[
          { key: 'basics', label: '基本', children: <ClientBasicsCard client={detail} onSaved={onSaved} /> },
          { key: 'redirects', label: '回调地址', children: <ClientRedirectsCard client={detail} onSaved={onSaved} /> },
          { key: 'scopes', label: '资源与 Scope', children: <ClientScopesCard client={detail} onSaved={onSaved} /> },
          { key: 'secrets', label: '密钥', children: <ClientSecretsCard client={detail} onSaved={onSaved} /> },
        ]}
      />
    </Space>
  );
}
