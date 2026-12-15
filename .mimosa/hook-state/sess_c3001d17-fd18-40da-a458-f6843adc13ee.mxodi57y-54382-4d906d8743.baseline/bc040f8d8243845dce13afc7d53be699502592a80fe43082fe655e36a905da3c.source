import { request } from "@/shared/api/http";
import type { RealtimeMapStatus } from "@/shared/api/types";

export const realtimeMapStreamUrl = "/api/observability/realtime-map/stream";

export const realtimeMapApi = {
  status: () => request<RealtimeMapStatus>("/api/observability/realtime-map/status"),
};
