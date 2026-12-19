import { queryString, request } from "@/shared/api/http";
import type { RealtimeMapStatus } from "@/shared/api/types";

export const realtimeMapStreamUrl = "/api/observability/realtime-map/stream";

export function realtimeMapStreamUrlFor(gatewayId?: string): string {
  return gatewayId ? `${realtimeMapStreamUrl}${queryString({ gatewayId })}` : realtimeMapStreamUrl;
}

export const realtimeMapApi = {
  status: () => request<RealtimeMapStatus>("/api/observability/realtime-map/status"),
};
