import { useParams } from 'react-router-dom';
import { Tabs, Tag } from 'antd';
import { useQueryClient } from '@tanstack/react-query';
import { useResource } from '../../../hooks';
import ResourceBasicsCard from '../../../components/admin/resources/ResourceBasicsCard';
import ResourceScopesCard from '../../../components/admin/resources/ResourceScopesCard';
import Page from '../../../components/layout/Page';
import StationHead from '../../../components/layout/StationHead';
import StateView from '../../../components/layout/StateView';
import Panel from '../../../components/layout/Panel';
import { formatDateTime } from '../../../lib/format';

export default function ResourceDetailPage() {
  const { id } = useParams();
  const queryClient = useQueryClient();
  const resource = useResource(id);

  if (resource.isLoading) {
    return (
      <Page>
        <StationHead title="资源详情" backTo="/admin/resources" />
        <StateView kind="loading" rows={6} columns={3} />
      </Page>
    );
  }

  if (resource.isError) {
    return (
      <Page>
        <StationHead title="资源详情" backTo="/admin/resources" />
        <StateView kind="error" onRetry={() => resource.refetch()} />
      </Page>
    );
  }

  if (!resource.data) {
    return (
      <Page>
        <StationHead title="资源详情" backTo="/admin/resources" />
        <StateView
          kind="empty"
          title="资源不存在"
          description="该资源可能已被删除，或链接有误。"
        />
      </Page>
    );
  }

  const detail = resource.data;
  const onSaved = () => {
    queryClient.invalidateQueries({ queryKey: ['resource', id] });
    queryClient.invalidateQueries({ queryKey: ['resources'] });
    queryClient.invalidateQueries({ queryKey: ['all-scopes'] });
  };

  return (
    <Page>
      <StationHead
        backTo="/admin/resources"
        title={detail.summary.displayName}
        description={
          <>
            <span className="mono">{detail.summary.identifier}</span>
            <span style={{ marginLeft: 10 }}>
              <Tag color={detail.summary.enabled ? 'green' : undefined}>
                {detail.summary.enabled ? '启用' : '停用'}
              </Tag>
            </span>
          </>
        }
      />

      <div className="detail-grid">
        <Tabs
          items={[
            { key: 'basics', label: '基本', children: <ResourceBasicsCard resource={detail} onSaved={onSaved} /> },
            { key: 'scopes', label: '授权范围', children: <ResourceScopesCard resource={detail} onSaved={onSaved} /> },
          ]}
        />

        <aside className="detail-aside">
          <Panel title="资源">
            <ul className="meta-list">
              <li className="meta-row">
                <span className="meta-key">资源标识符</span>
                <span className="meta-value mono">{detail.summary.identifier}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">授权范围数</span>
                <span className="meta-value tabular">{detail.summary.scopeCount}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">引用应用</span>
                <span className="meta-value tabular">{detail.summary.clientCount}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">状态</span>
                <span className="meta-value">
                  <span className={detail.summary.enabled ? 'status-dot' : 'status-dot danger'} />
                  {detail.summary.enabled ? '启用' : '停用'}
                </span>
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
