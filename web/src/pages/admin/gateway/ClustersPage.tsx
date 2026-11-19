import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { App as AntApp, Button, Form, Input, Modal, Select, Switch, Table } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { GatewayClusterSummary } from '../../../api/types';
import { useGatewayClusters } from '../../../hooks';
import Page from '../../../components/layout/Page';
import PageHead from '../../../components/layout/PageHead';
import StateView from '../../../components/layout/StateView';
import PermissionGate from '../../../components/PermissionGate';
import GatewayConfigStatusBar from '../../../components/admin/gateway/GatewayConfigStatusBar';
import { notifyGatewayApply } from '../../../lib/gateway';
import { formatDateTime } from '../../../lib/format';

interface ClusterForm {
  name: string;
  displayName: string;
  description?: string;
  enabled: boolean;
}

export default function ClustersPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const clusters = useGatewayClusters();
  const [creating, setCreating] = useState(false);
  const [search, setSearch] = useState('');
  const [enabledFilter, setEnabledFilter] = useState<'all' | 'enabled' | 'disabled'>('all');
  const [form] = Form.useForm<ClusterForm>();

  const visible = useMemo(() => {
    const keyword = search.trim().toLowerCase();
    return (clusters.data ?? []).filter((item) => {
      const matchesKeyword =
        !keyword ||
        item.name.toLowerCase().includes(keyword) ||
        item.displayName.toLowerCase().includes(keyword);
      const matchesEnabled =
        enabledFilter === 'all' ||
        (enabledFilter === 'enabled' ? item.enabled : !item.enabled);
      return matchesKeyword && matchesEnabled;
    });
  }, [clusters.data, search, enabledFilter]);

  const create = useMutation({
    mutationFn: (values: ClusterForm) =>
      api.gateway.clusters.create({
        name: values.name.trim(),
        displayName: values.displayName.trim(),
        description: values.description?.trim() || null,
        enabled: values.enabled,
        metadata: {},
      }),
    onSuccess: (result) => {
      notifyGatewayApply(message, result.apply);
      setCreating(false);
      form.resetFields();
      queryClient.invalidateQueries({ queryKey: ['gateway-clusters'] });
      queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
      navigate(`/admin/gateway/clusters/${result.value.summary.id}`);
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '创建失败。'),
  });

  const openCreate = () => {
    form.setFieldsValue({ enabled: true });
    setCreating(true);
  };

  const columns: ColumnsType<GatewayClusterSummary> = [
    {
      title: '名称',
      dataIndex: 'name',
      render: (value: string, record) => (
        <div>
          <a
            className="cell-main cell-mono"
            href={`/admin/gateway/clusters/${record.id}`}
            onClick={(event) => {
              event.preventDefault();
              navigate(`/admin/gateway/clusters/${record.id}`);
            }}
          >
            {value}
          </a>
          <div className="cell-sub">{record.displayName}</div>
        </div>
      ),
    },
    {
      title: '目标实例',
      width: 140,
      render: (_, record) => (
        <span className="tabular">
          {record.enabledDestinationCount} / {record.destinationCount}
        </span>
      ),
    },
    {
      title: '引用路由',
      dataIndex: 'referencedRouteCount',
      width: 110,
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
      render: (value: string) => (
        <span className="tabular nowrap text-secondary">{formatDateTime(value)}</span>
      ),
    },
  ];

  return (
    <Page>
      <PageHead
        title="上游集群"
        actions={
          <>
            <Button onClick={() => clusters.refetch()} loading={clusters.isFetching}>
              刷新
            </Button>
            <PermissionGate permission="gateway.write" fallback="hidden">
              <Button type="primary" onClick={openCreate}>
                新建上游集群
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
        <span className="filter-count">{visible.length} 个集群</span>
      </div>

      {clusters.isLoading ? (
        <StateView kind="loading" variant="table" rows={5} />
      ) : clusters.isError ? (
        <StateView kind="error" onRetry={() => clusters.refetch()} />
      ) : (
        <div className="table-wrap">
          <Table
            rowKey="id"
            size="middle"
            dataSource={visible}
            columns={columns}
            pagination={visible.length > 10 ? { pageSize: 10, showSizeChanger: false } : false}
            scroll={{ x: 820 }}
            locale={{
              emptyText: search.trim() || enabledFilter !== 'all' ? (
                <StateView
                  kind="empty"
                  title="没有匹配的上游集群"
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
                  title="还没有上游集群"
                  action={
                    <PermissionGate permission="gateway.write" fallback="hidden">
                      <Button type="primary" onClick={openCreate}>
                        新建上游集群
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
        title="新建上游集群"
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
            rules={[
              { required: true, message: '请输入名称。' },
              {
                pattern: /^[a-z0-9][a-z0-9-]{0,63}$/,
                message: '只能使用小写字母、数字和连字符。',
              },
            ]}
          >
            <Input placeholder="orders-local" autoFocus />
          </Form.Item>
          <Form.Item
            name="displayName"
            label="显示名称"
            rules={[{ required: true, message: '请输入显示名称。' }]}
          >
            <Input placeholder="订单服务本地集群" />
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
