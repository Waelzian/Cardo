import { forwardRef, useEffect, useImperativeHandle } from 'react';
import { App as AntApp, Form, Input, Select } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { applyFieldErrors } from '../../lib/formErrors';
import { useSession } from '../../hooks';
import { hasPermission } from '../../lib/permissions';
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
  /** 保存状态上抛给页面，页头的保存按钮据此显示 loading。 */
  onSavingChange?: (saving: boolean) => void;
}

export interface UserProfileFormHandle {
  submit: () => void;
}

const UserProfileForm = forwardRef<UserProfileFormHandle, Props>(function UserProfileForm(
  { user, groups, roles, onSavingChange },
  ref,
) {
  const [form] = Form.useForm<FormValues>();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const session = useSession();
  const readOnly = !hasPermission(session.data, 'users.write');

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
      if (applyFieldErrors(form, error)) {
        return;
      }

      message.error(error instanceof ApiError ? error.message : '保存失败。');
    },
  });

  useEffect(() => {
    onSavingChange?.(save.isPending);
  }, [save.isPending, onSavingChange]);

  // 页头的主操作在表单之外，通过句柄触发同一份校验与提交
  useImperativeHandle(ref, () => ({ submit: () => form.submit() }), [form]);

  return (
    <Form
      form={form}
      layout="vertical"
      disabled={readOnly}
      onFinish={(values) => save.mutate(values)}
      requiredMark={false}
      style={{ maxWidth: 520 }}
    >
      <Form.Item
        name="displayName"
        label="显示名称"
        rules={[{ required: true, message: '请输入显示名称。' }, { max: 128 }]}
      >
        <Input maxLength={128} />
      </Form.Item>

      <Form.Item name="email" label="邮箱" rules={[{ type: 'email', message: '邮箱格式不正确。' }]}>
        <Input placeholder="you@example.com" maxLength={256} />
      </Form.Item>

      <Form.Item name="roleIds" label="角色">
        <Select
          mode="multiple"
          allowClear
          placeholder="选择角色"
          style={{ width: '100%' }}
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
          style={{ width: '100%' }}
          options={groups.map((group) => ({ value: group.id, label: group.name }))}
        />
      </Form.Item>

      <Form.Item name="mfaRequired" label="多因素认证" style={{ marginBottom: 0 }}>
        <Select
          style={{ width: 180 }}
          options={[
            { value: 'inherit', label: '跟随平台策略' },
            { value: 'on', label: '强制要求' },
            { value: 'off', label: '不要求' },
          ]}
        />
      </Form.Item>
    </Form>
  );
});

export default UserProfileForm;
