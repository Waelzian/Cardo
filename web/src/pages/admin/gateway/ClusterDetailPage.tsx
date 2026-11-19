import { useNavigate, useParams } from 'react-router-dom';
import { Alert, App as AntApp, Button, Popconfirm, Tabs } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import { useGatewayCluster, useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import { notifyGatewayApply } from '../../../lib/gateway';
import { formatDateTime } from '../../../lib/format';
import Page from '../../../components/layout/Page';
import PageHead from '../../../components/layout/PageHead';
import Panel from '../../../components/layout/Panel';
import StateView from '../../../components/layout/StateView';
import GatewayConfigStatusBar from '../../../components/admin/gateway/GatewayConfigStatusBar';
import ClusterBasicsCard from '../../../components/admin/gateway/ClusterBasicsCard';
import DestinationsCard from '../../../components/admin/gateway/DestinationsCard';
import ClusterReferencesCard from '../../../components/admin/gateway/ClusterReferencesCard';

export default function ClusterDetailPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const session = useSession();
  const cluster = useGatewayCluster(id);

  const remove = useMutation({
    mutationFn: () => api.gateway.clusters.remove(id!),
    onSuccess: (result) => {
      notifyGatewayApply(message, result.apply);
      queryClient.invalidateQueries({ queryKey: ['gateway-clusters'] });
      queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
      navigate('/admin/gateway/clusters');
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  if (cluster.isLoading) {
    return (
      <Page>
        <PageHead title="上游集群" backTo="/admin/gateway/clusters" />
        <StateView kind="loading" variant="detail" />
      </Page>
    );
  }

  if (cluster.isError || !cluster.data) {
    return (
      <Page>
        <PageHead title="上游集群" backTo="/admin/gateway/clusters" />
        <StateView kind="error" onRetry={() => cluster.refetch()} />
      </Page>
    );
  }

  const detail = cluster.data;
  const canWrite = hasPermission(session.data, 'gateway.write');
  const references = detail.summary.referencedRouteCount;

  return (
    <Page>
      <PageHead backTo="/admin/gateway/clusters" title={detail.summary.displayName} />

      <GatewayConfigStatusBar />

      {references > 0 ? (
        <Alert
          type="info"
          showIcon
          message={`${references} 条路由引用此集群；删除、停用或移除最后一个启用目标实例都会被拒绝。`}
          style={{ marginBottom: 20 }}
        />
      ) : null}

      <div className="detail-grid">
        <Tabs
          items={[
            {
              key: 'basics',
              label: '基本',
              children: <ClusterBasicsCard cluster={detail} />,
            },
            {
              key: 'destinations',
              label: `目标实例（${detail.destinations.length}）`,
              children: <DestinationsCard cluster={detail} />,
            },
            {
              key: 'references',
              label: `引用（${references}）`,
              children: <ClusterReferencesCard cluster={detail} />,
            },
          ]}
        />

        <aside className="detail-aside">
          <Panel title="上游集群">
            <ul className="meta-list">
              <li className="meta-row">
                <span className="meta-key">名称</span>
                <span className="meta-value mono">{detail.summary.name}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">目标实例</span>
                <span className="meta-value tabular">
                  {detail.summary.enabledDestinationCount} / {detail.summary.destinationCount}
                </span>
              </li>
              <li className="meta-row">
                <span className="meta-key">引用路由</span>
                <span className="meta-value tabular">{references}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">状态</span>
                <span className="meta-value">
                  <span
                    className={detail.summary.enabled ? 'status-dot' : 'status-dot danger'}
                  />
                  {detail.summary.enabled ? '启用' : '停用'}
                </span>
              </li>
              <li className="meta-row">
                <span className="meta-key">更新时间</span>
                <span className="meta-value tabular">
                  {formatDateTime(detail.summary.updatedAt)}
                </span>
              </li>
            </ul>
          </Panel>

          {canWrite ? (
            <Panel title="危险操作">
              <p className="section-note" style={{ marginTop: 0 }}>
                {references > 0
                  ? '请先迁移或停用引用此集群的路由。'
                  : '删除集群会同时移除其全部目标实例。'}
              </p>
              <Popconfirm
                title="确定删除这个上游集群？"
                okText="删除"
                cancelText="取消"
                disabled={references > 0}
                onConfirm={() => remove.mutate()}
              >
                <Button danger block disabled={references > 0} loading={remove.isPending}>
                  删除上游集群
                </Button>
              </Popconfirm>
            </Panel>
          ) : null}
        </aside>
      </div>
    </Page>
  );
}
