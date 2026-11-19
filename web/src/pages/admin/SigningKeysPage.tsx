import { App as AntApp, Button, Table, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { SigningKeyInfo } from '../../api/types';
import { useSigningKeys } from '../../hooks';
import PermissionGate from '../../components/PermissionGate';
import Page from '../../components/layout/Page';
import PageHead from '../../components/layout/PageHead';
import StateView from '../../components/layout/StateView';
import { formatDateTime } from '../../lib/format';

const statusMeta: Record<string, { label: string; dot: string }> = {
  active: { label: '当前签名', dot: '' },
  retiring: { label: '轮换保留', dot: 'warn' },
  retired: { label: '已退休', dot: 'danger' },
};

export default function SigningKeysPage() {
  const queryClient = useQueryClient();
  const { message, modal } = AntApp.useApp();
  const keys = useSigningKeys();

  const rotate = useMutation({
    mutationFn: api.signingKeys.rotate,
    onSuccess: (key) => {
      message.success(`已轮换到新密钥 ${key.kid.slice(0, 12)}…`);
      queryClient.invalidateQueries({ queryKey: ['signing-keys'] });
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '轮换失败。'),
  });

  const confirmRotate = () => {
    modal.confirm({
      title: '轮换签名密钥？',
      content: '新令牌改用新密钥签名，旧密钥进入保留期。',
      okText: '轮换',
      cancelText: '取消',
      onOk: () => rotate.mutateAsync().catch(() => undefined),
    });
  };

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
      <PageHead
        title="签名密钥"
        actions={
          <>
            <Button onClick={() => keys.refetch()} loading={keys.isFetching}>
              刷新
            </Button>
            <PermissionGate permission="signing_keys.rotate" fallback="hidden">
              <Button type="primary" loading={rotate.isPending} onClick={confirmRotate}>
                轮换密钥
              </Button>
            </PermissionGate>
          </>
        }
      />

      {keys.isLoading ? (
        <StateView kind="loading" variant="table" rows={4} />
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
                  action={
                    <PermissionGate permission="signing_keys.rotate" fallback="hidden">
                      <Button type="primary" onClick={confirmRotate}>
                        轮换密钥
                      </Button>
                    </PermissionGate>
                  }
                />
              ),
            }}
          />
        </div>
      )}
    </Page>
  );
}
