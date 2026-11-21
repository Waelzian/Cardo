import { request } from "./http";
import type { OverviewResponse } from "./types";

export const overviewApi = {
  get: () => request<OverviewResponse>("/api/control/overview"),
};
