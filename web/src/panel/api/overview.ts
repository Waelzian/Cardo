import { request } from "@/shared/api/http";
import type { OverviewResponse } from "@/shared/api/types";

export const overviewApi = {
  get: () => request<OverviewResponse>("/api/control/overview"),
};
