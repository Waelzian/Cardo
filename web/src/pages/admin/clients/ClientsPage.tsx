import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  Alert,
  App as AntApp,
  Button,
  Card,
  Input,
  Modal,
  Select,
  Space,
  Table,
  Tag,
  Typography,
} from 'antd';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons';
import type { ColumnsType } from 'antd/es/table';
import { useQueryClient } from '@tanstack/react-query';
import { api } from '../../../api';
import type { ClientSummary, OidcClientType } from '../../../api/types';
import { useClients } from '../../../hooks';
import CreateClientModal from '../../../components/admin/clients/CreateClientModal';

const typeMeta: Record<OidcClientType, { label: string; color: string }> = {
  web: { label: '服务端 Web', color: 'blue' },
  spa: { label: '浏览器 SPA', color: 'cyan' },
  native: { label: '原生应用', color: 'geekblue' },
  device: { label: '设备', color: 'purple' },
  service: { label: '服务', color: 'gold' },
};

const grantLabels: Record<string, string> = {
  authorization_code: '授权码',
  refresh_token: '刷新令牌',
  client_credentials: '客户端凭据',
  'urn:ietf:params:oauth:grant-type:device_code': '设备码',
};

export default function ClientsPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const [search, setSearch] = useState('');
  const [type, setType] = useState<string | undefined>();
  const [enabled, setEnabled] = useState<boolean | undefined>();
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [secret, setSecret] = useState<{ clientId: string; value: string } | null>(null);

  const query = useMemo(
    () => ({ search: search.trim() || undefined, type, enabled, page, pageSize: 20 }),
    [search, type, enabled, page],
  );

  const clients = useClients(query);

  const columns: ColumnsType<ClientSummary> = [
    {
      title: 'client_id',
      dataIndex: 'clientId',
      render: (value: string, record) => (
        <Space direction="vertical" size={0}>
          <Typography.Link onClick={() => navigate(`/admin/clients/${record.id}`)}>{value}</Typography.Link>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {record.displayName}
          </Typography.Text>
        </Space>
      ),
    },
    {
      title: '类型',
      dataIndex: 'type',
      width: 130,
      render: (value: OidcClientType) => <Tag color={typeMeta[value].color}>{typeMeta[value].label}</Tag>,
    },
    {
      title: '授权模式',
      dataIndex: 'grantTypes',
      render: (value: string[]) => value.map((grant) => <Tag key={grant}>{grantLabels[grant] ?? grant}</Tag>),
    },
    {
      title: '同意方式',
      dataIndex: 'consentMode',
      width: 120,
      render: (value: ClientSummary['consentMode']) =>
        value === 'preauthorized' ? <Tag color="blue">预授权</Tag> : <Tag>用户确认</Tag>,
    },
    {
      title: '状态',
      dataIndex: 'enabled',
      width: 90,
      render: (value: boolean) => (value ? <Tag color="green">启用</Tag> : <Tag>停用</Tag>),
    },
    {
      title: '更新时间',
      dataIndex: 'updatedAt',
      width: 180,
      render: (value: string) => new Date(value).toLocaleString('zh-CN', { hour12: false }),
    },
  ];

  return (
    <Space direction="vertical" size={16} style={{ width: '100%' }}>
      <Space style={{ width: '100%', justifyContent: 'space-between' }} align="center">
        <Typography.Title level={4} style={{ margin: 0 }}>
          客户端
        </Typography.Title>
        <Space>
          <Button icon={<ReloadOutlined />} onClick={() => clients.refetch()} loading={clients.isFetching}>
            刷新
          </Button>
          <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>
            新建客户端
          </Button>
        </Space>
      </Space>

      <Space wrap>
        <Input
          allowClear
          prefix={<SearchOutlined />}
          placeholder="搜索 client_id 或显示名称"
          style={{ width: 260 }}
          value={search}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
        />
        <Select
          allowClear
          placeholder="全部类型"
          style={{ width: 170 }}
          value={type}
          onChange={(value) => {
            setType(value);
            setPage(1);
          }}
          options={Object.entries(typeMeta).map(([value, meta]) => ({ value, label: meta.label }))}
        />
        <Select
          allowClear
          placeholder="全部状态"
          style={{ width: 130 }}
          value={enabled}
          onChange={(value) => {
            setEnabled(value);
            setPage(1);
          }}
          options={[
            { value: true, label: '启用' },
            { value: false, label: '停用' },
          ]}
        />
      </Space>

      <Card styles={{ body: { padding: 0 } }}>
        <Table
          rowKey="id"
          size="middle"
          loading={clients.isLoading}
          dataSource={clients.data?.items ?? []}
          columns={columns}
          locale={{
            emptyText: (
              <Space direction="vertical" size={8} style={{ padding: 24 }}>
                <Typography.Text strong>还没有客户端</Typography.Text>
                <Typography.Text type="secondary">
                  创建客户端后，业务应用才能通过 OIDC 接入并申请令牌。
                </Typography.Text>
                <Button type="primary" onClick={() => setCreating(true)}>
                  新建客户端
                </Button>
              </Space>
            ),
          }}
          pagination={{
            current: page,
            pageSize: 20,
            total: clients.data?.total ?? 0,
            showSizeChanger: false,
            onChange: setPage,
            showTotal: (total) => `共 ${total} 个客户端`,
          }}
        />
      </Card>

      <CreateClientModal
        open={creating}
        onCancel={() => setCreating(false)}
        onCreated={(id, value) => {
          setCreating(false);
          queryClient.invalidateQueries({ queryKey: ['clients'] });
          if (value) {
            setSecret({ clientId: id, value });
          } else {
            message.success('客户端已创建。');
            navigate(`/admin/clients/${id}`);
          }
        }}
      />

      <Modal
        title="客户端密钥"
        open={Boolean(secret)}
        onCancel={() => {
          const id = secret?.clientId;
          setSecret(null);
          if (id) navigate(`/admin/clients/${id}`);
        }}
        footer={
          <Button
            type="primary"
            onClick={() => {
              const id = secret?.clientId;
              setSecret(null);
              if (id) navigate(`/admin/clients/${id}`);
            }}
          >
            我已保存，继续配置
          </Button>
        }
        maskClosable={false}
      >
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 16 }}
          message="密钥只显示一次。关闭后无法再次查看，只能重新生成。"
        />
        <Typography.Paragraph copyable={{ text: secret?.value ?? '' }} code style={{ marginBottom: 0 }}>
          {secret?.value}
        </Typography.Paragraph>
      </Modal>
    </Space>
  );
}
