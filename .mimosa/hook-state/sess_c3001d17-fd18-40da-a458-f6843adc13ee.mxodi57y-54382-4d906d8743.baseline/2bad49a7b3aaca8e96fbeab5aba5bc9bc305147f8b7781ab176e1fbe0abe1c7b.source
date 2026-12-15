import type { UserStatus } from "./auth";

export interface RoleRef {
  id: string;
  name: string;
  isBuiltin: boolean;
}

export interface GroupRef {
  id: string;
  name: string;
}

export interface UserSummary {
  id: string;
  userName: string;
  displayName: string;
  email: string | null;
  status: UserStatus;
  isPlatformAdmin: boolean;
  roles: RoleRef[];
  mfaRequired: boolean | null;
  hasTotp: boolean;
  passkeyCount: number;
  groups: string[];
  createdAt: string;
  lastLoginAt: string | null;
}

export interface UserListResponse {
  items: UserSummary[];
  total: number;
  page: number;
  pageSize: number;
}

export interface UserDetail {
  id: string;
  userName: string;
  displayName: string;
  email: string | null;
  status: UserStatus;
  isPlatformAdmin: boolean;
  roles: RoleRef[];
  mfaRequired: boolean | null;
  hasTotp: boolean;
  passkeyCount: number;
  groups: GroupRef[];
  createdAt: string;
  updatedAt: string;
  lastLoginAt: string | null;
  activatedAt: string | null;
  emailVerifiedAt: string | null;
  isLocked: boolean;
  lockedUntil: string | null;
  invitationExpiresAt: string | null;
}

export interface InvitationInfo {
  url: string;
  expiresAt: string;
  emailSent: boolean;
}

export interface CreateUserResponse {
  user: UserDetail;
  /** 仅在发送邀请且生成成功时返回。 */
  invitation: InvitationInfo | null;
}

export interface Group {
  id: string;
  name: string;
  description: string | null;
  memberCount: number;
  createdAt: string;
}

export interface Role {
  id: string;
  name: string;
  description: string | null;
  isBuiltin: boolean;
  permissions: string[];
  userCount: number;
  groupCount: number;
  createdAt: string;
}

export interface PermissionInfo {
  value: string;
  group: string;
  displayName: string;
  description: string | null;
}
