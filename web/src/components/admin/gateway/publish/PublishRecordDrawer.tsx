import { Alert, Collapse, Descriptions, Drawer, Tag } from 'antd';
import type { GatewayPublishDetail } from '../../../../api/types';
import { useGatewayPublishDetail } from '../../../../hooks';
import { formatDateTime } from '../../../../lib/format';
import { publishStatusText, PUBLISH_SOURCE_LABELS } from '../../../../lib/gatewayPublish';
import { AffectedTable, ChangesTable } from './ChangesetTables';
import { ValidationList } from './ValidationList';
import { BaselineView } from './BaselineView';
import StateView from '../../../layout/StateView';

interface Props {
  open: boolean;
  recordId: string | null;
  onClose: () => void;
}

export default function PublishRecordDrawer({ open, recordId, onClose }: Props) {
  const detail = useGatewayPublishDetail(open ? recordId ?? undefined : undefined);

  const renderBody = (record: GatewayPublishDetail) => (
    <div className="stack">
      <Descriptions
        size="small"
        column={2}
        items={[
          { key: 'version', label: '版本', children: record.version ? `v${record.version}` : '—' },
          { key: 'previous', label: '前一版本', children: record.previousVersion ? `v${record.previousVersion}` : '—' },
          {
            key: 'status',
            label: '状态',
            children: (
              <Tag>{publishStatusText(record.status, record.derivedStatus)}</Tag>
            ),
          },
          { key: 'source', label: '来源', children: PUBLISH_SOURCE_LABELS[record.source] },
          { key: 'by', label: '操作者', children: record.createdByName ?? '系统' },
          { key: 'time', label: '时间', children: formatDateTime(record.createdAt) },
          {
            key: 'applied',
            label: '生效时间',
            children: record.appliedAt ? formatDateTime(record.appliedAt) : '—',
          },
          { key: 'count', label: '变更数', children: record.changeCount },
        ]}
      />

      {record.note ? <p className="text-secondary">{record.note}</p> : null}

      {record.status === 'blocked' && record.validation ? (
        record.validation.blocking.length > 0 ? (
          <ValidationList issues={record.validation.blocking} kind="blocking" />
        ) : null
      ) : null}

      {record.source === 'rollback' ? (
        <Alert
          type="warning"
          showIcon
          message={`回滚 v${record.previousVersion} → v${record.version}`}
          description="本次回滚把运行中配置指回历史快照，不产生新版本；管理表未被修改。"
        />
      ) : record.diff && record.diff.changes.length > 0 ? (
        <>
          <h2 className="section-title">已发布变更</h2>
          <ChangesTable changes={record.diff.changes} />
          {record.diff.affected.length > 0 ? (
            <>
              <h2 className="section-title">连带影响对象</h2>
              <AffectedTable affected={record.diff.affected} />
            </>
          ) : null}
        </>
      ) : record.status === 'blocked' ? (
        <p className="text-secondary">本次发布被校验阻断，未产生任何变更。</p>
      ) : (
        <p className="text-secondary">本次发布没有改变运行配置（仅管理字段）。</p>
      )}

      {record.baseline ? (
        <Collapse
          items={[
            {
              key: 'baseline',
              label: '该版本管理配置',
              children: <BaselineView baseline={record.baseline} />,
            },
          ]}
        />
      ) : null}
    </div>
  );

  return (
    <Drawer
      open={open}
      onClose={onClose}
      width={720}
      title="发布记录详情"
      destroyOnHidden
    >
      {detail.isLoading ? (
        <StateView kind="loading" variant="form" />
      ) : detail.isError || !detail.data ? (
        <StateView kind="error" onRetry={() => detail.refetch()} />
      ) : (
        renderBody(detail.data)
      )}
    </Drawer>
  );
}
