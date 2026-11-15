import { Alert, App as AntApp, Button, Card, Space, Table, Tag, Typography } from 'antd';
import { ReloadOutlined, SafetyOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { SigningKeyInfo } from '../../api/types';
import { useSigningKeys } from '../../hooks';

const statusMeta: Record<string, { label: string; color: string }> = {
  active: { label: '当前签名', color: 'green' },
  retiring: { label: '轮换保留', color: 'gold' },
  retired: { label: '已退休', color: 'default' },
};

export default function SigningKeysPage() {
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const keys = useSigningKeys();

  const rotate = useMutation({
    mutationFn: api.signingKeys.rotate,
    onSuccess: (key) => {
      message.success(`已轮换到新密钥 ${key.kid.slice(0, 12)}…`);
      queryClient.invalidateQueries({ queryKey: ['signing-keys'] });
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '轮换失败。'),
  });

  const columns: ColumnsType<SigningKeyInfo> = [
    {
      title: 'kid',
      dataIndex: 'kid',
      render: (value: string) => (
        <Typography.Text code copyable={{ text: value }} style={{ fontSize: 12 }}>
          {value}
        </Typography.Text>
      ),
    },
    { title: '算法', dataIndex: 'algorithm', width: 100 },
    {
      title: '状态',
      dataIndex: 'status',
      width: 120,
      render: (value: string) => {
        const meta = statusMeta[value] ?? { label: value, color: 'default' };
        return <Tag color={meta.color}>{meta.label}</Tag>;
      },
    },
    {
      title: '创建时间',
      dataIndex: 'createdAt',
      width: 180,
      render: (value: string) => new Date(value).toLocaleString('zh-CN', { hour12: false }),
    },
    {
      title: '旧钥保留至',
      dataIndex: 'retireAt',
      width: 180,
      render: (value: string | null) =>
        value ? new Date(value).toLocaleString('zh-CN', { hour12: false }) : '—',
    },
  ];

  return (
    <Space direction="vertical" size={16} style={{ width: '100%' }}>
      <Space style={{ width: '100%', justifyContent: 'space-between' }}>
        <Typography.Title level={4} style={{ margin: 0 }}>
          签名密钥
        </Typography.Title>
        <Space>
          <Button icon={<ReloadOutlined />} onClick={() => keys.refetch()} loading={keys.isFetching}>
            刷新
          </Button>
          <Button
            type="primary"
            icon={<SafetyOutlined />}
            loading={rotate.isPending}
            onClick={() => rotate.mutate()}
          >
            轮换密钥
          </Button>
        </Space>
      </Space>

      <Alert
        type="info"
        showIcon
        message="ID Token 使用 RS256 签名，公钥通过 JWKS 发布。"
        description="轮换后新密钥立即生效；旧密钥保留 24 小时，让已签发的 ID Token 继续可验证。私钥只以密文形式存储。"
      />

      <Card styles={{ body: { padding: 0 } }}>
        <Table
          rowKey="kid"
          size="middle"
          loading={keys.isLoading}
          dataSource={keys.data ?? []}
          columns={columns}
          pagination={false}
          locale={{ emptyText: '还没有签名密钥' }}
        />
      </Card>
    </Space>
  );
}
