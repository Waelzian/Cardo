import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Alert, App as AntApp, Button, Input, Modal } from 'antd';
import { RocketOutlined } from '@ant-design/icons';
import { useQueryClient } from '@tanstack/react-query';
import { ApiError } from '../../../../api';
import {
  useGatewayChangeset,
  useGatewayPublish,
  useSession,
} from '../../../../hooks';
import { hasPermission } from '../../../../lib/permissions';
import { notifyGatewayApply } from '../../../../lib/gateway';
import StateView from '../../../layout/StateView';
import { AffectedTable, ChangesTable } from './ChangesetTables';
import { ValidationList } from './ValidationList';

export default function ChangesetTab({ onChanged }: { onChanged?: () => void }) {
  const changeset = useGatewayChangeset();
  const session = useSession();
  const publish = useGatewayPublish();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const { message } = AntApp.useApp();
  const [note, setNote] = useState('');
  const [confirming, setConfirming] = useState(false);

  const canPublish = hasPermission(session.data, 'gateway.publish');
  const canWrite = hasPermission(session.data, 'gateway.write');

  const data = changeset.data;
  const runtimeImpacts = useMemo(
    () => data?.changes.filter((change) => change.runtimeImpact).length ?? 0,
    [data],
  );

  const publishDisabledReason =
    data && data.validation.blocking.length > 0
      ? '存在依赖校验阻断项，修复后才能发布。'
      : null;

  const doPublish = () => {
    setConfirming(false);
    publish.mutate(note.trim() || null, {
      onSuccess: (result) => {
        setNote('');
        notifyGatewayApply(message, result.apply);
        onChanged?.();
        void queryClient.invalidateQueries({ queryKey: ['gateway-publishes'] });
      },
      onError: (error) =>
        message.error(
          error instanceof ApiError ? error.message : '发布失败。',
        ),
    });
  };

  if (changeset.isLoading) {
    return <StateView kind="loading" variant="table" rows={4} />;
  }

  if (changeset.isError || !data) {
    return <StateView kind="error" onRetry={() => changeset.refetch()} />;
  }

  const hasChanges = data.changes.length > 0;
  const lastRollback =
    data.lastRollbackFromVersion !== null && data.lastRollbackToVersion !== null;

  return (
    <div className="stack">
      {lastRollback && hasChanges ? (
        <Alert
          type="warning"
          showIcon
          message={`最近一次操作为回滚（v${data.lastRollbackFromVersion} → v${data.lastRollbackToVersion}）`}
          description="下方待发布变更来自被回滚的草稿修改，重新发布将恢复它们。"
        />
      ) : null}

      {!data.hasBaseline ? (
        <Alert
          type="info"
          showIcon
          message="尚无发布基线"
          description="当前差异以空配置为基准，首次发布后基线将随发布记录建立。"
        />
      ) : null}

      {data.payloadUnchanged && hasChanges ? (
        <Alert
          type="info"
          showIcon
          message="运行配置不变"
          description="以下变更只涉及显示名称、描述等非运行字段，发布不会产生新版本。"
        />
      ) : null}

      <div className="publish-meta">
        <span>基线版本 {data.baselineVersion ?? '—'}</span>
        <span>变更 {data.changes.length} 项</span>
        {runtimeImpacts > 0 ? <span>影响运行面 {runtimeImpacts} 项</span> : null}
      </div>

      {data.validation.blocking.length > 0 ? (
        <ValidationList issues={data.validation.blocking} kind="blocking" />
      ) : null}
      {data.validation.warnings.length > 0 ? (
        <ValidationList issues={data.validation.warnings} kind="warning" />
      ) : null}

      {hasChanges ? (
        <>
          <ChangesTable changes={data.changes} />

          {data.affected.length > 0 ? (
            <>
              <h2 className="section-title">连带影响对象</h2>
              <AffectedTable affected={data.affected} />
            </>
          ) : null}

          {canWrite ? (
            <div className="publish-action">
              <Input.TextArea
                rows={2}
                maxLength={256}
                placeholder="发布说明（可选，进入发布记录）"
                value={note}
                onChange={(event) => setNote(event.target.value)}
              />
              {canPublish ? (
                <Button
                  type="primary"
                  icon={<RocketOutlined />}
                  disabled={publishDisabledReason !== null}
                  onClick={() => setConfirming(true)}
                >
                  发布
                </Button>
              ) : (
                <span className="text-secondary">当前账号无发布权限，只能编辑草稿。</span>
              )}
              {publishDisabledReason ? (
                <span className="text-secondary">{publishDisabledReason}</span>
              ) : null}
            </div>
          ) : null}
        </>
      ) : (
        <StateView
          kind="empty"
          title="草稿与运行中配置一致。"
          action={
            <Button onClick={() => navigate('/admin/gateway/applications')}>
              查看业务应用
            </Button>
          }
        />
      )}

      <Modal
        title="确认发布"
        open={confirming}
        onOk={doPublish}
        okText="发布"
        confirmLoading={publish.isPending}
        onCancel={() => setConfirming(false)}
        width={480}
      >
        <p>
          将把草稿配置发布为运行中配置：变更 {data.changes.length} 项
          （影响运行面 {runtimeImpacts} 项）
          {note.trim() ? `，备注「${note.trim()}」` : ''}。
        </p>
        <p className="text-secondary">
          发布会原子切换运行配置；应用失败时旧配置继续服务，可在状态栏重试。
        </p>
      </Modal>
    </div>
  );
}
