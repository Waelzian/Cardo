import {
  Alert,
  App as AntApp,
  Button,
  Divider,
  Form,
  InputNumber,
  Space,
  Typography,
} from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { applyFieldErrors } from '../../lib/formErrors';
import type { OidcSettingsInfo } from '../../api/types';
import { useOidcSettings, useSession } from '../../hooks';
import { hasPermission } from '../../lib/permissions';
import StateView from '../layout/StateView';
import PermissionGate from '../PermissionGate';

interface SettingsForm {
  accessTokenLifetimeSeconds: number;
  idTokenLifetimeSeconds: number;
  refreshTokenLifetimeDays: number;
  authorizationCodeLifetimeSeconds: number;
  deviceCodeLifetimeSeconds: number;
  devicePollIntervalSeconds: number;
  internalTokenLifetimeSeconds: number;
  internalTokenGroupsLimit: number;
}

export default function OidcSettingsCard() {
  const [form] = Form.useForm<SettingsForm>();
  const { message } = AntApp.useApp();
  const queryClient = useQueryClient();
  const settings = useOidcSettings();
  const session = useSession();
  const readOnly = !hasPermission(session.data, 'platform.settings.write');

  const save = useMutation({
    mutationFn: (values: SettingsForm) => api.oidcSettings.update(values),
    onSuccess: () => {
      message.success('令牌设置已保存。');
      queryClient.invalidateQueries({ queryKey: ['oidc-settings'] });
    },
    onError: (error) => {
      if (applyFieldErrors(form, error)) {
        return;
      }

      message.error(error instanceof ApiError ? error.message : '保存失败。');
    },
  });

  const value = settings.data;

  if (settings.isLoading) {
    return <StateView kind="loading" variant="form" />;
  }

  if (settings.isError) {
    return <StateView kind="error" onRetry={() => settings.refetch()} />;
  }

  return (
    <div className="form-wide">
      <Alert
        type="info"
        showIcon
        style={{ marginBottom: 16 }}
        message="刷新令牌默认与会话过期分开计算"
      />

      {settings.isLoading || !value ? null : (
        <Form<SettingsForm>
          form={form}
          layout="vertical"
          disabled={readOnly}
          requiredMark={false}
          key={`${value.accessTokenLifetimeSeconds}-${value.idTokenLifetimeSeconds}-${value.refreshTokenLifetimeDays}`}
          initialValues={value}
          onFinish={(values) => save.mutate(values)}
        >
          <Divider orientation="left">令牌</Divider>
          <Space size={16} wrap>
            <Form.Item name="accessTokenLifetimeSeconds" label="访问凭证有效期（秒）">
              <InputNumber
                min={60}
                max={value.maxAccessTokenLifetimeSeconds}
                step={60}
                style={{ width: 170 }}
              />
            </Form.Item>
            <Form.Item name="idTokenLifetimeSeconds" label="登录凭证有效期（秒）">
              <InputNumber
                min={60}
                max={value.maxIdTokenLifetimeSeconds}
                step={60}
                style={{ width: 170 }}
              />
            </Form.Item>
            <Form.Item name="refreshTokenLifetimeDays" label="刷新令牌有效期（天）">
              <InputNumber
                min={1}
                max={value.maxRefreshTokenLifetimeDays}
                style={{ width: 170 }}
              />
            </Form.Item>
          </Space>

          <Divider orientation="left">授权码与设备流</Divider>
          <Space size={16} wrap>
            <Form.Item name="authorizationCodeLifetimeSeconds" label="授权码（秒）">
              <InputNumber min={30} max={600} step={10} style={{ width: 170 }} />
            </Form.Item>
            <Form.Item name="deviceCodeLifetimeSeconds" label="设备码（秒）">
              <InputNumber min={60} max={1800} step={60} style={{ width: 170 }} />
            </Form.Item>
            <Form.Item name="devicePollIntervalSeconds" label="设备轮询间隔（秒）">
              <InputNumber min={1} max={60} style={{ width: 170 }} />
            </Form.Item>
          </Space>

          <Divider orientation="left">内部令牌</Divider>
          <Space size={16} wrap>
            <Form.Item
              name="internalTokenLifetimeSeconds"
              label="内部 JWT 有效期（秒）"
              extra="网关转发给业务资源的令牌有效期，撤销延迟以它为上限。"
            >
              <InputNumber min={15} max={300} step={15} style={{ width: 190 }} />
            </Form.Item>
            <Form.Item
              name="internalTokenGroupsLimit"
              label="groups 数量上限"
              extra="超过上限时省略 groups 并标记 groups_truncated。"
            >
              <InputNumber min={1} max={500} style={{ width: 190 }} />
            </Form.Item>
          </Space>

          <PermissionGate permission="platform.settings.write" fallback="hidden">
            <Button type="primary" htmlType="submit" loading={save.isPending}>
              保存令牌设置
            </Button>
          </PermissionGate>
        </Form>
      )}

      {value ? (
        <Typography.Paragraph type="secondary" style={{ marginBottom: 0, marginTop: 12 }}>
          当前上限：访问凭证 {value.maxAccessTokenLifetimeSeconds} 秒、登录凭证{' '}
          {value.maxIdTokenLifetimeSeconds} 秒、刷新令牌 {value.maxRefreshTokenLifetimeDays} 天；
          内部 JWT {value.internalTokenLifetimeSeconds} 秒，groups 上限 {value.internalTokenGroupsLimit}。
        </Typography.Paragraph>
      ) : null}
    </div>
  );
}
