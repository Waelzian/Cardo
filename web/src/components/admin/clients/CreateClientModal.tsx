import { Alert, App as AntApp, Button, Form, Input, Modal, Select, Switch } from 'antd';
import { useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { ConsentMode, CreateClientRequest, OidcClientType } from '../../../api/types';
import { usePlatformScopes } from '../../../hooks';

interface ClientForm {
  clientId: string;
  displayName: string;
  description?: string;
  type: OidcClientType;
  enabled: boolean;
  consentMode: ConsentMode;
  allowOfflineAccess: boolean;
  redirectUris?: string;
}

const typeOptions = [
  { value: 'web', label: '服务端 Web（机密应用）' },
  { value: 'spa', label: '浏览器 SPA（公开应用）' },
  { value: 'native', label: '原生应用（公开应用）' },
  { value: 'device', label: '设备（设备码流程）' },
  { value: 'service', label: '服务（应用凭据）' },
];

function needsRedirectUri(type: OidcClientType) {
  return type === 'web' || type === 'spa' || type === 'native';
}

function parseLines(value?: string) {
  return (value ?? '')
    .split('\n')
    .map((line) => line.trim())
    .filter(Boolean);
}

export default function CreateClientModal({
  open,
  onCancel,
  onCreated,
}: {
  open: boolean;
  onCancel: () => void;
  onCreated: (id: string, secret: string | null) => void;
}) {
  const [form] = Form.useForm<ClientForm>();
  const { message } = AntApp.useApp();
  const platformScopes = usePlatformScopes();
  const type = Form.useWatch('type', form) ?? 'web';
  const allowOfflineAccess = Form.useWatch('allowOfflineAccess', form) ?? true;

  const create = useMutation({
    mutationFn: (payload: CreateClientRequest) => api.clients.create(payload),
    onSuccess: (result) => {
      onCreated(result.client.summary.id, result.clientSecret);
      form.resetFields();
    },
    onError: (error) => {
      message.error(error instanceof ApiError ? error.message : '创建应用失败。');
    },
  });

  function submit(values: ClientForm) {
    const scopeIds = (platformScopes.data ?? [])
      .filter((scope) => ['openid', 'profile', 'email'].includes(scope.name))
      .map((scope) => scope.id);

    void create.mutateAsync({
      clientId: values.clientId.trim(),
      displayName: values.displayName.trim(),
      description: values.description?.trim() || null,
      type: values.type,
      enabled: values.enabled,
      consentMode: values.consentMode,
      allowOfflineAccess: values.type === 'service' ? false : values.allowOfflineAccess,
      redirectUris: needsRedirectUri(values.type) ? parseLines(values.redirectUris) : [],
      postLogoutRedirectUris: [],
      allowedResourceIds: [],
      allowedScopeIds: scopeIds,
      accessTokenLifetimeSeconds: null,
      idTokenLifetimeSeconds: null,
      refreshTokenLifetimeDays: null,
    });
  }

  return (
    <Modal
      title="新建应用"
      open={open}
      onCancel={() => {
        form.resetFields();
        onCancel();
      }}
      onOk={() => {
        // 平台授权范围清单没就绪时不允许创建，避免创建出不带 openid 的应用
        if (!platformScopes.isLoading && !platformScopes.isError) {
          form.submit();
        }
      }}
      okText="创建"
      okButtonProps={{ disabled: platformScopes.isLoading || platformScopes.isError }}
      confirmLoading={create.isPending}
      width={680}
      destroyOnHidden
    >
      <Alert
        type="info"
        showIcon
        style={{ marginBottom: 16 }}
        message="创建后配置资源和授权范围；密钥只在创建成功时显示一次。"
      />
      {platformScopes.isError ? (
        <Alert
          type="error"
          showIcon
          style={{ marginBottom: 16 }}
          message="授权范围清单没有完成。"
          action={
            <Button size="small" onClick={() => platformScopes.refetch()}>
              重试
            </Button>
          }
        />
      ) : null}
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{
          type: 'web',
          enabled: true,
          consentMode: 'user',
          allowOfflineAccess: true,
        }}
        onFinish={submit}
      >
        <Form.Item
          name="clientId"
          label="client_id"
          rules={[
            { required: true, message: '请输入 client_id。' },
            { pattern: /^[a-z0-9][a-z0-9._-]{2,63}$/, message: '小写字母或数字开头，可含 . _ -，3–64 位。' },
          ]}
        >
          <Input placeholder="orders-web" autoFocus />
        </Form.Item>

        <Form.Item name="displayName" label="显示名称" rules={[{ required: true, message: '请输入显示名称。' }]}>
          <Input placeholder="订单系统" />
        </Form.Item>

        <Form.Item name="description" label="说明">
          <Input.TextArea rows={2} maxLength={512} showCount />
        </Form.Item>

        <Form.Item name="type" label="应用类型" rules={[{ required: true }]}>
          <Select options={typeOptions} />
        </Form.Item>

        <Form.Item
          name="redirectUris"
          label="回调地址"
          extra={needsRedirectUri(type) ? '每行一个。生产必须 https；本机可用 http://localhost 或 127.0.0.1。' : '该类型不使用回调地址。'}
          rules={[
            {
              validator: async (_, value) => {
                if (needsRedirectUri(type) && parseLines(value).length === 0) {
                  throw new Error('请输入至少一个回调地址。');
                }
              },
            },
          ]}
        >
          <Input.TextArea rows={3} disabled={!needsRedirectUri(type)} placeholder="https://app.example.com/signin-oidc" />
        </Form.Item>

        <Form.Item name="consentMode" label="授权方式" rules={[{ required: true }]}>
          <Select
            options={[
              { value: 'user', label: '用户确认（首次授权显示同意页）' },
              { value: 'preauthorized', label: '管理员预授权（普通授权范围不显示同意页）' },
            ]}
          />
        </Form.Item>

        <Form.Item
          name="allowOfflineAccess"
          label="允许离线访问"
          valuePropName="checked"
          extra={type === 'service' ? '服务应用直接用自己的密钥换令牌，不发刷新令牌。' : '实际签发仍需用户单独确认。'}
        >
          <Switch disabled={!['web', 'spa', 'native', 'device'].includes(type)} />
        </Form.Item>

        <Form.Item name="enabled" label="启用" valuePropName="checked">
          <Switch />
        </Form.Item>
      </Form>
    </Modal>
  );
}
