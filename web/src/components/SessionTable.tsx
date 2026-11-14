import { Button, Popconfirm, Space, Table, Tag, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { DesktopOutlined } from '@ant-design/icons';
import type { SessionInfo } from '../api/types';

interface Props {
  sessions: SessionInfo[];
  loading?: boolean;
  onRevoke?: (sid: string) => void;
  revoking?: string | null;
}

const authMethodLabel: Record<string, string> = {
  password: '密码',
  passkey: 'Passkey',
};

const amrLabel: Record<string, string> = {
  pwd: '密码',
  otp: 'TOTP',
  fido: 'Passkey',
};

export default function SessionTable({ sessions, loading, onRevoke, revoking }: Props) {
  const columns: ColumnsType<SessionInfo> = [
    {
      title: '设备',
      width: 280,
      render: (_, record) => (
        <Space direction="vertical" size={0}>
          <Space size={6} style={{ whiteSpace: 'nowrap' }}>
            <DesktopOutlined style={{ color: '#8c8c8c' }} />
            <Typography.Text>{record.device ?? '未知设备'}</Typography.Text>
            {record.isCurrent ? <Tag color="blue">当前会话</Tag> : null}
          </Space>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {[record.browser, record.os].filter(Boolean).join(' · ') || '未知客户端'}
          </Typography.Text>
        </Space>
      ),
    },
    {
      title: '来源 IP',
      dataIndex: 'ip',
      width: 140,
      render: (value: string | null) => value ?? '—',
    },
    {
      title: '认证方式',
      width: 130,
      render: (_, record) => {
        const factors = record.amr.map((item) => amrLabel[item] ?? item).join(' + ');
        return <Typography.Text>{factors || authMethodLabel[record.authMethod] || record.authMethod}</Typography.Text>;
      },
    },
    {
      title: '最后活动',
      dataIndex: 'lastSeenAt',
      width: 170,
      render: (value: string) => (
        <span style={{ whiteSpace: 'nowrap' }}>
          {new Date(value).toLocaleString('zh-CN', { hour12: false })}
        </span>
      ),
    },
    {
      title: '过期时间',
      dataIndex: 'expiresAt',
      width: 170,
      render: (value: string) => (
        <span style={{ whiteSpace: 'nowrap' }}>
          {new Date(value).toLocaleString('zh-CN', { hour12: false })}
        </span>
      ),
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
    <Table
      rowKey="id"
      size="middle"
      loading={loading}
      dataSource={sessions}
      columns={columns}
      pagination={false}
      locale={{ emptyText: '没有活动会话' }}
    />
  );
}
