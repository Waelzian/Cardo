import { useState } from 'react';
import { Alert, App as AntApp, Button, Form, Input, Modal, Popconfirm, Space, Table, Typography } from 'antd';
import { PlusOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import Panel from '../layout/Panel';
import type { AccountSecurity, PasskeyInfo } from '../../api/types';
import { formatDateTime } from '../../lib/format';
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
      message.success('通行密钥已添加。');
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
    onError: (error) => message.error(error instanceof ApiError ? error.message : '改名没有成功，再试一次。'),
  });

  const remove = useMutation({
    mutationFn: (id: string) => api.account.deletePasskey(id),
    onSuccess: () => {
      message.success('通行密钥已删除。');
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除没有成功，再试一次。'),
  });

  const columns: ColumnsType<PasskeyInfo> = [
    { title: '名称', dataIndex: 'name' },
    {
      title: '创建时间',
      dataIndex: 'createdAt',
      width: 180,
      render: (value: string) => <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>,
    },
    {
      title: '最近使用',
      dataIndex: 'lastUsedAt',
      width: 180,
      render: (value: string | null) => (
        <span className="tabular nowrap text-secondary">{value ? formatDateTime(value) : '还没用过'}</span>
      ),
    },
    {
      title: '免登录名',
      dataIndex: 'isDiscoverable',
      width: 110,
      render: (value: boolean) => (
        <span className="text-secondary">{value ? '支持' : '—'}</span>
      ),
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
            改名
          </Button>
          <Popconfirm
            title="删除后，这台设备就不能再用它登录了。"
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
    <Panel
      title="通行密钥"
      extra={
        <span>
          <span className={`status-dot${security.passkeys.length > 0 ? '' : ' warn'}`} />
          {security.passkeys.length} 个
        </span>
      }
      flush
    >
      {!security.passkeyEnabled ? (
        <Alert style={{ margin: 24 }} type="warning" showIcon message="平台没有启用通行密钥。" />
      ) : (
        <>
          {!supported ? (
            <Alert
              style={{ margin: 24 }}
              type="warning"
              showIcon
              message="这个浏览器不支持通行密钥，换用 Chrome、Edge、Safari 或 Firefox。"
            />
          ) : null}

          <div className="table-wrap" style={{ padding: '24px 24px 0' }}>
            <Table
              rowKey="id"
              size="middle"
              dataSource={security.passkeys}
              columns={columns}
              pagination={false}
              locale={{ emptyText: '还没有通行密钥。添加后，用指纹或面容就能登录。' }}
            />
          </div>

          <div style={{ padding: 24, borderTop: '1px solid var(--rule)', marginTop: 24 }}>
            <Space direction="vertical" size={10}>
              <Typography.Text type="secondary">
                添加后可以用指纹、面容或安全密钥登录，不用记密码。
              </Typography.Text>
              <Button type="primary" icon={<PlusOutlined />} disabled={!supported} onClick={() => setAdding(true)}>
                添加通行密钥
              </Button>
            </Space>
          </div>
        </>
      )}

      <Modal
        title="添加通行密钥"
        open={adding}
        onCancel={() => setAdding(false)}
        onOk={() => form.submit()}
        okText="开始"
        confirmLoading={add.isPending}
        destroyOnHidden
      >
        <Form form={form} layout="vertical" onFinish={(values) => add.mutate(values.name?.trim() || null)}>
          <Form.Item name="name" label="给这台设备起个名字" extra="例如 MacBook 指纹、YubiKey。留空就用设备默认名称。">
            <Input autoFocus />
          </Form.Item>
        </Form>
        <Typography.Text type="secondary">
          点「开始」后，按浏览器提示验证指纹或插入安全密钥。
        </Typography.Text>
      </Modal>

      <Modal
        title="给通行密钥改名"
        open={Boolean(renaming)}
        onCancel={() => setRenaming(null)}
        onOk={() => renameForm.submit()}
        okText="保存"
        confirmLoading={rename.isPending}
        destroyOnHidden
      >
        <Form form={renameForm} layout="vertical" onFinish={(values) => rename.mutate(values)}>
          <Form.Item name="name" label="名称" rules={[{ required: true, message: '请输入名称。' }, { max: 64 }]}>
            <Input autoFocus />
          </Form.Item>
        </Form>
      </Modal>
    </Panel>
  );
}
