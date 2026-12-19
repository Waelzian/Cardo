import { Navigate, Route } from "react-router-dom";
import { AppDeployWizardPage } from "@/panel/pages/apps/AppDeployWizardPage";
import { AppDeploymentDetailPage } from "@/panel/pages/apps/AppDeploymentDetailPage";
import { AppDeploymentsPage } from "@/panel/pages/apps/AppDeploymentsPage";
import { AppPackageDetailPage } from "@/panel/pages/apps/AppPackageDetailPage";
import { AppStorePage } from "@/panel/pages/apps/AppStorePage";
import { Guard } from "./RouteGuards";

export const appRoutes = (
  <>
    <Route path="/apps" element={<Navigate to="/apps/deployments" replace />} />
    <Route
      path="/apps/deployments"
      element={
        <Guard permission="apps.read">
          <AppDeploymentsPage />
        </Guard>
      }
    />
    <Route
      path="/apps/deployments/:id"
      element={
        <Guard permission="apps.read">
          <AppDeploymentDetailPage />
        </Guard>
      }
    />
    <Route
      path="/apps/store"
      element={
        <Guard permission="apps.read">
          <AppStorePage />
        </Guard>
      }
    />
    <Route
      path="/apps/packages/:id"
      element={
        <Guard permission="apps.read">
          <AppPackageDetailPage />
        </Guard>
      }
    />
    <Route
      path="/apps/packages/:id/deploy"
      element={
        <Guard permission="apps.deploy">
          <AppDeployWizardPage />
        </Guard>
      }
    />
  </>
);
