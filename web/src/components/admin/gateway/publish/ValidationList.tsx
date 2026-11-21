import { Alert, List } from 'antd';
import type { GatewayValidationIssue } from '../../../../api/types';

/** 依赖校验结果：阻断项（error）与提醒项（warning）共用同一列表。 */
export function ValidationList({
  issues,
  kind,
}: {
  issues: GatewayValidationIssue[];
  kind: 'blocking' | 'warning';
}) {
  const blocking = kind === 'blocking';

  return (
    <Alert
      type={blocking ? 'error' : 'warning'}
      showIcon
      message={blocking ? `存在 ${issues.length} 项阻断，发布将被拒绝` : `${issues.length} 项提醒`}
      description={
        <List
          size="small"
          dataSource={issues}
          renderItem={(issue) => (
            <List.Item className="text-secondary">
              <div>
                <div>{issue.message}</div>
                {!issue.id ? null : (
                  <div className="text-secondary">{issue.hint}</div>
                )}
              </div>
            </List.Item>
          )}
        />
      }
    />
  );
}
