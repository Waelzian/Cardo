import { App as AntApp, Button, Form, Input, Tag } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import Panel from '../layout/Panel';
import type { AccountProfile } from '../../api/types';

interface Props {
  profile: AccountProfile;
}

interface FormValues {
  email: string;
}

/** 邮箱变更必须由新地址确认；未配置邮件服务时只显示当前地址。 */
export default function EmailChangeCard({ profile }: Props) {
  const [form] = Form.useForm<FormValues>();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();

  const request = useMutation({
    mutationFn: (values: FormValues) => api.account.requestEmailChange(values.email.trim()),
    onSuccess: () => {
      form.resetFields();
      queryClient.invalidateQueries({ queryKey: ['account-profile'] });
      message.success('验证邮件已发送。');
    },
    onError: (error) => {
      if (error instanceof ApiError && error.fieldErrors) {
        form.setFields(
          Object.entries(error.fieldErrors).map(([name, errors]) => ({
            name: name as keyof FormValues,
            errors,
          })),
        );
        return;
      }

      message.error(error instanceof ApiError ? error.message : '邮件没有发出，再试一次。');
    },
  });

  const status = profile.email === null ? '未设置' : profile.emailVerified ? '已验证' : '未验证';

  return (
    <Panel
      title="邮箱"
      extra={<Tag>{status}</Tag>}
    >
      <div className="email-current">
        <span className="mono overflow-ellipsis">{profile.email ?? '—'}</span>
      </div>

      {profile.canChangeEmail ? (
        <Form
          form={form}
          layout="vertical"
          colon={false}
          className="form-narrow"
          style={{ marginTop: 16 }}
          onFinish={(values) => request.mutate(values)}
        >
          <Form.Item
            name="email"
            label="新邮箱"
            rules={[
              { required: true, message: '请输入新邮箱。' },
              { type: 'email', message: '邮箱格式不正确。' },
            ]}
          >
            <Input autoComplete="email" style={{ maxWidth: 360 }} />
          </Form.Item>
          <Button type="primary" htmlType="submit" loading={request.isPending}>
            发送验证邮件
          </Button>
        </Form>
      ) : (
        <p className="panel-note">邮件服务未启用。</p>
      )}
    </Panel>
  );
}
