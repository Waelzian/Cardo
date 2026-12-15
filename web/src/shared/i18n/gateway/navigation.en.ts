import type { gatewayNavigationZh } from "./navigation.zh";

export const gatewayNavigationEn: Record<keyof typeof gatewayNavigationZh, string> = {
  "nav.gateway": "Gateway",
  "gateway.draft.saved": "Draft saved",
  "gateway.draft.goPublish": "Go to publish →",
  "nav.gatewayApplications": "Applications",
  "nav.gatewayRoutes": "Access rules",
  "nav.gatewayUpstreams": "Upstreams",
  "nav.gatewayConsumers": "Callers",
  "nav.gatewayGlobalPlugins": "Global plugins",
  "nav.gatewayReleases": "Releases",
  "nav.gatewayDrift": "Configuration drift",
  "gateway.scope": "Gateway scope",
  "gateway.deployment": "Gateway instance",
  "gateway.noDeployment": "No gateway instance",
  "gateway.noDeploymentHint": "Create a gateway instance before adding applications, access rules, or upstreams.",
  "nav.gatewayRegistry": "Gateway registry",
  "nav.gatewayPluginPacks": "Plugin packs",
  "nav.gatewayNativeResources": "Native resources",
};
