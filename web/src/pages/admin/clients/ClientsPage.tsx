import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Alert, App as AntApp, Button, Input, Modal, Select, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useQueryClient } from '@tanstack/react-query';
import { api } from '../../../api';
import type { ClientSummary, OidcClientType } from '../../../api/types';
import { useClients } from '../../../hooks';
import { useDebouncedValue } from '../../../hooks/useDebouncedValue';
import CreateClientModal from '../../../components/admin/clients/CreateClientModal';
import PermissionGate from '../../../components/PermissionGate';
import Page from '../../../components/layout/Page';
import PageHead from '../../../components/layout/PageHead';
import StateView from '../../../components/layout/StateView';
import { copyText } from '../../../lib/clipboard';
import { formatDateTime } from '../../../lib/format';

const typeLabels: Record<OidcClientType, string> = {
  web: '服务端 Web',
  spa: '浏览器 SPA',
  native: '原生应用',
  device: '设备',
  service: '服务',
};

const grantLabels: Record<string, string> = {
  authorization_code: '授权码',
  refresh_token: '刷新令牌',
  client_credentials: '应用凭据',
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
  const debouncedSearch = useDebouncedValue(search);

  const query = useMemo(
    () => ({ search: debouncedSearch.trim() || undefined, type, enabled, page, pageSize: 20 }),
    [debouncedSearch, type, enabled, page],
  );

  const clients = useClients(query);
  const filtered = Boolean(debouncedSearch.trim() || type !== undefined || enabled !== undefined);

  const clearFilters = () => {
    setSearch('');
    setType(undefined);
    setEnabled(undefined);
    setPage(1);
  };

  const columns: ColumnsType<ClientSummary> = [
    {
      title: 'client_id',
      dataIndex: 'clientId',
      render: (value: string, record) => (
        <div>
          <a
            className="cell-main cell-mono"
            href={`/admin/clients/${record.id}`}
            onClick={(event) => {
              event.preventDefault();
              navigate(`/admin/clients/${record.id}`);
            }}
          >
            {value}
          </a>
          <div className="cell-sub">{record.displayName}</div>
        </div>
      ),
    },
    {
      title: '类型',
      dataIndex: 'type',
      width: 130,
      render: (value: OidcClientType) => <Tag>{typeLabels[value] ?? value}</Tag>,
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
      <PageHead
        title="应用"
        actions={
          <>
            <Button onClick={() => clients.refetch()} loading={clients.isFetching}>
              刷新
            </Button>
            <PermissionGate permission="clients.write" fallback="hidden">
              <Button type="primary" onClick={() => setCreating(true)}>
                新建应用
              </Button>
            </PermissionGate>
          </>
        }
      />

      <div className="filters">
        <Input
          allowClear
          placeholder="搜索 client_id 或显示名称"
          style={{ width: 280 }}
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
          options={Object.entries(typeLabels).map(([value, label]) => ({ value, label }))}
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
        <span className="filter-count">{clients.data?.total ?? 0} 个应用</span>
      </div>

      {clients.isLoading ? (
        <StateView kind="loading" variant="table" />
      ) : clients.isError ? (
        <StateView kind="error" onRetry={() => clients.refetch()} />
      ) : (
        <div className="table-wrap">
          <Table
            rowKey="id"
            size="middle"
            dataSource={clients.data?.items ?? []}
            columns={columns}
            scroll={{ x: 1000 }}
            locale={{
              emptyText:
                filtered && !clients.isLoading ? (
                  <StateView
                    kind="empty"
                    title="没有匹配的应用"
                    action={<Button onClick={clearFilters}>清除筛选</Button>}
                  />
                ) : (
                  <StateView
                    kind="empty"
                    title="还没有应用"
                    action={
                      <PermissionGate permission="clients.write" fallback="hidden">
                        <Button type="primary" onClick={() => setCreating(true)}>
                          新建应用
                        </Button>
                      </PermissionGate>
                    }
                  />
                ),
            }}
            pagination={{
              current: page,
              pageSize: 20,
              total: clients.data?.total ?? 0,
              showSizeChanger: false,
              onChange: setPage,
              showTotal: (total) => `共 ${total} 个应用`,
            }}
          />
        </div>
      )}

      <CreateClientModal
        open={creating}
        onCancel={() => setCreating(false)}
        onCreated={(id, value) => {
          setCreating(false);
          queryClient.invalidateQueries({ queryKey: ['clients'] });
          if (value) {
            setSecret({ clientId: id, value });
          } else {
            message.success('应用已创建。');
            navigate(`/admin/clients/${id}`);
          }
        }}
      />

      <Modal
        title="应用密钥"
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
        keyboard={false}
      >
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 16 }}
          message="密钥只显示一次。关闭后无法再次查看，只能重新生成。"
        />
        <pre
          className="mono"
          style={{
            margin: 0,
            padding: 12,
            border: '1px solid var(--rule)',
            borderRadius: 8,
            background: 'var(--surface-muted)',
            whiteSpace: 'pre-wrap',
            wordBreak: 'break-all',
            userSelect: 'all',
          }}
        >
          {secret?.value}
        </pre>
        <Button
          style={{ marginTop: 12 }}
          onClick={async () => {
            if (!secret) {
              return;
            }

            if (await copyText(secret.value)) {
              message.success('已复制。');
            } else {
              message.error('复制没有完成，请手动选择文本复制。');
            }
          }}
        >
          复制密钥
        </Button>
      </Modal>
    </Page>
  );
}
