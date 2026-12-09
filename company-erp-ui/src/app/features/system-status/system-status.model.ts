/** Mirrors the gateway's `GET /api/v1/system/status` response. */
export type HealthState = 'Healthy' | 'Degraded' | 'Unhealthy';

export interface ServiceStatus {
  readonly name: string;
  readonly status: HealthState;
  readonly durationMs: number;
}

export interface SystemStatus {
  readonly status: HealthState;
  readonly services: readonly ServiceStatus[];
}
