export type UserStatus = 'pending' | 'active' | 'disabled';

export interface SessionUser {
  id: string;
  userName: string;
  displayName: string;
  email: string | null;
  isPlatformAdmin: boolean;
  permissions: string[];
  roles: string[];
  status: UserStatus;
  mfaMethods: string[];
  mfaRequired: boolean;
}

export interface BrowserAccount {
  userId: string;
  userName: string;
  displayName: string;
  isCurrent: boolean;
  requiresReauth: boolean;
}

export interface AccountsResponse {
  accounts: BrowserAccount[];
  maxAccounts: number;
}

export interface AccountSessionResponse {
  activeUser: SessionUser | null;
}

export type LoginStatus = 'ok' | 'mfa_required' | 'mfa_enrollment_required';

export interface LoginResponse {
  status: LoginStatus;
  challengeId: string | null;
  methods: string[] | null;
  user: SessionUser | null;
}

export interface InvitationPreview {
  userName: string;
  displayName: string;
  email: string | null;
  expiresAt: string;
}

export interface RegistrationStatus {
  enabled: boolean;
  emailDeliveryAvailable: boolean;
}

export interface RegisterRequest {
  userName: string;
  email: string;
  displayName: string;
  password: string;
}
