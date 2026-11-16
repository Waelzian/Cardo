import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { App as AntApp, Button, Form, Input, InputNumber, Modal, Switch, Table } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { ResourceSummary } from '../../../api/types';
import { useResources } from '../../../hooks';
import Page from '../../../components/layout/Page';
import StationHead from '../../../components/layout/StationHead';
import StateView from '../../../components/layout/StateView';
import { formatDateTime } from '../../../lib/format';

interface ResourceForm {
  identifier: string;
  displayName: string;
  description?: string;
  enabled: boolean;
  accessTokenLifetimeSeconds: number | null;
}

export default function ResourcesPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const resources = useResources();
  const [creating, setCreating] = useState(false);
  const [form] = Form.useForm<ResourceForm>();

  const create = useMutation({
    mutationFn: (values: ResourceForm) =>
      api.resources.create({
        identifier: values.identifier.trim(),
        displayName: values.displayName.trim(),
        description: values.description?.trim() || null,
        enabled: values.enabled,
        accessTokenLifetimeSeconds: values.accessTokenLifetimeSeconds ?? null,
      }),
    onSuccess: (resource) => {
      message.success('资源已创建。');
      setCreating(false);
      form.resetFields();
      queryClient.invalidateQueries({ queryKey: ['resources'] });
      queryClient.invalidateQueries({ queryKey: ['all-scopes'] });
      navigate(`/admin/resources/${resource.summary.id}`);
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '创建失败。'),
  });

  const columns: ColumnsType<ResourceSummary> = [
    {
      title: '资源标识符',
      dataIndex: 'identifier',
      render: (value: string, record) => (
        <div>
          <a
            className="cell-main cell-mono"
            href={`/admin/resources/${record.id}`}
            onClick={(event) => {
              event.preventDefault();
              navigate(`/admin/resources/${record.id}`);
            }}
          >
            {value}
          </a>
          <div className="cell-sub">{record.displayName}</div>
        </div>
      ),
    },
    {
      title: '授权范围',
      dataIndex: 'scopeCount',
      width: 100,
      render: (value: number) => <span className="tabular">{value}</span>,
    },
    {
      title: '引用应用',
      dataIndex: 'clientCount',
      width: 120,
      render: (value: number) => <span className="tabular">{value}</span>,
    },
    {
      title: '状态',
      dataIndex: 'enabled',
      width: 90,
      render: (value: boolean) => (
        <span className="nowrap">
          <span className={value ? 'status-dot' : 'status-dot danger'} />
          {value ? '启用' : '停用'}
        </span>
      ),
    },
    {
      title: '更新时间',
      dataIndex: 'updatedAt',
      width: 180,
      render: (value: string) => <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>,
    },
  ];

  return (
    <Page>
      <StationHead
        title="资源与授权范围"
        code="C-05"
        description={`共 ${resources.data?.length ?? 0} 个业务资源。`}
        actions={
          <>
            <Button onClick={() => resources.refetch()} loading={resources.isFetching}>
              刷新
            </Button>
            <Button
              type="primary"
              onClick={() => {
                form.setFieldsValue({ enabled: true, accessTokenLifetimeSeconds: null });
                setCreating(true);
              }}
            >
              新建资源
            </Button>
          </>
        }
      />

      {resources.isLoading ? (
        <StateView kind="loading" rows={5} columns={5} />
      ) : resources.isError ? (
        <StateView kind="error" onRetry={() => resources.refetch()} />
      ) : (
        <div className="table-wrap">
          <Table
            rowKey="id"
            size="middle"
            dataSource={resources.data ?? []}
            columns={columns}
            pagination={false}
            scroll={{ x: 820 }}
            locale={{
              emptyText: (
                <StateView
                  kind="empty"
                  title="还没有业务资源"
                  description="资源代表一个业务 API。为资源定义授权范围后，应用才能申请对应权限。"
                  action={
                    <Button
                      type="primary"
                      onClick={() => {
                        form.setFieldsValue({ enabled: true, accessTokenLifetimeSeconds: null });
                        setCreating(true);
                      }}
                    >
                      新建资源
                    </Button>
                  }
                />
              ),
            }}
          />
        </div>
      )}

      <Modal
        title="新建资源"
        open={creating}
        onCancel={() => {
          setCreating(false);
          form.resetFields();
        }}
        onOk={() => form.submit()}
        okText="创建"
        confirmLoading={create.isPending}
        width={620}
        destroyOnHidden
      >
        <Form
          form={form}
          layout="vertical"
          requiredMark={false}
          initialValues={{ enabled: true }}
          onFinish={(values) => create.mutate(values)}
        >
          <Form.Item
            name="identifier"
            label="资源标识符"
            extra="固定格式 urn:mc609:resource:<slug>，slug 使用小写字母、数字、点、下划线或连字符。创建后不可更改。"
            rules={[
              { required: true, message: '请输入资源标识符。' },
              { pattern: /^urn:mc609:resource:[a-z0-9][a-z0-9._-]*$/, message: '格式不正确。' },
            ]}
          >
            <Input placeholder="urn:mc609:resource:orders" autoFocus />
          </Form.Item>

          <Form.Item name="displayName" label="显示名称" rules={[{ required: true, message: '请输入显示名称。' }]}>
            <Input placeholder="订单 API" />
          </Form.Item>

          <Form.Item name="description" label="说明">
            <Input.TextArea rows={2} maxLength={512} showCount />
          </Form.Item>

          <Form.Item name="accessTokenLifetimeSeconds" label="访问凭证默认有效期（秒）" extra="留空使用平台默认值。">
            <InputNumber min={60} max={3600} step={60} style={{ width: 180 }} placeholder="平台默认" />
          </Form.Item>

          <Form.Item name="enabled" label="启用" valuePropName="checked">
            <Switch />
          </Form.Item>
        </Form>
      </Modal>
    </Page>
  );
}
