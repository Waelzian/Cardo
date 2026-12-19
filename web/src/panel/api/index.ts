export * from "@/shared/api";
export { groupsApi, rolesApi, usersApi } from "./identity";
export { clientsApi, resourcesApi, scopesApi, signingKeysApi } from "./oidc";
export { alertChannelsApi, breakGlassApi, settingsApi } from "./settings";
export {
  workspacesApi,
  type AccessibleEnvironmentsResponse,
  type CreateEnvironmentPayload,
  type CreateProjectPayload,
  type EnvironmentMemberSummary,
  type EnvironmentRole,
  type EnvironmentSummary,
  type EnvironmentTier,
  type ProjectSummary,
  type UpdateEnvironmentPayload,
  type UpdateProjectPayload,
  type UpsertEnvironmentMemberPayload,
} from "./workspaces";
export { setupApi } from "./setup";
export { overviewApi } from "./overview";
export { serversApi, webSocketUrl } from "./servers";
export {
  nodeGrantsApi,
  type NodeGrantSummary,
  type UpsertNodeGrantPayload,
} from "./serversGrants";
export { serversHostApi } from "./serversHost";
export { serversContainersApi } from "./serversContainers";
export { commandTemplatesApi } from "./serversTemplates";
export { appsApi } from "./apps";
export { panelAuthApi } from "./panelAuth";
export { observabilityApi, observerLiveApi, securityAuditApi } from "./observability";
export type {
  AlertQueryParams,
  JaegerSpan,
  JaegerTrace,
  LiveLogEntry,
  LiveLogQueryParams,
  LiveLogSource,
  SecurityAuditQueryParams,
  TraceQueryParams,
} from "./observability";
export { realtimeMapApi, realtimeMapStreamUrl, realtimeMapStreamUrlFor } from "./realtime";
export { networkTrafficApi } from "./traffic";
export type { NetworkTrafficFlowsParams, NetworkTrafficQueryParams } from "./traffic";
export {
  deploymentsApi,
  gatewayGrantsApi,
  registryApi,
  type GatewayGrantSummary,
  type UpsertGatewayGrantPayload,
  instancesApi,
  applicationsApi,
  routesApi,
  clustersApi,
  consumersApi,
  consumerGroupsApi,
  globalPluginsApi,
  pluginMetadataApi,
  changesetsApi,
  releasesApi,
  driftApi,
  pluginCatalogApi,
  pluginPacksApi,
  pluginOverridesApi,
  pluginSigningKeysApi,
  pluginInstallationsApi,
  gatewayAgentsApi,
  streamProfileApi,
  unsafePluginsApi,
  nativeResourcesApi,
  resourcePatchesApi,
  gatewayResourcesApi,
  type PagedQuery,
  type DeploymentPayload,
  type DeploymentCreatePayload,
  type ApplicationPayload,
  type RoutePayload,
  type RouteConsumerBindingPayload,
  type ClusterPayload,
  type DestinationPayload,
  type CreateConsumerPayload,
  type UpdateConsumerPayload,
  type CredentialPayload,
  type ConsumerGroupPayload,
  type GlobalPluginsPayload,
} from "./gateway";

export {
  certificatesApi,
  certificateIssuersApi,
  certificateBindingsApi,
  listAllCertificates,
  listAllDeployments,
} from "./certificates";
export type { CertificateQuery, CertificateBindingQuery } from "./certificates";
export type {
  CertificatePayload,
  CertificateIssuerPayload,
} from "@/shared/api/types/certificates";
