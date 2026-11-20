import { App as AntApp, Button, Tag } from 'antd';
import { ReloadOutlined, RightOutlined } from '@ant-design/icons';
import { useNavigate } from 'react-router-dom';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../../api';
import type { GatewayConfigStatus } from '../../../api/types';
import { useGatewayChangeset, useGatewayConfigStatus, useSession } from '../../../hooks';
import { hasPermission } from '../../../lib/permissions';
import { formatDateTime } from '../../../lib/format';

const STATUS_META: Record<
  GatewayConfigStatus['status'],
  { label: string; color: string }
> = {
  applied: { label: '已生效', color: 'green' },
  pending: { label: '等待生效', color: 'gold' },
  failed: { label: '未生效', color: 'red' },
};

export default function GatewayConfigStatusBar() {
  const status = useGatewayConfigStatus();
  const changeset = useGatewayChangeset();
  const session = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const canWrite = hasPermission(session.data, 'gateway.write');

  const retry = useMutation({
    mutationFn: api.gateway.config.apply,
    onSuccess: () => {
      message.success('已重新触发应用。');
      queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
    },
    onError: (error) =>
      message.error(error instanceof ApiError ? error.message : '重试失败。'),
  });

  if (!status.data) {
    return null;
  }

  const data = status.data;
  const meta = STATUS_META[data.status];
  const published = data.desiredVersion > 0 || data.appliedVersion > 0;
  const pendingChanges = changeset.data?.changes.length ?? 0;
  const payloadUnchanged = changeset.data?.payloadUnchanged ?? false;

  return (
    <div className="gateway-status" role="status" aria-live="polite">
      <div className="gateway-status-main">
        <Tag color={meta.color}>{meta.label}</Tag>
        {published ? (
          <span>
            运行中版本 <strong>{data.desiredVersion}</strong>
          </span>
        ) : (
          <span>尚未发布配置</span>
        )}
        {data.appliedAt ? (
          <span className="gateway-status-note">{formatDateTime(data.appliedAt)}</span>
        ) : null}
        {changeset.data && pendingChanges > 0 && !payloadUnchanged ? (
          <span>
            未发布变更 <strong>{pendingChanges}</strong> 项
          </span>
        ) : null}
      </div>

      <button
        type="button"
        className="gateway-status-link"
        onClick={() => navigate('/admin/gateway/publish')}
      >
        配置发布 <RightOutlined />
      </button>

      {data.status !== 'applied' && canWrite ? (
        <div className="gateway-status-actions">
          <Button
            size="small"
            icon={<ReloadOutlined />}
            loading={retry.isPending}
            onClick={() => retry.mutate()}
          >
            重试应用
          </Button>
        </div>
      ) : null}

      {data.status !== 'applied' && data.lastError ? (
        <div className="gateway-status-error">{data.lastError}</div>
      ) : null}
    </div>
  );
}
