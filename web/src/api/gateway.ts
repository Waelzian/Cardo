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
} from './types';

export const gatewayApi = {
  applications: {
    list: () => request<GatewayApplicationSummary[]>('/api/gateway/applications'),
    get: (id: string) => request<GatewayApplicationDetail>(`/api/gateway/applications/${id}`),
    create: (payload: GatewayApplicationRequest) =>
      request<GatewayApplicationDetail>('/api/gateway/applications', {
        method: 'POST',
        body: JSON.stringify(payload),
      }),
    update: (id: string, payload: GatewayApplicationRequest) =>
      request<GatewayApplicationDetail>(`/api/gateway/applications/${id}`, {
        method: 'PUT',
        body: JSON.stringify(payload),
      }),
    remove: (id: string) =>
      request<GatewayDeleteValue>(`/api/gateway/applications/${id}`, {
        method: 'DELETE',
      }),
  },

  routes: {
    create: (applicationId: string, payload: GatewayRouteRequest) =>
      request<GatewayRoute>(
        `/api/gateway/applications/${applicationId}/routes`,
        { method: 'POST', body: JSON.stringify(payload) },
      ),
    update: (id: string, payload: GatewayRouteRequest) =>
      request<GatewayRoute>(`/api/gateway/routes/${id}`, {
        method: 'PUT',
        body: JSON.stringify(payload),
      }),
    remove: (id: string) =>
      request<GatewayDeleteValue>(`/api/gateway/routes/${id}`, {
        method: 'DELETE',
      }),
  },

  clusters: {
    list: () => request<GatewayClusterSummary[]>('/api/gateway/clusters'),
    get: (id: string) => request<GatewayClusterDetail>(`/api/gateway/clusters/${id}`),
    create: (payload: GatewayClusterRequest) =>
      request<GatewayClusterDetail>('/api/gateway/clusters', {
        method: 'POST',
        body: JSON.stringify(payload),
      }),
    update: (id: string, payload: GatewayClusterRequest) =>
      request<GatewayClusterDetail>(`/api/gateway/clusters/${id}`, {
        method: 'PUT',
        body: JSON.stringify(payload),
      }),
    remove: (id: string) =>
      request<GatewayDeleteValue>(`/api/gateway/clusters/${id}`, {
        method: 'DELETE',
      }),
    createDestination: (clusterId: string, payload: GatewayDestinationRequest) =>
      request<GatewayDestination>(
        `/api/gateway/clusters/${clusterId}/destinations`,
        { method: 'POST', body: JSON.stringify(payload) },
      ),
    updateDestination: (id: string, payload: GatewayDestinationRequest) =>
      request<GatewayDestination>(`/api/gateway/destinations/${id}`, {
        method: 'PUT',
        body: JSON.stringify(payload),
      }),
    removeDestination: (id: string) =>
      request<GatewayDeleteValue>(`/api/gateway/destinations/${id}`, {
        method: 'DELETE',
      }),
  },

  config: {
    status: () => request<GatewayConfigStatus>('/api/gateway/config/status'),
    apply: () => request<GatewayApply>('/api/gateway/config/apply', { method: 'POST' }),
  },
};
