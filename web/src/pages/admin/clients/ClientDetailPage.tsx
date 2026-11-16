import { useNavigate, useParams } from 'react-router-dom';
import { Button, Tabs } from 'antd';
import { useQueryClient } from '@tanstack/react-query';
import { useClient } from '../../../hooks';
import ClientBasicsCard from '../../../components/admin/clients/ClientBasicsCard';
import ClientRedirectsCard from '../../../components/admin/clients/ClientRedirectsCard';
import ClientScopesCard from '../../../components/admin/clients/ClientScopesCard';
import ClientSecretsCard from '../../../components/admin/clients/ClientSecretsCard';
import Page from '../../../components/layout/Page';
import PageHead from '../../../components/layout/PageHead';
import StateView from '../../../components/layout/StateView';
import Panel from '../../../components/layout/Panel';
import { formatDateTime } from '../../../lib/format';

const typeLabels: Record<string, string> = {
  web: '服务端 Web',
  spa: '浏览器 SPA',
  native: '原生应用',
  device: '设备',
  service: '服务',
};

export default function ClientDetailPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const client = useClient(id);

  if (client.isLoading) {
    return (
      <Page>
        <PageHead title="应用详情" backTo="/admin/clients" />
        <StateView kind="loading" rows={6} columns={3} />
      </Page>
    );
  }

  if (client.isError) {
    return (
      <Page>
        <PageHead title="应用详情" backTo="/admin/clients" />
        <StateView kind="error" onRetry={() => client.refetch()} />
      </Page>
    );
  }

  if (!client.data) {
    return (
      <Page>
        <PageHead title="应用详情" backTo="/admin/clients" />
        <StateView
          kind="empty"
          title="应用不存在"
          action={<Button onClick={() => navigate('/admin/clients')}>返回应用列表</Button>}
        />
      </Page>
    );
  }

  const detail = client.data;
  const onSaved = () => {
    queryClient.invalidateQueries({ queryKey: ['client', id] });
    queryClient.invalidateQueries({ queryKey: ['clients'] });
  };

  return (
    <Page>
      <PageHead
        backTo="/admin/clients"
        title={detail.summary.displayName}
      />

      <div className="detail-grid">
        {/* key 强制在切换应用时重挂载：各卡片从 props 初始化本地状态，复用实例会把上一个应用的数据写进当前应用 */}
        <Tabs
          key={id}
          items={[
            { key: 'basics', label: '基本', children: <ClientBasicsCard client={detail} onSaved={onSaved} /> },
            { key: 'redirects', label: '回调地址', children: <ClientRedirectsCard client={detail} onSaved={onSaved} /> },
            { key: 'scopes', label: '资源与授权范围', children: <ClientScopesCard client={detail} onSaved={onSaved} /> },
            { key: 'secrets', label: '密钥', children: <ClientSecretsCard client={detail} onSaved={onSaved} /> },
          ]}
        />

        <aside className="detail-aside">
          <Panel title="应用">
            <ul className="meta-list">
              <li className="meta-row">
                <span className="meta-key">client_id</span>
                <span className="meta-value mono">{detail.summary.clientId}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">类型</span>
                <span className="meta-value">{typeLabels[detail.summary.type] ?? detail.summary.type}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">授权方式</span>
                <span className="meta-value">
                  {detail.summary.consentMode === 'preauthorized' ? '管理员预授权' : '用户确认'}
                </span>
              </li>
              <li className="meta-row">
                <span className="meta-key">状态</span>
                <span className="meta-value">
                  <span className={detail.summary.enabled ? 'status-dot' : 'status-dot danger'} />
                  {detail.summary.enabled ? '启用' : '停用'}
                </span>
              </li>
              <li className="meta-row">
                <span className="meta-key">创建时间</span>
                <span className="meta-value tabular">{formatDateTime(detail.summary.createdAt)}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">更新时间</span>
                <span className="meta-value tabular">{formatDateTime(detail.summary.updatedAt)}</span>
              </li>
            </ul>
          </Panel>
        </aside>
      </div>
    </Page>
  );
}
