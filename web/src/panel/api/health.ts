import { request } from "@/shared/api/http";
import type { PlatformHealthResponse } from "@/shared/api/types";

export const healthApi = {
  ready: () =>
    request<PlatformHealthResponse>("/health/ready", {}, {
      allowAuthRedirect: false,
      allowStepUp: false,
    }),
};
