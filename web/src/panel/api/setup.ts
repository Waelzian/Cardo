import { request } from "@/shared/api/http";
import type {
  CompleteSetupRequest,
  CompleteSetupResponse,
  SetupStatus,
  SmtpSettingsInput,
  TestDatabaseResult,
  SetupTestEmailResult,
} from "@/shared/api/types";

export const setupApi = {
  status: () => request<SetupStatus>("/api/setup/status", {}, { allowAuthRedirect: false }),

  testDatabase: () =>
    request<TestDatabaseResult>("/api/setup/test-database", { method: "POST" }, {
      allowAuthRedirect: false,
      allowStepUp: false,
    }),

  testEmail: (smtp: SmtpSettingsInput, to: string) =>
    request<SetupTestEmailResult>(
      "/api/setup/test-email",
      { method: "POST", body: JSON.stringify({ smtp, to }) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),

  complete: (payload: CompleteSetupRequest) =>
    request<CompleteSetupResponse>(
      "/api/setup/complete",
      { method: "POST", body: JSON.stringify(payload) },
      { allowAuthRedirect: false, allowStepUp: false },
    ),
};
