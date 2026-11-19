import { App as AntApp, Button, Form, Input, Switch, Typography } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { GatewayApplicationDetail } from '../../../api/types';
import { useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import { notifyGatewayApply } from '../../../lib/gateway';
import Panel from '../../layout/Panel';
import PermissionGate from '../../PermissionGate';

interface ApplicationForm {
  name: string;
  displayName: string;
  description?: string;
  enabled: boolean;
}

export default function ApplicationBasicsCard({
  application,
}: {
  application: GatewayApplicationDetail;
}) {
  const [form] = Form.useForm<ApplicationForm>();
  const { message } = AntApp.useApp();
  const session = useSession();
  const queryClient = useQueryClient();
  const readOnly = !hasPermission(session.data, 'gateway.write');

  const save = useMutation({
    mutationFn: (values: ApplicationForm) =>
      api.gateway.applications.update(application.summary.id, {
        name: values.name.trim(),
        displayName: values.displayName.trim(),
        description: values.description?.trim() || null,
        enabled: values.enabled,
      }),
    onSuccess: (result) => {
      notifyGatewayApply(message, result.apply);
      queryClient.invalidateQueries({
        queryKey: ['gateway-application', application.summary.id],
      });
      queryClient.invalidateQueries({ queryKey: ['gateway-applications'] });
      queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '保存失败。'),
  });

  return (
    <Panel title="基本信息">
      <Form<ApplicationForm>
        form={form}
        layout="vertical"
        disabled={readOnly}
        requiredMark={false}
        key={application.summary.updatedAt}
        initialValues={{
          name: application.summary.name,
          displayName: application.summary.displayName,
          description: application.description ?? undefined,
          enabled: application.summary.enabled,
        }}
        onFinish={(values) => save.mutate(values)}
      >
        <Form.Item
          name="name"
          label="名称"
          extra="创建后仍可修改；用于审计与路由标识。"
          rules={[
            { required: true, message: '请输入名称。' },
            {
              pattern: /^[a-z0-9][a-z0-9-]{0,63}$/,
              message: '只能使用小写字母、数字和连字符。',
            },
          ]}
        >
          <Input />
        </Form.Item>
        <Form.Item
          name="displayName"
          label="显示名称"
          rules={[{ required: true, message: '请输入显示名称。' }]}
        >
          <Input />
        </Form.Item>
        <Form.Item name="description" label="说明">
          <Input.TextArea rows={2} maxLength={512} showCount />
        </Form.Item>
        <Form.Item name="enabled" label="启用" valuePropName="checked" extra="停用后其路由从运行快照移除。">
          <Switch />
        </Form.Item>

        <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
          业务应用只负责路由分组，不创建 OIDC 客户端。
        </Typography.Paragraph>

        <PermissionGate permission="gateway.write" fallback="hidden">
          <div style={{ display: 'flex', alignItems: 'center', gap: 12, marginTop: 16 }}>
            <Button type="primary" htmlType="submit" loading={save.isPending}>
              保存
            </Button>
            <span className="section-note">保存后自动应用</span>
          </div>
        </PermissionGate>
      </Form>
    </Panel>
  );
}
