export type PlatformHealthStatus = "healthy" | "degraded" | "unhealthy";

export interface PlatformHealthCheck {
  name: string;
  status: "healthy" | "degraded" | "unhealthy";
  code: string;
  message: string | null;
  remediation: string | null;
}

export interface PlatformHealthResponse {
  status: PlatformHealthStatus;
  totalDurationMs: number;
  checks: PlatformHealthCheck[];
}
