import { useEffect } from 'react';
import { Alert, App as AntApp, Button, Form, Modal, Select } from 'antd';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { Group, RoleInfo } from '../../../api/types';

interface RoleForm {
  roleIds: string[];
}

export default function GroupRolesModal({
  open,
  group,
  roles,
  onCancel,
  onSaved,
}: {
  open: boolean;
  group: Group | null;
  roles: RoleInfo[];
  onCancel: () => void;
  onSaved: () => void;
}) {
  const [form] = Form.useForm<RoleForm>();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();

  const assigned = useQuery({
    queryKey: ['group-roles', group?.id],
    queryFn: () => api.groups.roles(group!.id),
    enabled: open && Boolean(group),
  });

  useEffect(() => {
    if (open && assigned.data) {
      form.setFieldsValue({ roleIds: assigned.data.map((role) => role.id) });
    }
  }, [assigned.data, form, open]);

  const save = useMutation({
    mutationFn: (values: RoleForm) => api.groups.setRoles(group!.id, values.roleIds ?? []),
    onSuccess: () => {
      message.success('用户组角色已更新。');
      queryClient.invalidateQueries({ queryKey: ['group-roles', group?.id] });
      queryClient.invalidateQueries({ queryKey: ['groups'] });
      queryClient.invalidateQueries({ queryKey: ['roles'] });
      queryClient.invalidateQueries({ queryKey: ['users'] });
      onSaved();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '保存失败。'),
  });

  return (
    <Modal
      title={`用户组角色 · ${group?.name ?? ''}`}
      open={open}
      onCancel={onCancel}
      onOk={() => {
        // 分配结果没回来时禁止保存，避免把空列表当成「全部取消」提交
        if (!assigned.isLoading && !assigned.isError) {
          form.submit();
        }
      }}
      okText="保存"
      okButtonProps={{ disabled: assigned.isLoading || assigned.isError }}
      confirmLoading={save.isPending}
      destroyOnHidden
    >
      <Alert
        type="info"
        showIcon
        style={{ marginBottom: 16 }}
        message="组内成员会继承这些角色。"
      />
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ roleIds: [] }}
        onFinish={(values) => save.mutate(values)}
      >
        <Form.Item name="roleIds" label="角色">
          <Select
            mode="multiple"
            allowClear
            placeholder="选择角色"
            loading={assigned.isLoading}
            options={roles.map((role) => ({
              value: role.id,
              label: role.isBuiltin ? `${role.name}（内置）` : role.name,
            }))}
          />
        </Form.Item>
        {assigned.isError ? (
          <Alert
            type="error"
            showIcon
            message="角色分配没有完成。"
            action={
              <Button size="small" onClick={() => assigned.refetch()}>
                重试
              </Button>
            }
          />
        ) : null}
      </Form>
    </Modal>
  );
}
