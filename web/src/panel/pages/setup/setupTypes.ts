export type SetupFormState = {
  platformName: string;
  publicBaseUrl: string;
  userName: string;
  email: string;
  displayName: string;
  password: string;
  confirm: string;
  smtpEnabled: boolean;
  smtpHost: string;
  smtpPort: string;
  smtpUser: string;
  smtpPassword: string;
  smtpFrom: string;
  smtpStartTls: boolean;
};

export type SetupFieldErrors = {
  platformName?: string | null;
  publicBaseUrl?: string | null;
  userName?: string | null;
  email?: string | null;
  password?: string | null;
  smtpHost?: string | null;
  smtpPort?: string | null;
  smtpFrom?: string | null;
  smtpUser?: string | null;
};

export type SetupFormChange = <K extends keyof SetupFormState>(
  key: K,
  value: SetupFormState[K],
) => void;
