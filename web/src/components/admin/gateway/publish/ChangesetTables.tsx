import { Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type {
  GatewayAffectedEntry,
  GatewayChangeEntry,
} from '../../../../api/types';
import {
  CHANGE_KIND_LABELS,
  CHANGE_OPERATION_META,
} from '../../../../lib/gatewayPublish';

/** 差异表格：变更集页与发布记录详情共用同一渲染。 */
export function ChangesTable({ changes }: { changes: GatewayChangeEntry[] }) {
  const columns: ColumnsType<GatewayChangeEntry> = [
    {
      title: '类型',
      dataIndex: 'kind',
      width: 100,
      render: (value: GatewayChangeEntry['kind']) => CHANGE_KIND_LABELS[value],
    },
    {
      title: '对象',
      dataIndex: 'name',
      render: (value: string, record) => (
        <div>
          <span className="cell-main cell-mono">{value}</span>
          {record.displayName && record.displayName !== value ? (
            <div className="cell-sub">{record.displayName}</div>
          ) : null}
        </div>
      ),
    },
    {
      title: '操作',
      dataIndex: 'operation',
      width: 80,
      render: (value: GatewayChangeEntry['operation']) => (
        <Tag color={CHANGE_OPERATION_META[value].color}>
          {CHANGE_OPERATION_META[value].label}
        </Tag>
      ),
    },
    {
      title: '变更字段',
      dataIndex: 'fields',
      render: (_, record) => (
        <span className="text-secondary">
          {record.fields.map((field) => field.label).join('、')}
        </span>
      ),
    },
    {
      title: '运行面影响',
      dataIndex: 'runtimeImpact',
      width: 130,
      render: (value: boolean, record) =>
        value ? (
          <span className="nowrap">
            <span className="status-dot info" />
            影响
          </span>
        ) : (
          <span className="nowrap text-secondary">
            <span className="status-dot neutral" />
            不影响{record.runtimeImpactReason ? `（${record.runtimeImpactReason}）` : ''}
          </span>
        ),
    },
  ];

  return (
    <div className="table-wrap">
      <Table
        rowKey={(record) => `${record.kind}:${record.id}`}
        size="small"
        dataSource={changes}
        columns={columns}
        pagination={false}
        expandable={{
          rowExpandable: (record) => record.fields.length > 0,
          expandedRowRender: (record) => (
            <div className="gateway-diff-fields">
              {record.fields.map((field) => (
                <div key={field.field} className="gateway-diff-field">
                  <span className="gateway-diff-label">{field.label}</span>
                  <span className="gateway-diff-value old">
                    {field.oldValue ?? '—'}
                  </span>
                  <span className="gateway-diff-arrow" aria-hidden="true">
                    →
                  </span>
                  <span className="gateway-diff-value new">{field.newValue ?? '—'}</span>
                </div>
              ))}
            </div>
          ),
        }}
      />
    </div>
  );
}

export function AffectedTable({ affected }: { affected: GatewayAffectedEntry[] }) {
  const columns: ColumnsType<GatewayAffectedEntry> = [
    {
      title: '路由',
      dataIndex: 'name',
      render: (value: string, record) => (
        <div>
          <span className="cell-main cell-mono">{value}</span>
          <div className="cell-sub">{record.displayName}</div>
        </div>
      ),
    },
    {
      title: '所属应用',
      dataIndex: 'applicationName',
      width: 160,
      render: (value: string) => <span className="cell-mono">{value}</span>,
    },
    {
      title: '影响原因',
      dataIndex: 'reason',
      render: (value: string) => <span className="text-secondary">{value}</span>,
    },
  ];

  return (
    <div className="table-wrap">
      <Table
        rowKey={(record) => `${record.kind}:${record.id}`}
        size="small"
        dataSource={affected}
        columns={columns}
        pagination={false}
      />
    </div>
  );
}
