import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { App as AntApp, Button, Form, Input, Modal, Select, Switch, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { GatewayApplicationSummary } from '../../../api/types';
import { useGatewayApplications } from '../../../hooks';
import Page from '../../../components/layout/Page';
import PageHead from '../../../components/layout/PageHead';
import StateView from '../../../components/layout/StateView';
import PermissionGate from '../../../components/PermissionGate';
import GatewayConfigStatusBar from '../../../components/admin/gateway/GatewayConfigStatusBar';
import { notifyGatewayApply } from '../../../lib/gateway';
import { formatDateTime } from '../../../lib/format';

interface ApplicationForm {
  name: string;
  displayName: string;
  description?: string;
  enabled: boolean;
}

export default function ApplicationsPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const applications = useGatewayApplications();
  const [creating, setCreating] = useState(false);
  const [search, setSearch] = useState('');
  const [enabledFilter, setEnabledFilter] = useState<'all' | 'enabled' | 'disabled'>('all');
  const [form] = Form.useForm<ApplicationForm>();

  const visible = useMemo(() => {
    const keyword = search.trim().toLowerCase();
    return (applications.data ?? []).filter((item) => {
      const matchesKeyword =
        !keyword ||
        item.name.toLowerCase().includes(keyword) ||
        item.displayName.toLowerCase().includes(keyword);
      const matchesEnabled =
        enabledFilter === 'all' ||
        (enabledFilter === 'enabled' ? item.enabled : !item.enabled);
      return matchesKeyword && matchesEnabled;
    });
  }, [applications.data, search, enabledFilter]);

  const create = useMutation({
    mutationFn: (values: ApplicationForm) =>
      api.gateway.applications.create({
        name: values.name.trim(),
        displayName: values.displayName.trim(),
        description: values.description?.trim() || null,
        enabled: values.enabled,
      }),
    onSuccess: (result) => {
      notifyGatewayApply(message, result.apply);
      setCreating(false);
      form.resetFields();
      queryClient.invalidateQueries({ queryKey: ['gateway-applications'] });
      queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
      navigate(`/admin/gateway/applications/${result.value.summary.id}`);
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '创建失败。'),
  });

  const openCreate = () => {
    form.setFieldsValue({ enabled: true });
    setCreating(true);
  };

  const columns: ColumnsType<GatewayApplicationSummary> = [
    {
      title: '名称',
      dataIndex: 'name',
      render: (value: string, record) => (
        <div>
          <a
            className="cell-main cell-mono"
            href={`/admin/gateway/applications/${record.id}`}
            onClick={(event) => {
              event.preventDefault();
              navigate(`/admin/gateway/applications/${record.id}`);
            }}
          >
            {value}
          </a>
          <div className="cell-sub">{record.displayName}</div>
        </div>
      ),
    },
    {
      title: '路由',
      dataIndex: 'routeCount',
      width: 90,
      render: (value: number) => <span className="tabular">{value}</span>,
    },
    {
      title: '保护类型',
      width: 220,
      render: (_, record) =>
        record.routeCount === 0 ? (
          <span className="text-secondary">—</span>
        ) : (
          <span className="nowrap">
            <Tag color="purple">Bearer {record.bearerRouteCount}</Tag>
            <Tag color="blue">Session {record.sessionRouteCount}</Tag>
            <Tag>Public {record.publicRouteCount}</Tag>
          </span>
        ),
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
      render: (value: string) => (
        <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>
      ),
    },
  ];

  return (
    <Page>
      <PageHead
        title="业务应用"
        actions={
          <>
            <Button onClick={() => applications.refetch()} loading={applications.isFetching}>
              刷新
            </Button>
            <PermissionGate permission="gateway.write" fallback="hidden">
              <Button type="primary" onClick={openCreate}>
                新建业务应用
              </Button>
            </PermissionGate>
          </>
        }
      />

      <GatewayConfigStatusBar />

      <div className="filters">
        <Input
          allowClear
          placeholder="搜索名称或显示名称"
          style={{ width: 240 }}
          value={search}
          onChange={(event) => setSearch(event.target.value)}
        />
        <Select
          value={enabledFilter}
          style={{ width: 120 }}
          onChange={setEnabledFilter}
          options={[
            { value: 'all', label: '全部状态' },
            { value: 'enabled', label: '仅启用' },
            { value: 'disabled', label: '仅停用' },
          ]}
        />
        <span className="filter-count">{visible.length} 个业务应用</span>
      </div>

      {applications.isLoading ? (
        <StateView kind="loading" variant="table" rows={5} />
      ) : applications.isError ? (
        <StateView kind="error" onRetry={() => applications.refetch()} />
      ) : (
        <div className="table-wrap">
          <Table
            rowKey="id"
            size="middle"
            dataSource={visible}
            columns={columns}
            pagination={visible.length > 10 ? { pageSize: 10, showSizeChanger: false } : false}
            scroll={{ x: 860 }}
            locale={{
              emptyText: search.trim() || enabledFilter !== 'all' ? (
                <StateView
                  kind="empty"
                  title="没有匹配的业务应用"
                  action={
                    <Button
                      onClick={() => {
                        setSearch('');
                        setEnabledFilter('all');
                      }}
                    >
                      清除筛选
                    </Button>
                  }
                />
              ) : (
                <StateView
                  kind="empty"
                  title="还没有业务应用"
                  action={
                    <PermissionGate permission="gateway.write" fallback="hidden">
                      <Button type="primary" onClick={openCreate}>
                        新建业务应用
                      </Button>
                    </PermissionGate>
                  }
                />
              ),
            }}
          />
        </div>
      )}

      <Modal
        title="新建业务应用"
        open={creating}
        onCancel={() => {
          setCreating(false);
          form.resetFields();
        }}
        onOk={() => form.submit()}
        okText="创建"
        confirmLoading={create.isPending}
        width={560}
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
            name="name"
            label="名称"
            extra="小写字母、数字与连字符，创建后仍可修改；用于审计与路由标识。"
            rules={[
              { required: true, message: '请输入名称。' },
              {
                pattern: /^[a-z0-9][a-z0-9-]{0,63}$/,
                message: '只能使用小写字母、数字和连字符。',
              },
            ]}
          >
            <Input placeholder="orders" autoFocus />
          </Form.Item>
          <Form.Item
            name="displayName"
            label="显示名称"
            rules={[{ required: true, message: '请输入显示名称。' }]}
          >
            <Input placeholder="订单服务" />
          </Form.Item>
          <Form.Item name="description" label="说明">
            <Input.TextArea rows={2} maxLength={512} showCount />
          </Form.Item>
          <Form.Item name="enabled" label="启用" valuePropName="checked">
            <Switch />
          </Form.Item>
        </Form>
      </Modal>
    </Page>
  );
}
