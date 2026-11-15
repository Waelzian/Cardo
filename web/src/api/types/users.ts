import type { RoleRef } from './oidc';
import type { UserStatus } from './auth';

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

export interface UserListResponse {
  items: UserSummary[];
  total: number;
  page: number;
  pageSize: number;
}

export interface InvitationInfo {
  url: string;
  expiresAt: string;
  emailSent: boolean;
}

export interface CreateUserRequest {
  userName: string;
  email: string | null;
  displayName: string | null;
  roleIds: string[];
  mfaRequired: boolean | null;
  groupIds: string[];
  sendInvitation: boolean;
}

export interface CreateUserResponse {
  user: UserDetail;
  invitation: InvitationInfo;
}

export interface UpdateUserRequest {
  displayName: string;
  email: string | null;
  roleIds: string[];
  mfaRequired: boolean | null;
  groupIds: string[];
}

export interface Group {
  id: string;
  name: string;
  description: string | null;
  memberCount: number;
  createdAt: string;
}
