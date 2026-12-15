import { gatewayNavigationZh } from "./navigation.zh";
import { gatewayRegistryZh } from "./registry.zh";
import { gatewayInstancesZh } from "./instances.zh";
import { gatewayCapabilitiesZh } from "./capabilities.zh";
import { gatewayEnvironmentsZh } from "./environments.zh";
import { gatewayApplicationsZh } from "./applications.zh";
import { gatewayRoutesZh } from "./routes.zh";
import { gatewayUpstreamsZh } from "./upstreams.zh";
import { gatewayReleasesZh } from "./releases.zh";
import { gatewayDriftZh } from "./drift.zh";
import { gatewayPluginsZh } from "./plugins.zh";
import { gatewayCertificatesZh } from "./certificates.zh";
import { gatewayConsumersZh } from "./consumers.zh";
import { gatewayPluginPacksZh } from "./pluginPacks.zh";
import { gatewayNativeResourcesZh } from "./nativeResources.zh";
import { gatewayResourcesZh } from "./resources.zh";
import { gatewayNavigationEn } from "./navigation.en";
import { gatewayRegistryEn } from "./registry.en";
import { gatewayInstancesEn } from "./instances.en";
import { gatewayCapabilitiesEn } from "./capabilities.en";
import { gatewayEnvironmentsEn } from "./environments.en";
import { gatewayApplicationsEn } from "./applications.en";
import { gatewayRoutesEn } from "./routes.en";
import { gatewayUpstreamsEn } from "./upstreams.en";
import { gatewayReleasesEn } from "./releases.en";
import { gatewayDriftEn } from "./drift.en";
import { gatewayPluginsEn } from "./plugins.en";
import { gatewayCertificatesEn } from "./certificates.en";
import { gatewayConsumersEn } from "./consumers.en";
import { gatewayPluginPacksEn } from "./pluginPacks.en";
import { gatewayNativeResourcesEn } from "./nativeResources.en";
import { gatewayResourcesEn } from "./resources.en";

export const gatewayZh = {
  ...gatewayNavigationZh,
  ...gatewayRegistryZh,
  ...gatewayInstancesZh,
  ...gatewayCapabilitiesZh,
  ...gatewayEnvironmentsZh,
  ...gatewayApplicationsZh,
  ...gatewayRoutesZh,
  ...gatewayUpstreamsZh,
  ...gatewayReleasesZh,
  ...gatewayDriftZh,
  ...gatewayPluginsZh,
  ...gatewayCertificatesZh,
  ...gatewayConsumersZh,
  ...gatewayPluginPacksZh,
  ...gatewayNativeResourcesZh,
  ...gatewayResourcesZh,
} as const;

export const gatewayEn: Record<keyof typeof gatewayZh, string> = {
  ...gatewayNavigationEn,
  ...gatewayRegistryEn,
  ...gatewayInstancesEn,
  ...gatewayCapabilitiesEn,
  ...gatewayEnvironmentsEn,
  ...gatewayApplicationsEn,
  ...gatewayRoutesEn,
  ...gatewayUpstreamsEn,
  ...gatewayReleasesEn,
  ...gatewayDriftEn,
  ...gatewayPluginsEn,
  ...gatewayCertificatesEn,
  ...gatewayConsumersEn,
  ...gatewayPluginPacksEn,
  ...gatewayNativeResourcesEn,
  ...gatewayResourcesEn,
};
