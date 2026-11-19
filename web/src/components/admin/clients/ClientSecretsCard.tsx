import { useState } from 'react';
import {
  Alert,
  App as AntApp,
  Button,
  Modal,
  Popconfirm,
  Space,
  Table,
  Tag,
  Typography,
} from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import { useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import type { ClientDetail, ClientSecretInfo } from '../../../api/types';
import Panel from '../../layout/Panel';
import PermissionGate from '../../PermissionGate';

export default function ClientSecretsCard({
  client,
  onSaved,
}: {
  client: ClientDetail;
  onSaved: () => void;
}) {
  const { message } = AntApp.useApp();
  const session = useSession();
  const canWrite = hasPermission(session.data, 'clients.write');
  const [plaintext, setPlaintext] = useState<string | null>(null);
  const confidential = client.summary.type === 'web' || client.summary.type === 'service';
  const activeCount = client.secrets.filter((secret) => !secret.revokedAt).length;

  const create = useMutation({
    mutationFn: () => api.clients.createSecret(client.summary.id),
    onSuccess: (secret) => {
      setPlaintext(secret.clientSecret);
      onSaved();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '生成密钥失败。'),
  });

  const revoke = useMutation({
    mutationFn: (secretId: string) => api.clients.revokeSecret(client.summary.id, secretId),
    onSuccess: () => {
      message.success('密钥已撤销。');
      onSaved();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '撤销失败。'),
  });

  const columns: ColumnsType<ClientSecretInfo> = [
    {
      title: '提示',
      dataIndex: 'hint',
      render: (value: string) => <Typography.Text code>{value}…</Typography.Text>,
    },
    {
      title: '创建时间',
      dataIndex: 'createdAt',
      width: 180,
      render: (value: string) => new Date(value).toLocaleString('zh-CN', { hour12: false }),
    },
    {
      title: '状态',
      dataIndex: 'revokedAt',
      width: 100,
      render: (value: string | null) =>
        value ? <Tag>已撤销</Tag> : <Tag color="green">可用</Tag>,
    },
    ...(canWrite
      ? [
          {
            title: '操作',
            width: 100,
            render: (_: unknown, record: ClientSecretInfo) =>
              record.revokedAt ? null : (
                <Popconfirm
                  title={activeCount <= 1 ? '这是最后一个可用密钥，撤销后应用将无法认证。' : '确定撤销这个密钥？'}
                  okText="撤销"
                  cancelText="取消"
                  onConfirm={() => revoke.mutate(record.id)}
                >
                  <Button type="link" size="small" danger>
                    撤销
                  </Button>
                </Popconfirm>
              ),
          },
        ]
      : []),
  ];

  if (!confidential) {
    return (
      <Panel title="应用密钥">
        <Alert
          type="info"
          showIcon
          message="公开应用不持有应用密钥"
        />
      </Panel>
    );
  }

  return (
    <Panel title="应用密钥">
      <Space direction="vertical" size={16} style={{ width: '100%' }}>
        <Alert
          type="info"
          showIcon
          message="应用密钥只在创建时显示一次。"
        />

        <Space style={{ width: '100%', justifyContent: 'space-between' }}>
          <Typography.Text strong>{activeCount} 个可用密钥</Typography.Text>
          <PermissionGate permission="clients.write" fallback="hidden">
            <Button type="primary" onClick={() => create.mutate()} loading={create.isPending}>
              新建密钥
            </Button>
          </PermissionGate>
        </Space>

        <Table
          rowKey="id"
          size="middle"
          dataSource={client.secrets}
          columns={columns}
          pagination={false}
          scroll={{ x: 560 }}
          locale={{ emptyText: '还没有密钥' }}
        />
      </Space>

      <Modal
        title="新的应用密钥"
        open={Boolean(plaintext)}
        onCancel={() => setPlaintext(null)}
        footer={
          <Button type="primary" onClick={() => setPlaintext(null)}>
            我已保存
          </Button>
        }
        maskClosable={false}
        keyboard={false}
      >
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 16 }}
          message="密钥只显示一次。关闭后无法再次查看。"
        />
        <Typography.Paragraph copyable={{ text: plaintext ?? '' }} code style={{ marginBottom: 0 }}>
          {plaintext}
        </Typography.Paragraph>
      </Modal>
    </Panel>
  );
}
