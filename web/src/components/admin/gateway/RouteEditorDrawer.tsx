import { useEffect } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  Alert,
  App as AntApp,
  Button,
  Drawer,
  Form,
  Input,
  InputNumber,
  Radio,
  Select,
  Space,
  Switch,
  Typography,
} from 'antd';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type {
  GatewayClusterSummary,
  GatewayProtection,
  GatewayRoute,
  GatewayRouteRequest,
} from '../../../api/types';
import { useResources, useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import { notifyGatewayApply, PROTECTION_DESCRIPTIONS } from '../../../lib/gateway';
import PermissionGate from '../../PermissionGate';

interface RouteForm {
  name: string;
  displayName: string;
  clusterId: string;
  protection: GatewayProtection;
  resourceIdentifier?: string;
  requiredScopes?: string[];
  stripAuthorization: boolean;
  hosts?: string[];
  pathPrefix?: string;
  stripPrefix: boolean;
  methods?: string[];
  order: number;
  enabled: boolean;
}

const METHODS = ['GET', 'POST', 'PUT', 'PATCH', 'DELETE', 'HEAD', 'OPTIONS'];

export default function RouteEditorDrawer({
  open,
  applicationId,
  route,
  clusters,
  onClose,
  onSaved,
}: {
  open: boolean;
  applicationId: string;
  route: GatewayRoute | null;
  clusters: GatewayClusterSummary[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const [form] = Form.useForm<RouteForm>();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const session = useSession();
  const readOnly = !hasPermission(session.data, 'gateway.write');
  const resources = useResources();

  const protection = Form.useWatch('protection', form) ?? 'public';
  const resourceIdentifier = Form.useWatch('resourceIdentifier', form);
  const pathPrefix = Form.useWatch('pathPrefix', form);

  const resource = (resources.data ?? []).find(
    (item) => item.identifier === resourceIdentifier,
  );

  const scopes = useQuery({
    queryKey: ['resource-scopes', resource?.id],
    queryFn: () => api.resources.scopes(resource!.id),
    enabled: Boolean(resource?.id),
  });

  useEffect(() => {
    if (!open) {
      return;
    }

    if (route) {
      form.setFieldsValue({
        name: route.name,
        displayName: route.displayName,
        clusterId: route.clusterId,
        protection: route.protection,
        resourceIdentifier: route.resourceIdentifier ?? undefined,
        requiredScopes: route.requiredScopes,
        stripAuthorization: route.stripAuthorization,
        hosts: route.hosts,
        pathPrefix: route.pathPrefix ?? undefined,
        stripPrefix: route.stripPrefix,
        methods: route.methods,
        order: route.order,
        enabled: route.enabled,
      });
      return;
    }

    form.resetFields();
    form.setFieldsValue({
      protection: 'public',
      stripAuthorization: true,
      stripPrefix: true,
      order: 0,
      enabled: true,
      methods: [],
      hosts: [],
    });
  }, [open, route, form]);

  const save = useMutation({
    mutationFn: (values: RouteForm) => {
      const payload: GatewayRouteRequest = {
        name: values.name.trim(),
        displayName: values.displayName.trim(),
        clusterId: values.clusterId,
        protection: values.protection,
        resourceIdentifier:
          values.protection === 'bearer' ? values.resourceIdentifier ?? null : null,
        requiredScopes:
          values.protection === 'bearer' ? values.requiredScopes ?? [] : [],
        stripAuthorization:
          values.protection === 'bearer' ? true : values.stripAuthorization,
        hosts: values.hosts ?? [],
        pathPrefix: values.pathPrefix?.trim() || null,
        pathPattern: route?.pathPattern ?? null,
        stripPrefix: values.pathPrefix ? values.stripPrefix : false,
        methods: values.methods ?? [],
        order: values.order ?? 0,
        metadata: route?.metadata ?? {},
        enabled: values.enabled,
      };

      return route
        ? api.gateway.routes.update(route.id, payload)
        : api.gateway.routes.create(applicationId, payload);
    },
    onSuccess: (result) => {
      notifyGatewayApply(message, result.apply);
      queryClient.invalidateQueries({
        queryKey: ['gateway-application', applicationId],
      });
      queryClient.invalidateQueries({ queryKey: ['gateway-applications'] });
      queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
      queryClient.invalidateQueries({ queryKey: ['gateway-clusters'] });
      onSaved();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '保存失败。'),
  });

  return (
    <Drawer
      title={route ? (readOnly ? '查看路由' : '编辑路由') : '新建路由'}
      open={open}
      width={560}
      onClose={onClose}
      destroyOnHidden
      footer={
        readOnly ? null : (
          <Space style={{ display: 'flex', justifyContent: 'flex-end' }}>
            <Button onClick={onClose}>取消</Button>
            <PermissionGate permission="gateway.write" fallback="hidden">
              <Button type="primary" loading={save.isPending} onClick={() => form.submit()}>
                保存
              </Button>
            </PermissionGate>
          </Space>
        )
      }
    >
      <Form<RouteForm>
        form={form}
        layout="vertical"
        disabled={readOnly}
        requiredMark={false}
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
          <Input placeholder="orders-api" />
        </Form.Item>

        <Form.Item
          name="displayName"
          label="显示名称"
          rules={[{ required: true, message: '请输入显示名称。' }]}
        >
          <Input placeholder="订单 API" />
        </Form.Item>

        <Form.Item name="enabled" label="启用" valuePropName="checked">
          <Switch />
        </Form.Item>

        <Form.Item name="protection" label="保护类型" rules={[{ required: true }]}>
          <Radio.Group optionType="button" buttonStyle="solid">
            <Radio.Button value="bearer">Bearer</Radio.Button>
            <Radio.Button value="session">Session</Radio.Button>
            <Radio.Button value="public">Public</Radio.Button>
          </Radio.Group>
        </Form.Item>
        <Typography.Paragraph type="secondary" style={{ marginTop: -8 }}>
          {PROTECTION_DESCRIPTIONS[protection]}
        </Typography.Paragraph>

        <Form.Item
          name="hosts"
          label="Host"
          extra="留空表示不限制 Host；支持 *、*.example.com 或主机:端口。"
        >
          <Select mode="tags" tokenSeparators={[',']} placeholder="orders.example.com" />
        </Form.Item>

        <Form.Item
          name="pathPrefix"
          label="路径前缀"
          rules={[
            {
              validator: async (_, value: string | undefined) => {
                const hosts = form.getFieldValue('hosts') as string[] | undefined;
                if (!value && (hosts ?? []).length === 0) {
                  throw new Error('Host 与路径前缀至少填写一项。');
                }

                if (value && (!value.startsWith('/') || value.endsWith('/') || value.includes('//'))) {
                  throw new Error('路径前缀需以 / 开头且不以 / 结尾，不能包含连续的 //。');
                }
              },
            },
          ]}
        >
          <Input placeholder="/apps/orders" />
        </Form.Item>

        {pathPrefix ? (
          <Form.Item
            name="stripPrefix"
            label="转发时移除该路径前缀"
            valuePropName="checked"
            extra="关闭时只按前缀匹配，转发保留完整路径。"
          >
            <Switch />
          </Form.Item>
        ) : null}

        <Form.Item
          name="clusterId"
          label="上游集群"
          rules={[{ required: true, message: '请选择上游集群。' }]}
          extra={
            clusters.length === 0 ? (
              <Typography.Link onClick={() => navigate('/admin/gateway/clusters')}>
                还没有可用集群，先创建上游集群
              </Typography.Link>
            ) : undefined
          }
        >
          <Select
            placeholder="选择集群"
            options={clusters.map((cluster) => ({
              value: cluster.id,
              label: `${cluster.displayName}（${cluster.name}）`,
              disabled: !cluster.enabled || cluster.enabledDestinationCount === 0,
            }))}
            notFoundContent="没有可用集群"
          />
        </Form.Item>

        {protection === 'bearer' ? (
          <>
            <Form.Item
              name="resourceIdentifier"
              label="业务资源"
              rules={[{ required: true, message: 'bearer 路由必须选择业务资源。' }]}
              extra={
                resource ? (
                  <Typography.Link onClick={() => navigate(`/admin/resources/${resource.id}`)}>
                    查看资源与授权范围
                  </Typography.Link>
                ) : undefined
              }
            >
              <Select
                placeholder="选择资源"
                onChange={() => form.setFieldValue('requiredScopes', [])}
                options={(resources.data ?? [])
                  .filter((item) => item.enabled)
                  .map((item) => ({
                    value: item.identifier,
                    label: `${item.displayName}（${item.identifier}）`,
                  }))}
                notFoundContent="没有启用中的业务资源"
              />
            </Form.Item>

            <Form.Item
              name="requiredScopes"
              label="必需授权范围"
              extra="令牌必须同时包含全部所选范围；留空表示不限制。"
            >
              <Select
                mode="multiple"
                allowClear
                placeholder={resource ? '选择授权范围' : '先选择业务资源'}
                disabled={!resource || scopes.isLoading}
                options={(scopes.data ?? []).map((scope) => ({
                  value: scope.name,
                  label: `${scope.displayName}（${scope.name}）`,
                }))}
                notFoundContent={resource ? '该资源还没有授权范围' : undefined}
              />
            </Form.Item>
          </>
        ) : (
          <>
            <Form.Item
              name="stripAuthorization"
              label="剥离 Authorization"
              valuePropName="checked"
              extra="默认移除客户端携带的 Authorization，避免业务应用误用平台令牌。"
            >
              <Switch />
            </Form.Item>

            {protection === 'session' ? (
              <Alert
                type="info"
                showIcon
                message="平台级鉴权未启用"
                description="网关不校验平台令牌，业务应用自行维护页面会话与鉴权。"
                style={{ marginBottom: 16 }}
              />
            ) : null}
          </>
        )}

        <Form.Item name="methods" label="请求方法" extra="留空表示全部方法。">
          <Select
            mode="multiple"
            allowClear
            placeholder="全部方法"
            options={METHODS.map((method) => ({ value: method, label: method }))}
          />
        </Form.Item>

        <Form.Item
          name="order"
          label="顺序"
          extra="数值越小越先匹配；默认 0。"
        >
          <InputNumber min={-10000} max={10000} step={1} style={{ width: 160 }} />
        </Form.Item>
      </Form>
    </Drawer>
  );
}
