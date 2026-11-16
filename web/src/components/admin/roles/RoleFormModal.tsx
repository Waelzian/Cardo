import {
  Alert,
  App as AntApp,
  Button,
  Checkbox,
  Form,
  Input,
  Modal,
  Space,
  Tag,
  Typography,
} from 'antd';
import { useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { PermissionInfo, RoleInfo } from '../../../api/types';

interface RoleForm {
  name: string;
  description?: string;
  permissions: string[];
}

function groupPermissions(catalog: PermissionInfo[], excludeAdmin: boolean) {
  const groups = new Map<string, PermissionInfo[]>();

  for (const permission of catalog) {
    if (excludeAdmin && permission.value === 'platform.admin') {
      continue;
    }

    const list = groups.get(permission.group) ?? [];
    list.push(permission);
    groups.set(permission.group, list);
  }

  return [...groups.entries()];
}

export default function RoleFormModal({
  open,
  role,
  catalog,
  catalogFailed,
  onCatalogRetry,
  onCancel,
  onSaved,
}: {
  open: boolean;
  role: RoleInfo | null;
  catalog: PermissionInfo[];
  catalogFailed?: boolean;
  onCatalogRetry?: () => void;
  onCancel: () => void;
  onSaved: () => void;
}) {
  const [form] = Form.useForm<RoleForm>();
  const { message } = AntApp.useApp();
  const readOnly = Boolean(role?.isBuiltin);
  const groups = groupPermissions(catalog, !role?.isBuiltin);

  const save = useMutation({
    mutationFn: (values: RoleForm) => {
      const payload = {
        name: values.name.trim(),
        description: values.description?.trim() || null,
        permissions: values.permissions ?? [],
      };

      return role ? api.roles.update(role.id, payload) : api.roles.create(payload);
    },
    onSuccess: () => {
      message.success(role ? '角色已更新。' : '角色已创建。');
      form.resetFields();
      onSaved();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '保存失败。'),
  });

  return (
    <Modal
      title={role ? (readOnly ? `角色权限 · ${role.name}` : `编辑角色 · ${role.name}`) : '新建角色'}
      open={open}
      onCancel={() => {
        form.resetFields();
        onCancel();
      }}
      onOk={readOnly ? undefined : () => form.submit()}
      okText="保存"
      cancelText={readOnly ? '关闭' : '取消'}
      footer={readOnly ? null : undefined}
      confirmLoading={save.isPending}
      width={720}
      destroyOnHidden
    >
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{
          name: role?.name,
          description: role?.description ?? undefined,
          permissions: role?.permissions ?? [],
        }}
        onFinish={(values) => save.mutate(values)}
      >
        <Form.Item
          name="name"
          label="角色名"
          rules={[
            { required: true, message: '请输入角色名。' },
            { pattern: /^[A-Za-z0-9._-]{2,64}$/, message: '2–64 位，可含字母、数字、点、下划线、连字符。' },
          ]}
        >
          <Input disabled={readOnly || Boolean(role)} />
        </Form.Item>

        <Form.Item name="description" label="说明">
          <Input.TextArea rows={2} maxLength={256} showCount disabled={readOnly} />
        </Form.Item>

        <Form.Item name="permissions" label="权限">
          {!readOnly && groups.length === 0 ? (
            <Alert
              type="error"
              showIcon
              message="权限清单没有完成。"
              action={
                <Button size="small" onClick={onCatalogRetry}>
                  重试
                </Button>
              }
            />
          ) : readOnly ? (
            <Space wrap>
              {role?.permissions.map((permission) => (
                <Tag key={permission} color="blue">
                  {catalog.find((item) => item.value === permission)?.displayName ?? permission}
                </Tag>
              ))}
            </Space>
          ) : (
            <Checkbox.Group style={{ width: '100%' }}>
              <Space direction="vertical" size={16} style={{ width: '100%' }}>
                {groups.map(([group, permissions]) => (
                  <div key={group}>
                    <Typography.Text strong>{group}</Typography.Text>
                    <div style={{ marginTop: 6 }}>
                      <Space direction="vertical" size={4}>
                        {permissions.map((permission) => (
                          <Checkbox key={permission.value} value={permission.value}>
                            <Space size={6}>
                              <span>{permission.displayName}</span>
                              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                                {permission.value}
                              </Typography.Text>
                            </Space>
                          </Checkbox>
                        ))}
                      </Space>
                    </div>
                  </div>
                ))}
              </Space>
            </Checkbox.Group>
          )}
        </Form.Item>

        {readOnly ? (
          <Typography.Text type="secondary">内置角色的权限固定，不能修改或删除。</Typography.Text>
        ) : null}
      </Form>
    </Modal>
  );
}
