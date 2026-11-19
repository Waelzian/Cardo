import { useEffect } from 'react';
import { App as AntApp, Form, Input, Modal, Switch } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { GatewayDestination } from '../../../api/types';
import { notifyGatewayApply } from '../../../lib/gateway';

interface DestinationForm {
  name: string;
  address: string;
  host?: string;
  enabled: boolean;
}

export default function DestinationEditorModal({
  open,
  clusterId,
  destination,
  onClose,
  onSaved,
}: {
  open: boolean;
  clusterId: string;
  destination: GatewayDestination | null;
  onClose: () => void;
  onSaved: () => void;
}) {
  const [form] = Form.useForm<DestinationForm>();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();

  useEffect(() => {
    if (!open) {
      return;
    }

    if (destination) {
      form.setFieldsValue({
        name: destination.name,
        address: destination.address,
        host: destination.host ?? undefined,
        enabled: destination.enabled,
      });
      return;
    }

    form.resetFields();
    form.setFieldsValue({ enabled: true });
  }, [open, destination, form]);

  const save = useMutation({
    mutationFn: (values: DestinationForm) => {
      const payload = {
        name: values.name.trim(),
        address: values.address.trim(),
        host: values.host?.trim() || null,
        enabled: values.enabled,
        metadata: destination?.metadata ?? {},
      };

      return destination
        ? api.gateway.clusters.updateDestination(destination.id, payload)
        : api.gateway.clusters.createDestination(clusterId, payload);
    },
    onSuccess: (result) => {
      notifyGatewayApply(message, result.apply);
      queryClient.invalidateQueries({ queryKey: ['gateway-cluster', clusterId] });
      queryClient.invalidateQueries({ queryKey: ['gateway-clusters'] });
      queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
      onSaved();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '保存失败。'),
  });

  return (
    <Modal
      title={destination ? '编辑目标实例' : '新建目标实例'}
      open={open}
      onCancel={onClose}
      onOk={() => form.submit()}
      okText="保存"
      confirmLoading={save.isPending}
      width={540}
      destroyOnHidden
    >
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ enabled: true }}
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
          <Input placeholder="orders-api" autoFocus />
        </Form.Item>

        <Form.Item
          name="address"
          label="地址"
          rules={[
            { required: true, message: '请输入地址。' },
            {
              validator: async (_, value: string | undefined) => {
                if (!value) {
                  return;
                }

                try {
                  const url = new URL(value);
                  if (!['http:', 'https:'].includes(url.protocol) || !url.hostname) {
                    throw new Error();
                  }
                } catch {
                  throw new Error('必须是完整的 http 或 https 地址。');
                }
              },
            },
          ]}
        >
          <Input placeholder="http://localhost:5090" />
        </Form.Item>

        <Form.Item
          name="host"
          label="Host 覆盖"
          extra="留空沿用请求 Host；填写后覆盖转发给上游的 Host 头。"
        >
          <Input placeholder="orders.example.com" />
        </Form.Item>

        <Form.Item name="enabled" label="启用" valuePropName="checked">
          <Switch />
        </Form.Item>
      </Form>
    </Modal>
  );
}
