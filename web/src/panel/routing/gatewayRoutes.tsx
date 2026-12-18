import { Route } from "react-router-dom";
import { CertificatesPage } from "@/panel/pages/certificates/CertificatesPage";
import { ApplicationsPage } from "@/panel/pages/gateway/applications/ApplicationsPage";
import { CertificateBindingsPage } from "@/panel/pages/gateway/certificate-bindings/CertificateBindingsPage";
import { ConsumersPage } from "@/panel/pages/gateway/consumers/ConsumersPage";
import { DriftPage } from "@/panel/pages/gateway/drift/DriftPage";
import { GlobalPluginsPage } from "@/panel/pages/gateway/global-plugins/GlobalPluginsPage";
import { NativeResourcesPage } from "@/panel/pages/gateway/native-resources/NativeResourcesPage";
import { PluginPacksPage } from "@/panel/pages/gateway/plugin-packs/PluginPacksPage";
import { RegistryPage } from "@/panel/pages/gateway/registry/RegistryPage";
import { ReleasesPage } from "@/panel/pages/gateway/releases/ReleasesPage";
import { RoutesPage } from "@/panel/pages/gateway/routes/RoutesPage";
import { UpstreamsPage } from "@/panel/pages/gateway/upstreams/UpstreamsPage";
import { Guard } from "./RouteGuards";

export const gatewayRoutes = (
  <>
    <Route
      path="/gateway/registry"
      element={
        <Guard permission="gateway.read">
          <RegistryPage />
        </Guard>
      }
    />
    <Route
      path="/gateway/applications"
      element={
        <Guard permission="gateway.read">
          <ApplicationsPage />
        </Guard>
      }
    />
    <Route
      path="/gateway/routes"
      element={
        <Guard permission="gateway.read">
          <RoutesPage />
        </Guard>
      }
    />
    <Route
      path="/gateway/upstreams"
      element={
        <Guard permission="gateway.read">
          <UpstreamsPage />
        </Guard>
      }
    />
    <Route
      path="/certificates"
      element={
        <Guard permission="certificates.read">
          <CertificatesPage />
        </Guard>
      }
    />
    <Route
      path="/certificates/bindings"
      element={
        <Guard permission="certificates.read">
          <Guard permission="gateway.read">
            <CertificateBindingsPage />
          </Guard>
        </Guard>
      }
    />
    <Route
      path="/gateway/consumers"
      element={
        <Guard permission="gateway.read">
          <ConsumersPage />
        </Guard>
      }
    />
    <Route
      path="/gateway/global-plugins"
      element={
        <Guard permission="gateway.read">
          <GlobalPluginsPage />
        </Guard>
      }
    />
    <Route
      path="/gateway/plugin-packs"
      element={
        <Guard permission="gateway.read">
          <PluginPacksPage />
        </Guard>
      }
    />
    <Route
      path="/gateway/native-resources"
      element={
        <Guard permission="gateway.read">
          <NativeResourcesPage />
        </Guard>
      }
    />
    <Route
      path="/gateway/releases"
      element={
        <Guard permission="gateway.read">
          <ReleasesPage />
        </Guard>
      }
    />
    <Route
      path="/gateway/drift"
      element={
        <Guard permission="gateway.read">
          <DriftPage />
        </Guard>
      }
    />
  </>
);
