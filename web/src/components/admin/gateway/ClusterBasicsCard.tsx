import { App as AntApp, Button, Form, Input, Switch } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { GatewayClusterDetail } from '../../../api/types';
import { useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import { notifyGatewayApply } from '../../../lib/gateway';
import Panel from '../../layout/Panel';
import PermissionGate from '../../PermissionGate';

interface ClusterForm {
  name: string;
  displayName: string;
  description?: string;
  enabled: boolean;
}

export default function ClusterBasicsCard({ cluster }: { cluster: GatewayClusterDetail }) {
  const [form] = Form.useForm<ClusterForm>();
  const { message } = AntApp.useApp();
  const session = useSession();
  const queryClient = useQueryClient();
  const readOnly = !hasPermission(session.data, 'gateway.write');
  const references = cluster.summary.referencedRouteCount;

  const save = useMutation({
    mutationFn: (values: ClusterForm) =>
      api.gateway.clusters.update(cluster.summary.id, {
        name: values.name.trim(),
        displayName: values.displayName.trim(),
        description: values.description?.trim() || null,
        enabled: values.enabled,
        metadata: cluster.metadata,
      }),
    onSuccess: (result) => {
      notifyGatewayApply(message, result.apply);
      queryClient.invalidateQueries({ queryKey: ['gateway-cluster', cluster.summary.id] });
      queryClient.invalidateQueries({ queryKey: ['gateway-clusters'] });
      queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '保存失败。'),
  });

  return (
    <Panel title="基本信息">
      <Form<ClusterForm>
        form={form}
        layout="vertical"
        disabled={readOnly}
        requiredMark={false}
        key={cluster.summary.updatedAt}
        initialValues={{
          name: cluster.summary.name,
          displayName: cluster.summary.displayName,
          description: cluster.description ?? undefined,
          enabled: cluster.summary.enabled,
        }}
        onFinish={(values) => save.mutate(values)}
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
        <Form.Item
          name="enabled"
          label="启用"
          valuePropName="checked"
          extra={
            references > 0
              ? `该集群被 ${references} 条路由引用，停用会被拒绝；请先迁移或停用这些路由。`
              : '停用后引用它的路由不再进入运行快照。'
          }
        >
          <Switch />
        </Form.Item>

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
