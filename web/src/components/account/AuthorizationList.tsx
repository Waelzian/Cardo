import { App as AntApp, Button, Popconfirm, Tag, Tooltip } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import Panel from '../layout/Panel';
import { formatDate } from '../../lib/format';
import type { AuthorizedClient } from '../../api/types';

interface Props {
  clients: AuthorizedClient[];
}

/** 已授权客户端列表。预授权的普通范围不可撤；离线访问单独撤销。 */
export default function AuthorizationList({ clients }: Props) {
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();

  const refresh = () => queryClient.invalidateQueries({ queryKey: ['account-authorizations'] });
  const onError = (error: unknown) =>
    message.error(error instanceof ApiError ? error.message : '操作没有成功，再试一次。');

  const revoke = useMutation({
    mutationFn: (id: string) => api.account.revokeAuthorization(id),
    onSuccess: () => {
      refresh();
      message.success('授权已撤销。');
    },
    onError,
  });

  const revokeOffline = useMutation({
    mutationFn: (id: string) => api.account.revokeOfflineAccess(id),
    onSuccess: () => {
      refresh();
      message.success('离线访问已撤销。');
    },
    onError,
  });

  return (
    <div className="stack">
      {clients.map((client) => {
        const canRevokeAll = client.scopes.some((scope) => scope.revocable && !scope.isOfflineAccess);

        return (
          <Panel
            key={client.id}
            title={
              <span className="auth-client-title">
                {client.displayName}
                {client.preauthorized ? <Tag>预授权</Tag> : null}
              </span>
            }
            extra={
              <Tooltip title={client.clientId}>
                <span className="mono auth-client-key overflow-ellipsis">{client.clientId}</span>
              </Tooltip>
            }
          >
            <div className="scope-rows">
              {client.scopes.map((scope) => (
                <div className="scope-row" key={scope.name}>
                  <span className="scope-name">
                    {scope.displayName}
                  </span>
                  <span className="scope-time">{formatDate(scope.grantedAt)}</span>

                  {scope.isOfflineAccess && scope.revocable ? (
                    <Popconfirm
                      title="撤销后，刷新令牌立即失效，下次访问需要重新授权。"
                      okText="撤销"
                      cancelText="取消"
                      onConfirm={() => revokeOffline.mutate(client.id)}
                    >
                      <Button
                        size="small"
                        type="text"
                        loading={revokeOffline.isPending && revokeOffline.variables === client.id}
                      >
                        撤销
                      </Button>
                    </Popconfirm>
                  ) : null}
                </div>
              ))}
            </div>

            {canRevokeAll ? (
              <div className="scope-actions">
                <Popconfirm
                  title="撤销后，下次访问需要重新授权。"
                  okText="撤销"
                  cancelText="取消"
                  onConfirm={() => revoke.mutate(client.id)}
                >
                  <Button danger size="small" loading={revoke.isPending && revoke.variables === client.id}>
                    撤销授权
                  </Button>
                </Popconfirm>
              </div>
            ) : null}
          </Panel>
        );
      })}
    </div>
  );
}
