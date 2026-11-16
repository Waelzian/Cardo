import { App as AntApp, Button, Form, Input } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { applyFieldErrors } from '../../lib/formErrors';
import Panel from '../layout/Panel';

interface FormValues {
  currentPassword: string;
  newPassword: string;
  confirmPassword: string;
}

/** 门户的登录密码修改。字段只写标签，规则由服务端策略返回。 */
export default function PasswordCard() {
  const [form] = Form.useForm<FormValues>();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();

  const change = useMutation({
    mutationFn: (values: FormValues) => api.account.changePassword(values.currentPassword, values.newPassword),
    onSuccess: (result) => {
      form.resetFields();
      queryClient.invalidateQueries({ queryKey: ['account-security'] });
      message.success(
        result.revokedSessions > 0
          ? `密码已更新，已结束 ${result.revokedSessions} 台其他设备。`
          : '密码已更新。',
      );
    },
    onError: (error) => {
      if (applyFieldErrors(form, error)) {
        return;
      }

      message.error(error instanceof ApiError ? error.message : '密码没有更新，再试一次。');
    },
  });

  return (
    <Panel title="登录密码">
      <Form
        form={form}
        layout="vertical"
        className="form-narrow"
        onFinish={(values) =>
          change.mutate({
            ...values,
            newPassword: values.newPassword.trim(),
          })
        }
      >
        <Form.Item
          name="currentPassword"
          label="当前密码"
          rules={[{ required: true, message: '请输入当前密码。' }]}
        >
          <Input.Password autoComplete="current-password" />
        </Form.Item>

        <Form.Item
          name="newPassword"
          label="新密码"
          rules={[{ required: true, message: '请输入新密码。' }]}
        >
          <Input.Password autoComplete="new-password" />
        </Form.Item>

        <Form.Item
          name="confirmPassword"
          label="确认新密码"
          dependencies={['newPassword']}
          rules={[
            { required: true, message: '请再输入一次新密码。' },
            ({ getFieldValue }) => ({
              validator(_rule, value) {
                // 新密码提交前会 trim，确认框按同一规则比较，避免尾随空格误报
                const base = (getFieldValue('newPassword') ?? '').trim();
                const confirm = (value ?? '').trim();
                return !confirm || base === confirm
                  ? Promise.resolve()
                  : Promise.reject(new Error('两次输入的密码不一致。'));
              },
            }),
          ]}
        >
          <Input.Password autoComplete="new-password" />
        </Form.Item>

        <Button type="primary" htmlType="submit" loading={change.isPending}>
          保存
        </Button>
      </Form>
    </Panel>
  );
}
