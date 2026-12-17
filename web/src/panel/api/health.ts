import type { PlatformHealthResponse } from "@/shared/api/types";

/** 就绪检查在 unhealthy 时返回 HTTP 503；仍需读取响应体展示具体失败项。 */
export const healthApi = {
  ready: async (): Promise<PlatformHealthResponse> => {
    const response = await fetch("/health/ready", {
      credentials: "same-origin",
      headers: { Accept: "application/json" },
    });
    if (response.status === 503) {
      const body = (await response.json()) as PlatformHealthResponse;
      if (body && Array.isArray(body.checks)) {
        return body;
      }
    }
    if (!response.ok) {
      throw new Error(`health_ready_${response.status}`);
    }
    return (await response.json()) as PlatformHealthResponse;
  },
};
