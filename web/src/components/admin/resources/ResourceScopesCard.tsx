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
import { PlusOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import { useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { ResourceDetail, ScopeInfo } from '../../../api/types';

interface CreateScopeForm {
  name: string;
  displayName: string;
  description?: string;
}

interface EditScopeForm {
  displayName: string;
  description?: string;
}

export default function ResourceScopesCard({
  resource,
  onSaved,
}: {
  resource: ResourceDetail;
  onSaved: () => void;
}) {
  const { message } = AntApp.useApp();
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<ScopeInfo | null>(null);
  const [createForm] = Form.useForm<CreateScopeForm>();
  const [editForm] = Form.useForm<EditScopeForm>();

  const close = () => {
    setCreating(false);
    setEditing(null);
    createForm.resetFields();
    editForm.resetFields();
  };

  const create = useMutation({
    mutationFn: (values: CreateScopeForm) =>
      api.resources.createScope(resource.summary.id, {
        name: values.name.trim(),
        displayName: values.displayName.trim(),
        description: values.description?.trim() || null,
      }),
    onSuccess: () => {
      message.success('Scope 已创建。');
      close();
      onSaved();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '创建失败。'),
  });

  const update = useMutation({
    mutationFn: (values: EditScopeForm) =>
      api.resources.updateScope(editing!.id, {
        displayName: values.displayName.trim(),
        description: values.description?.trim() || null,
      }),
    onSuccess: () => {
      message.success('Scope 已更新。');
      close();
      onSaved();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '保存失败。'),
  });

  const remove = useMutation({
    mutationFn: (id: string) => api.resources.removeScope(id),
    onSuccess: () => {
      message.success('Scope 已删除。');
      onSaved();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  const columns: ColumnsType<ScopeInfo> = [
    {
      title: 'Scope 名',
      dataIndex: 'name',
      render: (value: string, record) => (
        <Space size={6}>
          <Typography.Text code>{value}</Typography.Text>
          {record.isBuiltin ? <Tag>内置</Tag> : null}
        </Space>
      ),
    },
    { title: '显示名称', dataIndex: 'displayName' },
    {
      title: '说明',
      dataIndex: 'description',
      render: (value: string | null) => value ?? '—',
    },
    { title: '引用客户端', dataIndex: 'clientCount', width: 110 },
    {
      title: '操作',
      width: 140,
      render: (_, record) => (
        <Space size={4}>
          <Button
            type="link"
            size="small"
            onClick={() => {
              editForm.setFieldsValue({
                displayName: record.displayName,
                description: record.description ?? undefined,
              });
              setEditing(record);
            }}
          >
            编辑
          </Button>
          <Popconfirm
            title="删除后新的授权请求不能再申请该 Scope；已签发令牌保留到过期。"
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
    <Card>
      <Space direction="vertical" size={16} style={{ width: '100%' }}>
        <Alert
          type="info"
          showIcon
          message="Scope 名全局唯一，创建后不可更改。"
          description="业务 Scope 属于当前资源；客户端只能申请管理员给它的 Scope 上限。"
        />

        <Space style={{ width: '100%', justifyContent: 'space-between' }}>
          <Typography.Text strong>{resource.scopes.length} 个 Scope</Typography.Text>
          <Button
            type="primary"
            icon={<PlusOutlined />}
            onClick={() => {
              createForm.resetFields();
              setCreating(true);
            }}
          >
            新建 Scope
          </Button>
        </Space>

        <Table
          rowKey="id"
          size="middle"
          dataSource={resource.scopes}
          columns={columns}
          pagination={false}
          locale={{
            emptyText: (
              <Space direction="vertical" size={8} style={{ padding: 24 }}>
                <Typography.Text strong>还没有 Scope</Typography.Text>
                <Typography.Text type="secondary">
                  例如 orders.read / orders.write。Scope 是客户端申请权限的最小单位。
                </Typography.Text>
                <Button type="primary" onClick={() => setCreating(true)}>
                  新建 Scope
                </Button>
              </Space>
            ),
          }}
        />
      </Space>

      <Modal
        title="新建 Scope"
        open={creating}
        onCancel={close}
        onOk={() => createForm.submit()}
        okText="创建"
        confirmLoading={create.isPending}
        destroyOnHidden
      >
        <Form
          form={createForm}
          layout="vertical"
          requiredMark={false}
          onFinish={(values) => create.mutate(values)}
        >
          <Form.Item
            name="name"
            label="Scope 名"
            extra="全局唯一，建议用 orders.read 这类前缀。创建后不可更改。"
            rules={[
              { required: true, message: '请输入 Scope 名。' },
              { pattern: /^[A-Za-z0-9][A-Za-z0-9._:-]*$/, message: '格式不正确。' },
            ]}
          >
            <Input placeholder="orders.read" autoFocus />
          </Form.Item>

          <Form.Item name="displayName" label="显示名称" rules={[{ required: true, message: '请输入显示名称。' }]}>
            <Input placeholder="读取订单" />
          </Form.Item>

          <Form.Item name="description" label="说明">
            <Input.TextArea rows={2} maxLength={512} showCount />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        title={`编辑 Scope · ${editing?.name ?? ''}`}
        open={Boolean(editing)}
        onCancel={close}
        onOk={() => editForm.submit()}
        okText="保存"
        confirmLoading={update.isPending}
        destroyOnHidden
      >
        <Form
          form={editForm}
          layout="vertical"
          requiredMark={false}
          onFinish={(values) => update.mutate(values)}
        >
          <Form.Item name="displayName" label="显示名称" rules={[{ required: true, message: '请输入显示名称。' }]}>
            <Input />
          </Form.Item>
          <Form.Item name="description" label="说明">
            <Input.TextArea rows={2} maxLength={512} showCount />
          </Form.Item>
        </Form>
      </Modal>
    </Card>
  );
}
