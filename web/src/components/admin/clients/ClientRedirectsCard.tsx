import { Alert, App as AntApp, Button, Form, Input, Space, Typography } from 'antd';
import { useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import { applyFieldErrors } from '../../../lib/formErrors';
import { useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import type { ClientDetail } from '../../../api/types';
import { buildUpdatePayload } from './clientPayload';
import Panel from '../../layout/Panel';
import PermissionGate from '../../PermissionGate';

interface RedirectsForm {
  redirectUris?: string;
  postLogoutRedirectUris?: string;
}

function parseLines(value?: string) {
  return (value ?? '')
    .split('\n')
    .map((line) => line.trim())
    .filter(Boolean);
}

export default function ClientRedirectsCard({
  client,
  onSaved,
}: {
  client: ClientDetail;
  onSaved: () => void;
}) {
  const [form] = Form.useForm<RedirectsForm>();
  const { message } = AntApp.useApp();
  const session = useSession();
  const readOnly = !hasPermission(session.data, 'clients.write');

  const save = useMutation({
    mutationFn: (values: RedirectsForm) =>
      api.clients.update(
        client.summary.id,
        buildUpdatePayload(client, {
          redirectUris: parseLines(values.redirectUris),
          postLogoutRedirectUris: parseLines(values.postLogoutRedirectUris),
        }),
      ),
    onSuccess: () => {
      message.success('回调地址已更新。');
      onSaved();
    },
    onError: (error) => {
      if (applyFieldErrors(form, error)) {
        return;
      }

      message.error(error instanceof ApiError ? error.message : '保存失败。');
    },
  });

  return (
    <Panel title="登录与退出地址">
      <Alert
        type="info"
        showIcon
        style={{ marginBottom: 16 }}
        message="回调地址按完整字符串精确匹配，不支持通配符。"
      />

      <Form<RedirectsForm>
        form={form}
        layout="vertical"
        disabled={readOnly}
        requiredMark={false}
        key={client.summary.updatedAt}
        initialValues={{
          redirectUris: client.redirectUris.join('\n'),
          postLogoutRedirectUris: client.postLogoutRedirectUris.join('\n'),
        }}
        onFinish={(values) => save.mutate(values)}
      >
        <Form.Item
          name="redirectUris"
          label="登录回调地址"
          extra="每行一个。"
        >
          <Input.TextArea rows={4} placeholder="https://app.example.com/signin-oidc" />
        </Form.Item>

        <Form.Item
          name="postLogoutRedirectUris"
          label="退出后跳转地址"
        >
          <Input.TextArea rows={3} placeholder="https://app.example.com/signed-out" />
        </Form.Item>

        <Space>
          <PermissionGate permission="clients.write" fallback="hidden">
            <Button type="primary" htmlType="submit" loading={save.isPending}>
              保存回调地址
            </Button>
          </PermissionGate>
          <Typography.Text type="secondary">
            当前 {client.redirectUris.length} 个登录回调，{client.postLogoutRedirectUris.length} 个退出跳转。
          </Typography.Text>
        </Space>
      </Form>
    </Panel>
  );
}
