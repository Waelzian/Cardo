import type { UserStatus } from '../api/types';

/** 用户状态在界面上的统一写法：圆点 + 文字，不用彩色整块。 */
export const userStatusMeta: Record<UserStatus, { label: string; dot: string }> = {
  pending: { label: '待激活', dot: 'warn' },
  active: { label: '已启用', dot: '' },
  disabled: { label: '已停用', dot: 'danger' },
};
