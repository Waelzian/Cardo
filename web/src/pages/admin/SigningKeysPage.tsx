import { Alert, App as AntApp, Button, Table, Tag, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { SigningKeyInfo } from '../../api/types';
import { useSigningKeys } from '../../hooks';
import Page from '../../components/layout/Page';
import StationHead from '../../components/layout/StationHead';
import StateView from '../../components/layout/StateView';
import { formatDateTime } from '../../lib/format';

const statusMeta: Record<string, { label: string; dot: string }> = {
  active: { label: '当前签名', dot: '' },
  retiring: { label: '轮换保留', dot: 'warn' },
  retired: { label: '已退休', dot: 'danger' },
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
      width: 130,
      render: (value: string) => {
        const meta = statusMeta[value] ?? { label: value, dot: '' };
        return (
          <span className="nowrap">
            <span className={`status-dot ${meta.dot}`} />
            {meta.label}
          </span>
        );
      },
    },
    {
      title: '创建时间',
      dataIndex: 'createdAt',
      width: 180,
      render: (value: string) => <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>,
    },
    {
      title: '旧钥保留至',
      dataIndex: 'retireAt',
      width: 180,
      render: (value: string | null) => (
        <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>
      ),
    },
  ];

  return (
    <Page>
      <StationHead
        title="签名密钥"
        code="C-07"
        description={
          keys.data?.length
            ? `当前密钥 ${keys.data.find((item) => item.status === 'active')?.kid.slice(0, 12) ?? '—'}…`
            : '正在读取密钥。'
        }
        actions={
          <>
            <Button onClick={() => keys.refetch()} loading={keys.isFetching}>
              刷新
            </Button>
            <Button type="primary" loading={rotate.isPending} onClick={() => rotate.mutate()}>
              轮换密钥
            </Button>
          </>
        }
      />

      <Alert
        type="info"
        showIcon
        style={{ margin: '0 0 16px' }}
        message="密钥负责给登录凭证签名。"
        description="轮换后新密钥立即生效，旧密钥保留 24 小时，让已经签发的登录凭证仍可验证。私钥只以密文形式保存。"
      />

      {keys.isLoading ? (
        <StateView kind="loading" rows={4} columns={4} />
      ) : keys.isError ? (
        <StateView kind="error" onRetry={() => keys.refetch()} />
      ) : (
        <div className="table-wrap">
          <Table
            rowKey="kid"
            size="middle"
            dataSource={keys.data ?? []}
            columns={columns}
            pagination={false}
            scroll={{ x: 760 }}
            locale={{
              emptyText: (
                <StateView
                  kind="empty"
                  title="还没有签名密钥"
                  description="初始化平台时会生成第一把，先完成初始化。"
                />
              ),
            }}
          />
        </div>
      )}
    </Page>
  );
}
