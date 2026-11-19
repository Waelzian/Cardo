import { useNavigate } from 'react-router-dom';
import { Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { GatewayClusterDetail, GatewayClusterReference } from '../../../api/types';
import { PROTECTION_LABELS, PROTECTION_TAG_COLORS } from '../../../lib/gateway';
import Panel from '../../layout/Panel';

export default function ClusterReferencesCard({
  cluster,
}: {
  cluster: GatewayClusterDetail;
}) {
  const navigate = useNavigate();

  const columns: ColumnsType<GatewayClusterReference> = [
    {
      title: '业务应用',
      render: (_, record) => (
        <a
          href={`/admin/gateway/applications/${record.applicationId}`}
          onClick={(event) => {
            event.preventDefault();
            navigate(`/admin/gateway/applications/${record.applicationId}`);
          }}
        >
          {record.applicationDisplayName}
        </a>
      ),
    },
    {
      title: '路由',
      render: (_, record) => (
        <div>
          <div className="cell-main">{record.routeDisplayName}</div>
          <div className="cell-sub cell-mono">{record.routeName}</div>
        </div>
      ),
    },
    {
      title: '保护类型',
      width: 110,
      render: (_, record) => (
        <Tag color={PROTECTION_TAG_COLORS[record.protection]}>
          {PROTECTION_LABELS[record.protection]}
        </Tag>
      ),
    },
    {
      title: '资源',
      width: 240,
      render: (_, record) =>
        record.resourceIdentifier ? (
          <span className="cell-mono">{record.resourceIdentifier}</span>
        ) : (
          <span className="text-secondary">—</span>
        ),
    },
  ];

  return (
    <Panel title="引用此集群的应用与路由">
      <Table
        rowKey="routeId"
        size="middle"
        dataSource={cluster.references}
        columns={columns}
        pagination={false}
        scroll={{ x: 760 }}
        locale={{ emptyText: '还没有路由引用此集群。' }}
      />
    </Panel>
  );
}
