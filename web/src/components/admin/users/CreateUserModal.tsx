import { App as AntApp, Form, Input, Modal, Select, Switch } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { CreateUserRequest, Group, InvitationInfo, RoleInfo } from '../../../api/types';

interface CreateForm {
  userName: string;
  displayName?: string;
  email?: string;
  roleIds: string[];
  mfaRequired: 'inherit' | 'on' | 'off';
  groupIds: string[];
  sendInvitation: boolean;
}

export default function CreateUserModal({
  open,
  groups,
  roles,
  onCancel,
  onCreated,
}: {
  open: boolean;
  groups: Group[];
  roles: RoleInfo[];
  onCancel: () => void;
  onCreated: (invitation: InvitationInfo) => void;
}) {
  const [form] = Form.useForm<CreateForm>();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();

  const create = useMutation({
    mutationFn: (payload: CreateUserRequest) => api.users.create(payload),
    onSuccess: (result) => {
      queryClient.invalidateQueries({ queryKey: ['users'] });
      queryClient.invalidateQueries({ queryKey: ['platform-info'] });
      form.resetFields();
      onCreated(result.invitation);
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '创建失败。'),
  });

  function submit(values: CreateForm) {
    void create.mutateAsync({
      userName: values.userName,
      email: values.email?.trim() || null,
      displayName: values.displayName?.trim() || null,
      roleIds: values.roleIds ?? [],
      mfaRequired: values.mfaRequired === 'inherit' ? null : values.mfaRequired === 'on',
      groupIds: values.groupIds ?? [],
      sendInvitation: values.sendInvitation,
    });
  }

  return (
    <Modal
      title="新建用户"
      open={open}
      onCancel={() => {
        form.resetFields();
        onCancel();
      }}
      onOk={() => form.submit()}
      okText="创建并生成邀请"
      confirmLoading={create.isPending}
      width={640}
      destroyOnHidden
    >
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ roleIds: [], groupIds: [], sendInvitation: true, mfaRequired: 'inherit' }}
        onFinish={submit}
      >
        <Form.Item
          name="userName"
          label="登录名"
          rules={[
            { required: true, message: '请输入登录名。' },
            { min: 3, max: 64, message: '登录名长度需在 3 到 64 个字符之间。' },
            { pattern: /^[A-Za-z0-9._-]+$/, message: '只能包含字母、数字、点、下划线和连字符。' },
          ]}
        >
          <Input placeholder="登录名" autoFocus maxLength={64} />
        </Form.Item>

        <Form.Item name="displayName" label="显示名称">
          <Input placeholder="显示名称" maxLength={128} />
        </Form.Item>

        <Form.Item
          name="email"
          label="邮箱"
          rules={[{ type: 'email', message: '邮箱格式不正确。' }]}
        >
          <Input placeholder="you@example.com" maxLength={256} />
        </Form.Item>

        <Form.Item name="roleIds" label="角色">
          <Select
            mode="multiple"
            allowClear
            placeholder="可选"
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
            placeholder="可选"
            options={groups.map((group) => ({ value: group.id, label: group.name }))}
          />
        </Form.Item>

        <Form.Item name="mfaRequired" label="多因素认证">
          <Select
            options={[
              { value: 'inherit', label: '跟随平台策略' },
              { value: 'on', label: '强制要求' },
              { value: 'off', label: '不要求' },
            ]}
          />
        </Form.Item>

        <Form.Item name="sendInvitation" label="发送邀请邮件" valuePropName="checked">
          <Switch />
        </Form.Item>
      </Form>
    </Modal>
  );
}
