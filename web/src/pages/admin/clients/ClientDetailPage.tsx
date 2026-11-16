import { useParams } from 'react-router-dom';
import { Tabs, Tag } from 'antd';
import { useQueryClient } from '@tanstack/react-query';
import { useClient } from '../../../hooks';
import ClientBasicsCard from '../../../components/admin/clients/ClientBasicsCard';
import ClientRedirectsCard from '../../../components/admin/clients/ClientRedirectsCard';
import ClientScopesCard from '../../../components/admin/clients/ClientScopesCard';
import ClientSecretsCard from '../../../components/admin/clients/ClientSecretsCard';
import Page from '../../../components/layout/Page';
import StationHead from '../../../components/layout/StationHead';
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
  const queryClient = useQueryClient();
  const client = useClient(id);

  if (client.isLoading) {
    return (
      <Page>
        <StationHead title="应用详情" backTo="/admin/clients" />
        <StateView kind="loading" rows={6} columns={3} />
      </Page>
    );
  }

  if (client.isError) {
    return (
      <Page>
        <StationHead title="应用详情" backTo="/admin/clients" />
        <StateView kind="error" onRetry={() => client.refetch()} />
      </Page>
    );
  }

  if (!client.data) {
    return (
      <Page>
        <StationHead title="应用详情" backTo="/admin/clients" />
        <StateView
          kind="empty"
          title="应用不存在"
          description="该应用可能已被删除，或链接有误。"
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
      <StationHead
        backTo="/admin/clients"
        title={detail.summary.displayName}
        description={
          <>
            <span className="mono">{detail.summary.clientId}</span>
            {` · ${typeLabels[detail.summary.type] ?? detail.summary.type} · ${detail.summary.enabled ? '启用' : '停用'}`}
          </>
        }
      />

      <div className="detail-grid">
        <Tabs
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
