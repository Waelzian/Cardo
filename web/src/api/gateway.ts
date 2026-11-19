import { request } from './http';
import type {
  GatewayApplicationDetail,
  GatewayApplicationRequest,
  GatewayApplicationSummary,
  GatewayApply,
  GatewayClusterDetail,
  GatewayClusterRequest,
  GatewayClusterSummary,
  GatewayConfigStatus,
  GatewayDeleteValue,
  GatewayDestination,
  GatewayDestinationRequest,
  GatewayRoute,
  GatewayRouteRequest,
  GatewaySaveResponse,
} from './types';

export const gatewayApi = {
  applications: {
    list: () => request<GatewayApplicationSummary[]>('/api/gateway/applications'),
    get: (id: string) => request<GatewayApplicationDetail>(`/api/gateway/applications/${id}`),
    create: (payload: GatewayApplicationRequest) =>
      request<GatewaySaveResponse<GatewayApplicationDetail>>('/api/gateway/applications', {
        method: 'POST',
        body: JSON.stringify(payload),
      }),
    update: (id: string, payload: GatewayApplicationRequest) =>
      request<GatewaySaveResponse<GatewayApplicationDetail>>(`/api/gateway/applications/${id}`, {
        method: 'PUT',
        body: JSON.stringify(payload),
      }),
    remove: (id: string) =>
      request<GatewaySaveResponse<GatewayDeleteValue>>(`/api/gateway/applications/${id}`, {
        method: 'DELETE',
      }),
  },

  routes: {
    create: (applicationId: string, payload: GatewayRouteRequest) =>
      request<GatewaySaveResponse<GatewayRoute>>(
        `/api/gateway/applications/${applicationId}/routes`,
        { method: 'POST', body: JSON.stringify(payload) },
      ),
    update: (id: string, payload: GatewayRouteRequest) =>
      request<GatewaySaveResponse<GatewayRoute>>(`/api/gateway/routes/${id}`, {
        method: 'PUT',
        body: JSON.stringify(payload),
      }),
    remove: (id: string) =>
      request<GatewaySaveResponse<GatewayDeleteValue>>(`/api/gateway/routes/${id}`, {
        method: 'DELETE',
      }),
  },

  clusters: {
    list: () => request<GatewayClusterSummary[]>('/api/gateway/clusters'),
    get: (id: string) => request<GatewayClusterDetail>(`/api/gateway/clusters/${id}`),
    create: (payload: GatewayClusterRequest) =>
      request<GatewaySaveResponse<GatewayClusterDetail>>('/api/gateway/clusters', {
        method: 'POST',
        body: JSON.stringify(payload),
      }),
    update: (id: string, payload: GatewayClusterRequest) =>
      request<GatewaySaveResponse<GatewayClusterDetail>>(`/api/gateway/clusters/${id}`, {
        method: 'PUT',
        body: JSON.stringify(payload),
      }),
    remove: (id: string) =>
      request<GatewaySaveResponse<GatewayDeleteValue>>(`/api/gateway/clusters/${id}`, {
        method: 'DELETE',
      }),
    createDestination: (clusterId: string, payload: GatewayDestinationRequest) =>
      request<GatewaySaveResponse<GatewayDestination>>(
        `/api/gateway/clusters/${clusterId}/destinations`,
        { method: 'POST', body: JSON.stringify(payload) },
      ),
    updateDestination: (id: string, payload: GatewayDestinationRequest) =>
      request<GatewaySaveResponse<GatewayDestination>>(`/api/gateway/destinations/${id}`, {
        method: 'PUT',
        body: JSON.stringify(payload),
      }),
    removeDestination: (id: string) =>
      request<GatewaySaveResponse<GatewayDeleteValue>>(`/api/gateway/destinations/${id}`, {
        method: 'DELETE',
      }),
  },

  config: {
    status: () => request<GatewayConfigStatus>('/api/gateway/config/status'),
    apply: () => request<GatewayApply>('/api/gateway/config/apply', { method: 'POST' }),
  },
};
