import { useNavigate } from 'react-router-dom';
import { Button, Table } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useQuery } from '@tanstack/react-query';
import type { UserStatus, UserSummary } from '../../api/types';
import { api } from '../../api';
import { useUsers } from '../../hooks';
import Page from '../../components/layout/Page';
import Panel from '../../components/layout/Panel';
import PageHead from '../../components/layout/PageHead';
import StateView from '../../components/layout/StateView';
import { formatDateTime, formatDuration } from '../../lib/format';
import { userStatusMeta } from '../../lib/userStatus';

export default function DashboardPage() {
  const navigate = useNavigate();
  const info = useQuery({ queryKey: ['platform-info'], queryFn: api.platformInfo });
  const recent = useUsers({ page: 1, pageSize: 6 });
  const data = info.data;
  const connected = Boolean(data?.databaseVersion);

  const columns: ColumnsType<UserSummary> = [
    {
      title: '登录名',
      dataIndex: 'userName',
      render: (value: string, record) => (
        <div>
          <a
            className="cell-main"
            href={`/admin/users/${record.id}`}
            onClick={(event) => {
              event.preventDefault();
              navigate(`/admin/users/${record.id}`);
            }}
          >
            {value}
          </a>
          <div className="cell-sub">{record.displayName || '—'}</div>
        </div>
      ),
    },
    {
      title: '状态',
      dataIndex: 'status',
      width: 120,
      render: (value: UserStatus) => (
        <span className="nowrap">
          <span className={`status-dot ${userStatusMeta[value].dot}`} />
          {userStatusMeta[value].label}
        </span>
      ),
    },
    {
      title: '多因素认证',
      width: 180,
      render: (_, record) => {
        const factors: string[] = [];
        if (record.hasTotp) {
          factors.push('验证器');
        }
        if (record.passkeyCount > 0) {
          factors.push(`通行密钥 × ${record.passkeyCount}`);
        }
        return factors.length > 0 ? (
          <span className="text-secondary">{factors.join(' · ')}</span>
        ) : (
          <span className="text-tertiary">未绑定</span>
        );
      },
    },
    {
      title: '用户组',
      dataIndex: 'groups',
      render: (value: string[]) =>
        value.length > 0 ? (
          <span className="text-secondary">{value.join(' · ')}</span>
        ) : (
          <span className="text-tertiary">—</span>
        ),
    },
    {
      title: '最后登录',
      dataIndex: 'lastLoginAt',
      width: 180,
      render: (value: string | null) => (
        <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>
      ),
    },
  ];

  return (
    <Page>
      <PageHead
        title="概览"
        actions={
          <Button
            onClick={() => {
              info.refetch();
              recent.refetch();
            }}
            loading={info.isFetching || recent.isFetching}
          >
            刷新
          </Button>
        }
      />

      {info.isLoading ? (
        <StateView kind="loading" variant="overview" />
      ) : info.isError ? (
        <StateView kind="error" onRetry={() => info.refetch()} />
      ) : (
        <>
          <section className="status-strip" aria-label="平台运行状态">
            <div className="status-readout">
              <span className="k">用户</span>
              <span className="v">
                {data?.userCount ?? 0}
                <small>个</small>
              </span>
            </div>
            <div className="status-readout">
              <span className="k">已运行</span>
              <span className="v sm">{formatDuration(data?.uptimeSeconds ?? 0)}</span>
            </div>
            <div className="status-readout">
              <span className="k">数据库</span>
              <span className="v sm">
                <span className={`status-dot${connected ? '' : ' danger'}`} />
                {connected ? '已连接' : '不可用'}
              </span>
            </div>
            <div className="status-readout">
              <span className="k">版本</span>
              <span className="v sm">{data?.version ?? '—'}</span>
            </div>
          </section>

          <div className="overview-grid">
            <div className="overview-main">
              <Panel title="最近加入的用户" extra={`${recent.data?.total ?? 0} 个用户`} flush>
                {recent.isError ? (
                  <StateView kind="error" onRetry={() => recent.refetch()} />
                ) : (
                  <div className="table-wrap">
                    <Table
                      rowKey="id"
                      size="middle"
                      dataSource={recent.data?.items ?? []}
                      columns={columns}
                      loading={recent.isLoading}
                      pagination={false}
                      scroll={{ x: 740 }}
                      locale={{
                        emptyText: (
                          <StateView
                            kind="empty"
                            title="还没有用户"
                            action={
                              <Button type="primary" onClick={() => navigate('/admin/users')}>
                                查看用户
                              </Button>
                            }
                          />
                        ),
                      }}
                    />
                  </div>
                )}
              </Panel>
            </div>

            <aside className="detail-aside">
              <Panel title="平台信息">
                <ul className="meta-list">
                  <li className="meta-row">
                    <span className="meta-key">平台名称</span>
                    <span className="meta-value">{data?.platformName ?? '—'}</span>
                  </li>
                  <li className="meta-row">
                    <span className="meta-key">访问地址</span>
                    <span className="meta-value mono">{data?.publicBaseUrl ?? '—'}</span>
                  </li>
                  <li className="meta-row">
                    <span className="meta-key">初始化</span>
                    <span className="meta-value">{formatDateTime(data?.initializedAt)}</span>
                  </li>
                  <li className="meta-row">
                    <span className="meta-key">服务器时间</span>
                    <span className="meta-value">{formatDateTime(data?.serverTime)}</span>
                  </li>
                  <li className="meta-row">
                    <span className="meta-key">数据库</span>
                    <span className="meta-value mono">
                      {data?.databaseVersion?.split(' ').slice(0, 2).join(' ') ?? '不可用'}
                    </span>
                  </li>
                </ul>
              </Panel>
            </aside>
          </div>
        </>
      )}
    </Page>
  );
}
