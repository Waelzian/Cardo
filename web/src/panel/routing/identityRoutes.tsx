import { Route } from "react-router-dom";
import { SecurityAuditPage } from "@/panel/pages/audit/SecurityAuditPage";
import { ObservabilityPage } from "@/panel/pages/gateway/observability/ObservabilityPage";
import { ClientsPage } from "@/panel/pages/identity/clients/ClientsPage";
import { GroupsPage } from "@/panel/pages/identity/groups/GroupsPage";
import { SigningKeysPage } from "@/panel/pages/identity/keys/SigningKeysPage";
import { ResourcesPage } from "@/panel/pages/identity/resources/ResourcesPage";
import { RolesPage } from "@/panel/pages/identity/roles/RolesPage";
import { ScopesPage } from "@/panel/pages/identity/scopes/ScopesPage";
import { SettingsPage } from "@/panel/pages/identity/settings/SettingsPage";
import { UsersPage } from "@/panel/pages/identity/users/UsersPage";
import { EnvironmentsPage } from "@/panel/pages/environments/EnvironmentsPage";
import { PlatformSettingsPage } from "@/panel/pages/settings/PlatformSettingsPage";
import { Guard } from "./RouteGuards";

export const identityRoutes = (
  <>
    <Route
      path="/identity/users"
      element={
        <Guard permission="users.read">
          <UsersPage />
        </Guard>
      }
    />
    <Route
      path="/identity/groups"
      element={
        <Guard permission="groups.read">
          <GroupsPage />
        </Guard>
      }
    />
    <Route
      path="/identity/roles"
      element={
        <Guard permission="roles.read">
          <RolesPage />
        </Guard>
      }
    />
    <Route
      path="/identity/clients"
      element={
        <Guard permission="clients.read">
          <ClientsPage />
        </Guard>
      }
    />
    <Route
      path="/identity/resources"
      element={
        <Guard permission="resources.read">
          <ResourcesPage />
        </Guard>
      }
    />
    <Route
      path="/identity/scopes"
      element={
        <Guard permission="resources.read">
          <ScopesPage />
        </Guard>
      }
    />
    <Route
      path="/identity/signing-keys"
      element={
        <Guard permission="signing_keys.read">
          <SigningKeysPage />
        </Guard>
      }
    />
    <Route
      path="/identity/settings"
      element={
        <Guard permission="platform.settings.read">
          <SettingsPage />
        </Guard>
      }
    />
    <Route
      path="/audit"
      element={
        <Guard permission="audit.read">
          <SecurityAuditPage />
        </Guard>
      }
    />
    <Route
      path="/audit/observability"
      element={
        <Guard permission="platform.read">
          <ObservabilityPage />
        </Guard>
      }
    />
    <Route
      path="/environments"
      element={<EnvironmentsPage />}
    />
    <Route
      path="/settings"
      element={
        <Guard permission="platform.settings.read">
          <PlatformSettingsPage />
        </Guard>
      }
    />
  </>
);
