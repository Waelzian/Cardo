import type {
  GatewayChangeEntry,
  GatewayPublishDerivedStatus,
  GatewayPublishRecordSource,
  GatewayPublishRecordStatus,
} from '../api/types';

export const CHANGE_KIND_LABELS: Record<GatewayChangeEntry['kind'], string> = {
  application: '业务应用',
  route: '路由',
  cluster: '上游集群',
  destination: '目标实例',
};

export const CHANGE_OPERATION_META: Record<
  GatewayChangeEntry['operation'],
  { label: string; color: string }
> = {
  added: { label: '新增', color: 'green' },
  updated: { label: '修改', color: 'blue' },
  removed: { label: '删除', color: 'red' },
};

export const PUBLISH_STATUS_LABELS: Record<GatewayPublishRecordStatus, string> = {
  adopted: '基线',
  published: '已发布',
  blocked: '被阻断',
};

export const PUBLISH_SOURCE_LABELS: Record<GatewayPublishRecordSource, string> = {
  adopt: '基线种子',
  publish: '发布',
  rollback: '回滚',
};

export const PUBLISH_DERIVED_LABELS: Record<GatewayPublishDerivedStatus, string> = {
  applied: '生效中',
  pending: '等待生效',
  failed: '应用失败',
  superseded: '已被取代',
};

export const PUBLISH_DERIVED_COLORS: Record<GatewayPublishDerivedStatus, string> = {
  applied: 'green',
  pending: 'gold',
  failed: 'red',
  superseded: 'default',
};

/** 记录行的状态展示：派生状态优先，无派生状态（被阻断/基线）用记录状态。 */
export function publishStatusText(status: GatewayPublishRecordStatus, derived: GatewayPublishDerivedStatus | null) {
  if (derived) {
    return PUBLISH_DERIVED_LABELS[derived];
  }
  return PUBLISH_STATUS_LABELS[status];
}
