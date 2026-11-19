import { useNavigate, useParams } from 'react-router-dom';
import { Alert, App as AntApp, Button, Popconfirm, Tabs } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import { useGatewayApplication, useGatewayClusters, useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import { notifyGatewayApply } from '../../../lib/gateway';
import { formatDateTime } from '../../../lib/format';
import Page from '../../../components/layout/Page';
import PageHead from '../../../components/layout/PageHead';
import Panel from '../../../components/layout/Panel';
import StateView from '../../../components/layout/StateView';
import PermissionGate from '../../../components/PermissionGate';
import GatewayConfigStatusBar from '../../../components/admin/gateway/GatewayConfigStatusBar';
import ApplicationBasicsCard from '../../../components/admin/gateway/ApplicationBasicsCard';
import RoutesCard from '../../../components/admin/gateway/RoutesCard';

export default function ApplicationDetailPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const session = useSession();
  const application = useGatewayApplication(id);
  const clusters = useGatewayClusters();

  const remove = useMutation({
    mutationFn: () => api.gateway.applications.remove(id!),
    onSuccess: (result) => {
      notifyGatewayApply(message, result.apply);
      queryClient.invalidateQueries({ queryKey: ['gateway-applications'] });
      queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
      queryClient.invalidateQueries({ queryKey: ['gateway-clusters'] });
      navigate('/admin/gateway/applications');
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  if (application.isLoading) {
    return (
      <Page>
        <PageHead title="业务应用" backTo="/admin/gateway/applications" />
        <StateView kind="loading" variant="detail" />
      </Page>
    );
  }

  if (application.isError || !application.data) {
    return (
      <Page>
        <PageHead title="业务应用" backTo="/admin/gateway/applications" />
        <StateView kind="error" onRetry={() => application.refetch()} />
      </Page>
    );
  }

  const detail = application.data;
  const sessionRoutes = detail.routes.filter((route) => route.protection === 'session');
  const canWrite = hasPermission(session.data, 'gateway.write');

  return (
    <Page>
      <PageHead backTo="/admin/gateway/applications" title={detail.summary.displayName} />

      <GatewayConfigStatusBar />

      {sessionRoutes.length > 0 ? (
        <Alert
          type="warning"
          showIcon
          message={`${sessionRoutes.length} 条 Session 路由未启用平台级鉴权，业务应用需自行校验页面会话。`}
          style={{ marginBottom: 20 }}
        />
      ) : null}

      <div className="detail-grid">
        <Tabs
          items={[
            {
              key: 'basics',
              label: '基本',
              children: <ApplicationBasicsCard application={detail} />,
            },
            {
              key: 'routes',
              label: `路由（${detail.routes.length}）`,
              children: <RoutesCard application={detail} clusters={clusters.data ?? []} />,
            },
          ]}
        />

        <aside className="detail-aside">
          <Panel title="业务应用">
            <ul className="meta-list">
              <li className="meta-row">
                <span className="meta-key">名称</span>
                <span className="meta-value mono">{detail.summary.name}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">路由数</span>
                <span className="meta-value tabular">{detail.summary.routeCount}</span>
              </li>
              <li className="meta-row">
                <span className="meta-key">保护类型</span>
                <span className="meta-value tabular">
                  {detail.summary.bearerRouteCount} / {detail.summary.sessionRouteCount} /{' '}
                  {detail.summary.publicRouteCount}
                </span>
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
                删除会同时移除该应用下的 {detail.routes.length} 条路由，运行面立即停止转发。
              </p>
              <Popconfirm
                title={`确定删除这个业务应用及其 ${detail.routes.length} 条路由？`}
                okText="删除"
                cancelText="取消"
                onConfirm={() => remove.mutate()}
              >
                <Button danger block loading={remove.isPending}>
                  删除业务应用
                </Button>
              </Popconfirm>
            </Panel>
          ) : null}
        </aside>
      </div>
    </Page>
  );
}
