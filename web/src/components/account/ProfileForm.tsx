import { useEffect } from 'react';
import { App as AntApp, Button, Form, Input } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import Panel from '../layout/Panel';
import { formatDateTime } from '../../lib/format';
import type { AccountProfile } from '../../api/types';

interface Props {
  profile: AccountProfile;
}

interface FormValues {
  displayName: string;
}

/** 显示名称可改；登录名与时间只读。 */
export default function ProfileForm({ profile }: Props) {
  const [form] = Form.useForm<FormValues>();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();

  useEffect(() => {
    form.setFieldsValue({ displayName: profile.displayName });
  }, [form, profile.displayName]);

  const save = useMutation({
    mutationFn: (values: FormValues) => api.account.updateProfile(values.displayName.trim()),
    onSuccess: (data) => {
      queryClient.setQueryData(['account-profile'], data);
      queryClient.invalidateQueries({ queryKey: ['session'] });
      message.success('已保存。');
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

      message.error(error instanceof ApiError ? error.message : '没有保存，再试一次。');
    },
  });

  return (
    <Panel title="账号">
      <Form
        form={form}
        layout="vertical"
        className="form-narrow"
        onFinish={(values) => save.mutate(values)}
      >
        <Form.Item label="登录名">
          <Input value={profile.userName} disabled />
        </Form.Item>

        <Form.Item
          name="displayName"
          label="显示名称"
          rules={[
            { required: true, whitespace: true, message: '请输入显示名称。' },
            { max: 128, message: '显示名称最多 128 个字符。' },
          ]}
        >
          <Input maxLength={128} />
        </Form.Item>

        <Button type="primary" htmlType="submit" loading={save.isPending}>
          保存
        </Button>
      </Form>

      <dl className="fact-list">
        <div>
          <dt>创建时间</dt>
          <dd>{formatDateTime(profile.createdAt)}</dd>
        </div>
        <div>
          <dt>最后登录</dt>
          <dd>{formatDateTime(profile.lastLoginAt)}</dd>
        </div>
      </dl>
    </Panel>
  );
}
