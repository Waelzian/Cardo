import { useParams } from 'react-router-dom';
import { Alert, Space, Spin, Tabs, Tag, Typography } from 'antd';
import { useQueryClient } from '@tanstack/react-query';
import { useResource } from '../../../hooks';
import ResourceBasicsCard from '../../../components/admin/resources/ResourceBasicsCard';
import ResourceScopesCard from '../../../components/admin/resources/ResourceScopesCard';

export default function ResourceDetailPage() {
  const { id } = useParams();
  const queryClient = useQueryClient();
  const resource = useResource(id);

  if (resource.isLoading) {
    return <Spin size="large" />;
  }

  if (!resource.data) {
    return <Alert type="error" showIcon message="资源不存在或无权查看。" />;
  }

  const detail = resource.data;
  const onSaved = () => {
    queryClient.invalidateQueries({ queryKey: ['resource', id] });
    queryClient.invalidateQueries({ queryKey: ['resources'] });
    queryClient.invalidateQueries({ queryKey: ['all-scopes'] });
  };

  return (
    <Space direction="vertical" size={16} style={{ width: '100%' }}>
      <Space direction="vertical" size={2}>
        <Space align="center" wrap>
          <Typography.Title level={4} style={{ margin: 0 }}>
            {detail.summary.displayName}
          </Typography.Title>
          <Tag color={detail.summary.enabled ? 'green' : 'default'}>
            {detail.summary.enabled ? '启用' : '停用'}
          </Tag>
        </Space>
        <Typography.Text type="secondary" code>
          {detail.summary.identifier}
        </Typography.Text>
      </Space>

      <Tabs
        items={[
          { key: 'basics', label: '基本', children: <ResourceBasicsCard resource={detail} onSaved={onSaved} /> },
          { key: 'scopes', label: 'Scope', children: <ResourceScopesCard resource={detail} onSaved={onSaved} /> },
        ]}
      />
    </Space>
  );
}
