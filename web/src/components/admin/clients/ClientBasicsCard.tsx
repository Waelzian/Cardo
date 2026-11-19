import { useNavigate } from 'react-router-dom';
import {
  Alert,
  App as AntApp,
  Button,
  Divider,
  Form,
  Input,
  InputNumber,
  Popconfirm,
  Select,
  Space,
  Switch,
  Tag,
  Typography,
} from 'antd';
import { useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import { applyFieldErrors } from '../../../lib/formErrors';
import { useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import type { ClientDetail, ConsentMode, UpdateClientRequest } from '../../../api/types';
import Panel from '../../layout/Panel';
import PermissionGate from '../../PermissionGate';

interface BasicsForm {
  displayName: string;
  description?: string;
  enabled: boolean;
  consentMode: ConsentMode;
  allowOfflineAccess: boolean;
  accessTokenLifetimeSeconds: number | null;
  idTokenLifetimeSeconds: number | null;
  refreshTokenLifetimeDays: number | null;
}

const typeLabels: Record<string, string> = {
  web: '服务端 Web（机密应用）',
  spa: '浏览器 SPA（公开应用）',
  native: '原生应用（公开应用）',
  device: '设备（设备码流程）',
  service: '服务（应用凭据）',
};

function buildPayload(client: ClientDetail, values: BasicsForm): UpdateClientRequest {
  return {
    displayName: values.displayName.trim(),
    description: values.description?.trim() || null,
    enabled: values.enabled,
    consentMode: values.consentMode,
    allowOfflineAccess: values.allowOfflineAccess,
    redirectUris: client.redirectUris,
    postLogoutRedirectUris: client.postLogoutRedirectUris,
    allowedResourceIds: client.allowedResources.map((item) => item.id),
    allowedScopeIds: client.allowedScopes
      .filter((scope) => scope.name !== 'offline_access')
      .map((scope) => scope.id),
    accessTokenLifetimeSeconds: values.accessTokenLifetimeSeconds ?? null,
    idTokenLifetimeSeconds: values.idTokenLifetimeSeconds ?? null,
    refreshTokenLifetimeDays: values.refreshTokenLifetimeDays ?? null,
  };
}

export default function ClientBasicsCard({
  client,
  onSaved,
}: {
  client: ClientDetail;
  onSaved: () => void;
}) {
  const [form] = Form.useForm<BasicsForm>();
  const navigate = useNavigate();
  const { message } = AntApp.useApp();
  const session = useSession();
  const readOnly = !hasPermission(session.data, 'clients.write');
  const canOffline = ['web', 'spa', 'native', 'device'].includes(client.summary.type);

  const save = useMutation({
    mutationFn: (values: BasicsForm) => api.clients.update(client.summary.id, buildPayload(client, values)),
    onSuccess: () => {
      message.success('应用已更新。');
      onSaved();
    },
    onError: (error) => {
      if (applyFieldErrors(form, error)) {
        return;
      }

      message.error(error instanceof ApiError ? error.message : '保存失败。');
    },
  });

  const remove = useMutation({
    mutationFn: () => api.clients.remove(client.summary.id),
    onSuccess: () => {
      message.success('应用已删除。');
      navigate('/admin/clients');
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  return (
    <Panel title="基本信息">
      <Form<BasicsForm>
        form={form}
        layout="vertical"
        disabled={readOnly}
        requiredMark={false}
        key={client.summary.updatedAt}
        initialValues={{
          displayName: client.summary.displayName,
          description: client.description ?? undefined,
          enabled: client.summary.enabled,
          consentMode: client.summary.consentMode,
          allowOfflineAccess: client.summary.allowOfflineAccess,
          accessTokenLifetimeSeconds: client.accessTokenLifetimeSeconds,
          idTokenLifetimeSeconds: client.idTokenLifetimeSeconds,
          refreshTokenLifetimeDays: client.refreshTokenLifetimeDays,
        }}
        onFinish={(values) => save.mutate(values)}
      >
        <Form.Item label="应用类型">
          <Space direction="vertical" size={2}>
            <Tag color="blue">{typeLabels[client.summary.type] ?? client.summary.type}</Tag>
            <Typography.Text type="secondary">类型决定可用授权模式，创建后不可更改。</Typography.Text>
          </Space>
        </Form.Item>

        <Form.Item
          name="displayName"
          label="显示名称"
          rules={[{ required: true, message: '请输入显示名称。' }, { max: 128 }]}
        >
          <Input />
        </Form.Item>

        <Form.Item name="description" label="说明">
          <Input.TextArea rows={2} maxLength={512} showCount />
        </Form.Item>

        <Space size={24} wrap>
          <Form.Item name="enabled" label="启用" valuePropName="checked" style={{ marginBottom: 0 }}>
            <Switch />
          </Form.Item>
          <Form.Item name="allowOfflineAccess" label="允许离线访问" valuePropName="checked" style={{ marginBottom: 0 }}>
            <Switch disabled={!canOffline} />
          </Form.Item>
        </Space>

        <Form.Item
          name="consentMode"
          label="授权方式"
          style={{ marginTop: 16 }}
        >
          <Select
            options={[
              { value: 'user', label: '用户确认' },
              { value: 'preauthorized', label: '管理员预授权' },
            ]}
          />
        </Form.Item>

        <Typography.Text type="secondary">有效期覆盖</Typography.Text>
        <Divider style={{ margin: '12px 0 16px' }} />
        <Typography.Paragraph type="secondary" style={{ marginTop: -8 }}>
          留空表示使用平台默认值，不得超过平台上限。
        </Typography.Paragraph>

        <Space size={16} wrap>
          <Form.Item name="accessTokenLifetimeSeconds" label="访问凭证有效期（秒）">
            <InputNumber min={60} max={3600} step={60} placeholder="平台默认" style={{ width: 160 }} />
          </Form.Item>
          <Form.Item name="idTokenLifetimeSeconds" label="登录凭证有效期（秒）">
            <InputNumber min={60} max={3600} step={60} placeholder="平台默认" style={{ width: 160 }} />
          </Form.Item>
          <Form.Item name="refreshTokenLifetimeDays" label="刷新令牌有效期（天）">
            <InputNumber min={1} max={365} placeholder="平台默认" style={{ width: 160 }} />
          </Form.Item>
        </Space>

        <Space>
          <PermissionGate permission="clients.write" fallback="hidden">
            <Button type="primary" htmlType="submit" loading={save.isPending}>
              保存
            </Button>
          </PermissionGate>
        </Space>
      </Form>

      <PermissionGate permission="clients.write" fallback="hidden">
        <Divider />
        <Alert
          type="warning"
          showIcon
          message="删除应用会撤销其全部令牌与待处理授权，且不可恢复。"
          action={
            <Popconfirm
              title="确定删除这个应用？"
              okText="删除"
              cancelText="取消"
              onConfirm={() => remove.mutate()}
            >
              <Button danger loading={remove.isPending}>
                删除应用
              </Button>
            </Popconfirm>
          }
        />
      </PermissionGate>
    </Panel>
  );
}
