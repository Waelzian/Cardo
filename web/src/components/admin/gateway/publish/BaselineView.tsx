import { Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { GatewayBaselineView } from '../../../../api/types';
import { PROTECTION_LABELS } from '../../../../lib/gateway';

/** 发布记录携带的管理状态基线只读视图。 */
export function BaselineView({ baseline }: { baseline: GatewayBaselineView }) {
  const appColumns: ColumnsType<GatewayBaselineView['applications'][number]> = [
    {
      title: '名称',
      dataIndex: 'name',
      render: (value: string, record) => (
        <div>
          <span className="cell-main cell-mono">{value}</span>
          <div className="cell-sub">{record.displayName}</div>
        </div>
      ),
    },
    {
      title: '状态',
      dataIndex: 'enabled',
      width: 80,
      render: (value: boolean) => (value ? '启用' : '停用'),
    },
  ];

  const clusterColumns: ColumnsType<GatewayBaselineView['clusters'][number]> = [
    {
      title: '名称',
      dataIndex: 'name',
      render: (value: string, record) => (
        <div>
          <span className="cell-main cell-mono">{value}</span>
          <div className="cell-sub">{record.displayName}</div>
        </div>
      ),
    },
    {
      title: '状态',
      dataIndex: 'enabled',
      width: 80,
      render: (value: boolean) => (value ? '启用' : '停用'),
    },
  ];

  const destinationColumns: ColumnsType<GatewayBaselineView['destinations'][number]> = [
    { title: '名称', dataIndex: 'name' },
    { title: '地址', dataIndex: 'address', render: (value: string) => <span className="cell-mono">{value}</span> },
    {
      title: '状态',
      dataIndex: 'enabled',
      width: 80,
      render: (value: boolean) => (value ? '启用' : '停用'),
    },
  ];

  const routeColumns: ColumnsType<GatewayBaselineView['routes'][number]> = [
    {
      title: '名称',
      dataIndex: 'name',
      render: (value: string, record) => (
        <div>
          <span className="cell-main cell-mono">{value}</span>
          <div className="cell-sub">{record.displayName}</div>
        </div>
      ),
    },
    {
      title: '匹配',
      dataIndex: 'pathPrefix',
      render: (_, record) => {
        const path = record.pathPrefix ?? record.pathPattern ?? '所有路径';
        return record.hosts.length > 0
          ? `${record.hosts.join('、')} ${path}`
          : path;
      },
    },
    {
      title: '保护类型',
      dataIndex: 'protection',
      width: 100,
      render: (value: keyof typeof PROTECTION_LABELS) => (
        <Tag>{PROTECTION_LABELS[value] ?? value}</Tag>
      ),
    },
    {
      title: '状态',
      dataIndex: 'enabled',
      width: 80,
      render: (value: boolean) => (value ? '启用' : '停用'),
    },
  ];

  return (
    <div className="stack">
      <SectionTable title={`业务应用（${baseline.applications.length}）`}
        dataSource={baseline.applications}
        columns={appColumns}
      />
      <SectionTable title={`路由（${baseline.routes.length}）`}
        dataSource={baseline.routes}
        columns={routeColumns}
      />
      <SectionTable title={`上游集群（${baseline.clusters.length}）`}
        dataSource={baseline.clusters}
        columns={clusterColumns}
      />
      <SectionTable title={`目标实例（${baseline.destinations.length}）`}
        dataSource={baseline.destinations}
        columns={destinationColumns}
      />
    </div>
  );
}

function SectionTable<T extends { id: string }>(props: {
  title: string;
  dataSource: T[];
  columns: ColumnsType<T>;
}) {
  return (
    <div>
      <h2 className="section-title">{props.title}</h2>
      <div className="table-wrap">
        <Table
          rowKey="id"
          size="small"
          dataSource={props.dataSource}
          columns={props.columns}
          pagination={false}
          locale={{ emptyText: '无' }}
        />
      </div>
    </div>
  );
}
