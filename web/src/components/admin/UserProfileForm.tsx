import { useEffect } from 'react';
import { App as AntApp, Button, Form, Input, Select } from 'antd';
import { SaveOutlined } from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { Group, RoleInfo, UpdateUserRequest, UserDetail } from '../../api/types';

interface FormValues {
  displayName: string;
  email?: string;
  roleIds: string[];
  mfaRequired: 'inherit' | 'on' | 'off';
  groupIds: string[];
}

interface Props {
  user: UserDetail;
  groups: Group[];
  roles: RoleInfo[];
}

export default function UserProfileForm({ user, groups, roles }: Props) {
  const [form] = Form.useForm<FormValues>();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();

  useEffect(() => {
    form.setFieldsValue({
      displayName: user.displayName,
      email: user.email ?? undefined,
      roleIds: user.roles.map((role) => role.id),
      mfaRequired: user.mfaRequired === null ? 'inherit' : user.mfaRequired ? 'on' : 'off',
      groupIds: user.groups.map((group) => group.id),
    });
  }, [form, user]);

  const save = useMutation({
    mutationFn: (values: FormValues) => {
      const payload: UpdateUserRequest = {
        displayName: values.displayName,
        email: values.email?.trim() || null,
        roleIds: values.roleIds ?? [],
        mfaRequired: values.mfaRequired === 'inherit' ? null : values.mfaRequired === 'on',
        groupIds: values.groupIds ?? [],
      };
      return api.users.update(user.id, payload);
    },
    onSuccess: () => {
      message.success('已保存。');
      queryClient.invalidateQueries({ queryKey: ['user', user.id] });
      queryClient.invalidateQueries({ queryKey: ['users'] });
      queryClient.invalidateQueries({ queryKey: ['session'] });
    },
    onError: (error) => {
      message.error(error instanceof ApiError ? error.message : '保存失败。');
    },
  });

  return (
    <Form form={form} layout="vertical" onFinish={(values) => save.mutate(values)} requiredMark={false}>
      <Form.Item
        name="displayName"
        label="显示名称"
        rules={[{ required: true, message: '请输入显示名称。' }, { max: 128 }]}
      >
        <Input style={{ maxWidth: 360 }} />
      </Form.Item>

      <Form.Item name="email" label="邮箱" rules={[{ type: 'email', message: '邮箱格式不正确。' }]}>
        <Input style={{ maxWidth: 360 }} placeholder="you@example.com" />
      </Form.Item>

      <Form.Item name="roleIds" label="角色" extra="角色决定平台权限，保存后立即生效；组继承的角色不受这里影响。">
        <Select
          mode="multiple"
          allowClear
          placeholder="选择角色"
          style={{ maxWidth: 480 }}
          options={roles.map((role) => ({
            value: role.id,
            label: role.isBuiltin ? `${role.name}（内置）` : role.name,
          }))}
        />
      </Form.Item>

      <Form.Item name="groupIds" label="用户组">
        <Select
          mode="multiple"
          allowClear
          placeholder="选择用户组"
          style={{ maxWidth: 480 }}
          options={groups.map((group) => ({ value: group.id, label: group.name }))}
        />
      </Form.Item>

      <Form.Item
        name="mfaRequired"
        label="多因素认证"
        extra="跟随平台策略时，由全局设置决定是否强制。"
      >
        <Select
          style={{ width: 180 }}
          options={[
            { value: 'inherit', label: '跟随平台策略' },
            { value: 'on', label: '强制要求' },
            { value: 'off', label: '不要求' },
          ]}
        />
      </Form.Item>

      <div>
        <Button type="primary" htmlType="submit" icon={<SaveOutlined />} loading={save.isPending}>
          保存资料
        </Button>
      </div>
    </Form>
  );
}
