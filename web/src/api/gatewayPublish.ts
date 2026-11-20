import { request } from './http';
import type {
  GatewayChangesetResponse,
  GatewayPublishDetail,
  GatewayPublishListItem,
  GatewayPublishRequest,
  GatewayPublishResponse,
} from './types';

export const gatewayPublishApi = {
  changeset: () => request<GatewayChangesetResponse>('/api/gateway/changeset'),

  publish: (payload: GatewayPublishRequest) =>
    request<GatewayPublishResponse>('/api/gateway/publish', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),

  list: () => request<GatewayPublishListItem[]>('/api/gateway/publishes'),

  get: (id: string) => request<GatewayPublishDetail>(`/api/gateway/publishes/${id}`),

  rollback: (id: string, payload: GatewayPublishRequest) =>
    request<GatewayPublishResponse>(`/api/gateway/publishes/${id}/rollback`, {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
};
