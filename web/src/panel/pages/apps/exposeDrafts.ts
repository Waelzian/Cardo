import { applicationsApi, clustersApi, routesApi } from "@/panel/api";
import type { AppDeploymentPortSummary } from "@/shared/api/types";
import { buildClusterPayload, initialUpstreamForm } from "../gateway/upstreams/form/upstreamFormModel";
import { exposeResourceName, type ExposeProtection } from "./exposeModel";

export type ExposeDraftInput = {
  deploymentId: string;
  applicationName: string;
  packageName: string;
  nodeName: string;
  protection: ExposeProtection;
  resourceId: string | null;
  consumerGroupId: string;
  upstreamHost: string;
  port: AppDeploymentPortSummary;
  host: string;
  path: string;
  upstreamDescription: string;
};

/** 创建或复用应用，再写入上游草稿与路由草稿；草稿需到发布中心发布后才生效。 */
export async function createExposeDrafts(input: ExposeDraftInput) {
  const existing = await applicationsApi.list(input.deploymentId, {
    search: input.applicationName,
    pageSize: 100,
  });
  let application = existing.items.find((item) => item.name === input.applicationName) ?? null;

  if (!application) {
    application = await applicationsApi.create(input.deploymentId, {
      name: input.applicationName,
      description: `${input.packageName} @ ${input.nodeName}`,
      resourceIdentifier: input.resourceId,
      enabled: true,
    });
  } else if (input.resourceId && application.resourceIdentifier !== input.resourceId) {
    application = await applicationsApi.update(application.id, {
      name: application.name,
      description: application.description,
      resourceIdentifier: input.resourceId,
      enabled: application.enabled,
      version: application.version ?? "",
    });
  }

  const cluster = await clustersApi.create(input.deploymentId, buildClusterPayload({
    ...initialUpstreamForm(null),
    name: exposeResourceName("app", input.applicationName, input.port),
    description: input.upstreamDescription,
    scheme: "http",
  }));
  await clustersApi.createDestination(cluster.id, {
    host: input.upstreamHost,
    port: input.port.hostPort,
    weight: 1,
    enabled: true,
  });
  await routesApi.create(input.deploymentId, {
    kind: "http",
    applicationId: application.id,
    name: exposeResourceName("route", input.applicationName, input.port),
    description: null,
    hosts: input.host.trim() ? [input.host.trim().toLowerCase()] : [],
    paths: [{ value: input.path.trim() || "/", type: "prefix" }],
    vars: [],
    remoteAddrs: [],
    methods: [],
    methodScopes: null,
    priority: 0,
    enableWebsocket: false,
    protection: input.protection,
    upstreamClusterId: cluster.id,
    trafficSplit: null,
    consumerBinding: input.protection === "api_key"
      ? { mode: "group", consumerIds: null, consumerGroupId: input.consumerGroupId }
      : null,
    serverAddr: null,
    serverPort: null,
    remoteAddr: null,
    sni: null,
    snis: [],
    tlsPassthrough: false,
    plugins: {},
    enabled: true,
  });
}
