import { Button, Popconfirm, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { SessionInfo } from '../api/types';
import StateView from './layout/StateView';
import { formatDateTime } from '../lib/format';

interface Props {
  sessions: SessionInfo[];
  loading?: boolean;
  error?: boolean;
  onRetry?: () => void;
  onRevoke?: (sid: string) => void;
  revoking?: string | null;
}

const authMethodLabel: Record<string, string> = {
  password: '密码',
  passkey: '通行密钥',
};

const amrLabel: Record<string, string> = {
  pwd: '密码',
  otp: '验证器',
  fido: '通行密钥',
};

export default function SessionTable({ sessions, loading, error, onRetry, onRevoke, revoking }: Props) {
  const columns: ColumnsType<SessionInfo> = [
    {
      title: '设备',
      width: 280,
      render: (_, record) => (
        <div>
          <div className="cell-main">
            {record.device ?? '未知设备'}
            {record.isCurrent ? (
              <Tag color="blue" style={{ marginLeft: 8 }}>
                当前会话
              </Tag>
            ) : null}
          </div>
          <div className="cell-sub">
            {[record.browser, record.os].filter(Boolean).join(' · ') || '未知应用'}
          </div>
        </div>
      ),
    },
    {
      title: '来源 IP',
      dataIndex: 'ip',
      width: 140,
      render: (value: string | null) => <span className="mono text-secondary">{value ?? '—'}</span>,
    },
    {
      title: '认证方式',
      width: 140,
      render: (_, record) => {
        const factors = record.amr.map((item) => amrLabel[item] ?? item).join(' + ');
        return factors || authMethodLabel[record.authMethod] || record.authMethod;
      },
    },
    {
      title: '最后活动',
      dataIndex: 'lastSeenAt',
      width: 180,
      render: (value: string) => <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>,
    },
    {
      title: '空闲到期',
      dataIndex: 'expiresAt',
      width: 180,
      render: (value: string) => <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>,
    },
    {
      title: '绝对到期',
      dataIndex: 'absoluteExpiresAt',
      width: 180,
      render: (value: string) => <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>,
    },
  ];

  if (onRevoke) {
    columns.push({
      title: '操作',
      width: 110,
      render: (_, record) => (
        <Popconfirm
          title={record.isCurrent ? '结束当前会话会立即退出登录。' : '结束这个会话？'}
          okText="结束"
          cancelText="取消"
          onConfirm={() => onRevoke(record.id)}
        >
          <Button size="small" danger type="text" loading={revoking === record.id}>
            结束会话
          </Button>
        </Popconfirm>
      ),
    });
  }

  return (
    <div className="table-wrap">
      <Table
        rowKey="id"
        size="middle"
        loading={loading}
        dataSource={error ? [] : sessions}
        columns={columns}
        pagination={false}
        scroll={{ x: 1100 }}
        locale={{
          emptyText: error ? (
            <StateView kind="error" onRetry={onRetry} />
          ) : (
            <StateView kind="empty" title="没有活动会话" />
          ),
        }}
      />
    </div>
  );
}
