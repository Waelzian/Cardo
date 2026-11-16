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
  Switch,
  Typography,
} from 'antd';
import { useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import { applyFieldErrors } from '../../../lib/formErrors';
import type { ResourceDetail } from '../../../api/types';
import Panel from '../../layout/Panel';

interface ResourceForm {
  displayName: string;
  description?: string;
  enabled: boolean;
  accessTokenLifetimeSeconds: number | null;
}

export default function ResourceBasicsCard({
  resource,
  onSaved,
}: {
  resource: ResourceDetail;
  onSaved: () => void;
}) {
  const [form] = Form.useForm<ResourceForm>();
  const navigate = useNavigate();
  const { message } = AntApp.useApp();

  const save = useMutation({
    mutationFn: (values: ResourceForm) =>
      api.resources.update(resource.summary.id, {
        displayName: values.displayName.trim(),
        description: values.description?.trim() || null,
        enabled: values.enabled,
        accessTokenLifetimeSeconds: values.accessTokenLifetimeSeconds ?? null,
      }),
    onSuccess: () => {
      message.success('资源已更新。');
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
    mutationFn: () => api.resources.remove(resource.summary.id),
    onSuccess: () => {
      message.success('资源已删除。');
      navigate('/admin/resources');
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '删除失败。'),
  });

  return (
    <Panel title="基本信息">
      <Form<ResourceForm>
        form={form}
        layout="vertical"
        requiredMark={false}
        key={resource.summary.updatedAt}
        initialValues={{
          displayName: resource.summary.displayName,
          description: resource.description ?? undefined,
          enabled: resource.summary.enabled,
          accessTokenLifetimeSeconds: resource.accessTokenLifetimeSeconds,
        }}
        onFinish={(values) => save.mutate(values)}
      >
        <Form.Item label="资源标识符">
          <Typography.Text code>{resource.summary.identifier}</Typography.Text>
          <Typography.Paragraph type="secondary" style={{ marginBottom: 0, marginTop: 4 }}>
            这是访问凭证里的资源标识，创建后不可更改。
          </Typography.Paragraph>
        </Form.Item>

        <Form.Item name="displayName" label="显示名称" rules={[{ required: true, message: '请输入显示名称。' }]}>
          <Input />
        </Form.Item>

        <Form.Item name="description" label="说明">
          <Input.TextArea rows={2} maxLength={512} showCount />
        </Form.Item>

        <Form.Item name="accessTokenLifetimeSeconds" label="访问凭证默认有效期（秒）" extra="留空使用平台默认值。">
          <InputNumber min={60} max={3600} step={60} style={{ width: 180 }} placeholder="平台默认" />
        </Form.Item>

        <Form.Item name="enabled" label="启用" valuePropName="checked">
          <Switch />
        </Form.Item>

        <Button type="primary" htmlType="submit" loading={save.isPending}>
          保存
        </Button>
      </Form>

      <Divider />
      <Alert
        type="warning"
        showIcon
        message="删除资源前必须先删除其授权范围，并解除应用与用户同意记录的引用。"
        action={
          <Popconfirm
            title="确定删除这个资源？"
            okText="删除"
            cancelText="取消"
            onConfirm={() => remove.mutate()}
          >
            <Button danger loading={remove.isPending}>
              删除资源
            </Button>
          </Popconfirm>
        }
      />
    </Panel>
  );
}
