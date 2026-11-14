import { useState } from 'react';
import {
  Alert,
  App as AntApp,
  Button,
  Card,
  Form,
  Input,
  Modal,
  Popconfirm,
  Space,
  Table,
  Tag,
  Typography,
} from 'antd';
import { KeyOutlined, PlusOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { AccountSecurity, PasskeyInfo } from '../../api/types';
import { createPasskey, describePasskeyError, isPasskeySupported } from '../../lib/webauthn';

interface Props {
  security: AccountSecurity;
}

export default function PasskeyCard({ security }: Props) {
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const [form] = Form.useForm<{ name?: string }>();
  const [adding, setAdding] = useState(false);
  const [renaming, setRenaming] = useState<PasskeyInfo | null>(null);
  const [renameForm] = Form.useForm<{ name: string }>();

  const supported = isPasskeySupported();

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ['account-security'] });
    queryClient.invalidateQueries({ queryKey: ['session'] });
  };

  const add = useMutation({
    mutationFn: async (name: string | null) => {
      const begin = await api.account.beginPasskey(name);
      const attestation = await createPasskey(begin.options);
      return api.account.completePasskey(begin.ceremonyId, attestation, name);
    },
    onSuccess: () => {
      message.success('Passkey 已添加。');
      setAdding(false);
      form.resetFields();
      refresh();
    },
    onError: (error) => {
      message.error(error instanceof ApiError ? error.message : describePasskeyError(error));
    },
  });

  const rename = useMutation({
    mutationFn: (values: { name: string }) => api.account.renamePasskey(renaming!.id, values.name),
    onSuccess: () => {
      message.success('名称已更新。');
      setRenaming(null);
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '重命名失败。'),
  });

  const remove = useMutation({
    mutationFn: (id: string) => api.account.deletePasskey(id),
    onSuccess: () => {
      message.success('Passkey 已删除。');
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  const columns: ColumnsType<PasskeyInfo> = [
    { title: '名称', dataIndex: 'name' },
    {
      title: '创建时间',
      dataIndex: 'createdAt',
      width: 180,
      render: (value: string) => new Date(value).toLocaleString('zh-CN', { hour12: false }),
    },
    {
      title: '最近使用',
      dataIndex: 'lastUsedAt',
      width: 180,
      render: (value: string | null) =>
        value ? new Date(value).toLocaleString('zh-CN', { hour12: false }) : '—',
    },
    {
      title: '无用户名登录',
      dataIndex: 'isDiscoverable',
      width: 120,
      render: (value: boolean) => (value ? <Tag color="blue">可用</Tag> : '—'),
    },
    {
      title: '操作',
      width: 140,
      render: (_, record) => (
        <Space size={4}>
          <Button
            type="link"
            size="small"
            onClick={() => {
              renameForm.setFieldsValue({ name: record.name });
              setRenaming(record);
            }}
          >
            重命名
          </Button>
          <Popconfirm
            title="删除后将无法再用该 Passkey 登录。"
            okText="删除"
            cancelText="取消"
            onConfirm={() => remove.mutate(record.id)}
          >
            <Button type="link" size="small" danger>
              删除
            </Button>
          </Popconfirm>
        </Space>
      ),
    },
  ];

  return (
    <Card
      title="Passkey"
      extra={<Tag color="blue">{security.passkeys.length} 个</Tag>}
      styles={{ body: { padding: 0 } }}
    >
      {!security.passkeyEnabled ? (
        <Alert style={{ margin: 16 }} type="warning" showIcon message="平台未启用 Passkey。" />
      ) : (
        <>
          {!supported ? (
            <Alert
              style={{ margin: 16 }}
              type="warning"
              showIcon
              message="当前浏览器不支持 Passkey。"
            />
          ) : null}

          <Table
            rowKey="id"
            size="middle"
            dataSource={security.passkeys}
            columns={columns}
            pagination={false}
            locale={{ emptyText: '还没有 Passkey' }}
          />

          <div style={{ padding: 16, borderTop: '1px solid #f0f0f0' }}>
            <Space direction="vertical" size={8}>
              <Typography.Text type="secondary">
                添加后可用指纹、面容或安全密钥登录，也可作为无用户名登录凭据。
              </Typography.Text>
              <Button
                type="primary"
                icon={<PlusOutlined />}
                disabled={!supported}
                onClick={() => setAdding(true)}
              >
                添加 Passkey
              </Button>
            </Space>
          </div>
        </>
      )}

      <Modal
        title="添加 Passkey"
        open={adding}
        onCancel={() => setAdding(false)}
        onOk={() => form.submit()}
        okText="开始注册"
        confirmLoading={add.isPending}
        destroyOnHidden
      >
        <Form
          form={form}
          layout="vertical"
          onFinish={(values) => add.mutate(values.name?.trim() || null)}
        >
          <Form.Item
            name="name"
            label="名称"
            extra="便于在列表中区分设备，例如 MacBook Touch ID、YubiKey。"
          >
            <Input placeholder="留空则使用 Passkey" autoFocus />
          </Form.Item>
        </Form>
        <Space size={8}>
          <KeyOutlined style={{ color: '#8c8c8c' }} />
          <Typography.Text type="secondary">
            点击"开始注册"后，按浏览器提示完成指纹或安全密钥验证。
          </Typography.Text>
        </Space>
      </Modal>

      <Modal
        title="重命名 Passkey"
        open={Boolean(renaming)}
        onCancel={() => setRenaming(null)}
        onOk={() => renameForm.submit()}
        okText="保存"
        confirmLoading={rename.isPending}
        destroyOnHidden
      >
        <Form form={renameForm} layout="vertical" onFinish={(values) => rename.mutate(values)}>
          <Form.Item
            name="name"
            label="名称"
            rules={[{ required: true, message: '请输入名称。' }, { max: 64 }]}
          >
            <Input autoFocus />
          </Form.Item>
        </Form>
      </Modal>
    </Card>
  );
}
