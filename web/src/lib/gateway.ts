import type { GatewayApply, GatewayProtection, GatewayRoute } from '../api/types';

interface Notifier {
  success: (content: string) => void;
  warning: (content: string) => void;
  error: (content: string) => void;
}

/** 阶段 5 起保存只写草稿；生效统一在「配置发布」页发布。 */
export function notifyGatewayDraft(message: Notifier) {
  message.success('已保存为草稿，尚未发布；可在「配置发布」页查看变更并发布。');
}

/** 发布/回滚结果分三种提示；发布失败与生效失败不能混成一条错误。 */
export function notifyGatewayApply(message: Notifier, apply: GatewayApply) {
  if (apply.status === 'applied') {
    message.success(`已发布并生效（版本 ${apply.version}）。`);
    return;
  }

  if (apply.status === 'pending') {
    message.warning(`已发布，尚未生效（版本 ${apply.version}，等待应用）。`);
    return;
  }

  message.error(
    `已发布，尚未生效（版本 ${apply.version}，应用失败：${apply.error ?? '未知错误'}）。`,
  );
}

export const PROTECTION_LABELS: Record<GatewayProtection, string> = {
  bearer: 'Bearer',
  session: 'Session',
  public: 'Public',
};

export const PROTECTION_TAG_COLORS: Record<GatewayProtection, string> = {
  bearer: 'purple',
  session: 'blue',
  public: 'default',
};

export const PROTECTION_DESCRIPTIONS: Record<GatewayProtection, string> = {
  bearer: '校验 opaque 访问令牌，换取内部 JWT 后转发；可要求资源与授权范围。',
  session: '业务应用自行维护页面会话，网关不做平台级鉴权。',
  public: '不要求任何令牌，任何人都可以访问该路由。',
};

export function routeMatchText(route: GatewayRoute) {
  const path = route.pathPrefix ?? route.pathPattern ?? '所有路径';
  return route.hosts.length > 0 ? `${route.hosts.join('、')} ${path}` : path;
}
