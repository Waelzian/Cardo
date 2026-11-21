import { useState } from 'react';
import { App as AntApp, Button, Modal, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ApiError } from '../../../../api';
import type { GatewayPublishListItem } from '../../../../api/types';
import { useGatewayPublishes, useGatewayRollback, useSession } from '../../../../hooks';
import { hasPermission } from '../../../../lib/permissions';
import { formatDateTime } from '../../../../lib/format';
import {
  publishStatusText,
  PUBLISH_DERIVED_COLORS,
  PUBLISH_SOURCE_LABELS,
} from '../../../../lib/gatewayPublish';
import StateView from '../../../layout/StateView';
import PublishRecordDrawer from './PublishRecordDrawer';

export default function PublishHistoryTab({ onGoChanges }: { onGoChanges?: () => void }) {
  const publishes = useGatewayPublishes();
  const session = useSession();
  const rollback = useGatewayRollback();
  const { message } = AntApp.useApp();
  const [detailId, setDetailId] = useState<string | null>(null);
  const [rollbackTarget, setRollbackTarget] = useState<GatewayPublishListItem | null>(null);

  const canPublish = hasPermission(session.data, 'gateway.publish');

  const doRollback = () => {
    if (!rollbackTarget) {
      return;
    }
    const target = rollbackTarget;
    setRollbackTarget(null);
    rollback.mutate(
      { id: target.id, note: null },
      {
        onSuccess: (result) => {
          message.success(
            `已回滚到版本 ${result.record.version}（${result.apply.status === 'applied' ? '已生效' : '等待应用'}）。`,
          );
        },
        onError: (error) =>
          message.error(error instanceof ApiError ? error.message : '回滚失败。'),
      },
    );
  };

  const columns: ColumnsType<GatewayPublishListItem> = [
    {
      title: '版本',
      dataIndex: 'version',
      width: 120,
      render: (_, record) =>
        record.version ? (
          <span className="tabular nowrap">
            v{record.version}
            {record.isCurrent ? <Tag color="green">当前生效</Tag> : null}
          </span>
        ) : (
          <span className="text-secondary">—</span>
        ),
    },
    {
      title: '时间',
      dataIndex: 'createdAt',
      width: 180,
      render: (_, record) => (
        <span className="tabular nowrap text-secondary">
          {formatDateTime(record.createdAt)}
        </span>
      ),
    },
    {
      title: '操作者',
      dataIndex: 'createdByName',
      width: 140,
      render: (_, record) => record.createdByName ?? <span className="text-secondary">系统</span>,
    },
    {
      title: '来源',
      dataIndex: 'source',
      width: 150,
      render: (_, record) =>
        record.source === 'rollback' ? (
          <Tag color="orange">回滚 v{record.previousVersion} → v{record.version}</Tag>
        ) : (
          PUBLISH_SOURCE_LABELS[record.source]
        ),
    },
    {
      title: '变更数',
      dataIndex: 'changeCount',
      width: 80,
      render: (_, record) =>
        record.source === 'rollback' ? (
          <span className="text-secondary">—</span>
        ) : (
          <span className="tabular">{record.changeCount}</span>
        ),
    },
    {
      title: '备注',
      dataIndex: 'note',
      ellipsis: true,
      render: (_, record) =>
        record.note ? (
          <span className="text-secondary">{record.note}</span>
        ) : (
          <span className="text-secondary">—</span>
        ),
    },
    {
      title: '状态',
      dataIndex: 'derivedStatus',
      width: 120,
      render: (_, record) => {
        if (record.derivedStatus) {
          return (
            <Tag color={PUBLISH_DERIVED_COLORS[record.derivedStatus]}>
              {publishStatusText(record.status, record.derivedStatus)}
            </Tag>
          );
        }
        return publishStatusText(record.status, null);
      },
    },
    {
      title: '操作',
      width: 170,
      render: (_, record) => (
        <span className="row-actions">
          <Button type="link" size="small" onClick={() => setDetailId(record.id)}>
            详情
          </Button>
          {canPublish &&
          !record.isCurrent &&
          (record.status === 'published' || record.status === 'adopted') &&
          record.version !== null ? (
            <Button type="link" size="small" onClick={() => setRollbackTarget(record)}>
              回滚到此版本
            </Button>
          ) : null}
        </span>
      ),
    },
  ];

  if (publishes.isLoading) {
    return <StateView kind="loading" variant="table" rows={5} />;
  }

  if (publishes.isError) {
    return <StateView kind="error" onRetry={() => publishes.refetch()} />;
  }

  return (
    <>
      <div className="table-wrap">
        <Table
          rowKey={(item) => item.id}
          size="middle"
          dataSource={publishes.data ?? []}
          columns={columns}
          pagination={(publishes.data?.length ?? 0) > 10 ? { pageSize: 10, showSizeChanger: false } : false}
          scroll={{ x: 1100 }}
          locale={{
            emptyText: (
              <StateView
                kind="empty"
                title="还没有发布记录"
                action={
                  onGoChanges ? (
                    <Button onClick={onGoChanges}>查看待发布变更</Button>
                  ) : undefined
                }
              />
            ),
          }}
        />
      </div>

      <PublishRecordDrawer
        open={detailId !== null}
        recordId={detailId}
        onClose={() => setDetailId(null)}
      />

      <Modal
        title="确认回滚"
        open={rollbackTarget !== null}
        onOk={doRollback}
        okText="回滚"
        confirmLoading={rollback.isPending}
        onCancel={() => setRollbackTarget(null)}
        width={480}
      >
        {rollbackTarget ? (
          <>
            <p>运行中配置将回到 v{rollbackTarget.version}。</p>
            <p className="text-secondary">
              草稿中的未发布修改仍保留，将显示为待发布变更；重新发布可恢复它们。
            </p>
          </>
        ) : null}
      </Modal>
    </>
  );
}
