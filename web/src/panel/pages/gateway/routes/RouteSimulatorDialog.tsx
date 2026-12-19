import { useQuery } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { routesApi } from "@/panel/api";
import type { GatewayRoute } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { simulateRouteMatch } from "./routeSimulator";

export function RouteSimulatorDialog({
  deploymentId,
  routes,
  onOpenRoute,
  onClose,
}: {
  deploymentId?: string;
  routes: GatewayRoute[];
  onOpenRoute: (routeId: string) => void;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const labels = useGatewayLabels();
  const [method, setMethod] = useState("GET");
  const [host, setHost] = useState("api.example.com");
  const [path, setPath] = useState("/");

  const allRoutes = useQuery({
    queryKey: ["gateway-routes", "simulator", deploymentId],
    queryFn: () => routesApi.list(deploymentId!, { page: 1, pageSize: 200 }),
    enabled: Boolean(deploymentId),
    staleTime: 15_000,
  });

  const candidateRoutes = allRoutes.data?.items ?? routes;
  const result = useMemo(
    () => simulateRouteMatch(candidateRoutes, { method, host, path }),
    [candidateRoutes, method, host, path],
  );

  return (
    <Modal
      title={t("gateway.routes.sim.title")}
      description={t("gateway.routes.sim.description")}
      wide
      onClose={onClose}
      footer={<Button variant="primary" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-stack">
        <div className="f-form-grid">
          <FormField id="sim-method" label={t("gateway.routes.sim.method")}>
            <Select id="sim-method" value={method} onChange={(e) => setMethod(e.target.value)}>
              {["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"].map((m) => (
                <option key={m} value={m}>{m}</option>
              ))}
            </Select>
          </FormField>
          <FormField id="sim-host" label={t("gateway.routes.sim.host")}>
            <Input id="sim-host" value={host} onChange={(e) => setHost(e.target.value)} placeholder="api.example.com" />
          </FormField>
          <FormField id="sim-path" label={t("gateway.routes.sim.path")} className="f-span-2">
            <Input id="sim-path" value={path} onChange={(e) => setPath(e.target.value)} placeholder="/v1/orders" />
          </FormField>
        </div>

        <p className="f-field__hint">{t("gateway.routes.sim.checked", { count: result.checkedCount })}</p>

        {result.matched ? (
          <div className="routes-pipeline-stage">
            <div className="f-row" style={{ justifyContent: "space-between", alignItems: "center" }}>
              <StatusBadge tone="success">{t("gateway.routes.sim.matched")} · P{result.matched.route.priority}</StatusBadge>
              <Button size="small" variant="secondary" onClick={() => { onOpenRoute(result.matched!.route.id); onClose(); }}>
                {t("gateway.routes.sim.openDetail")}
              </Button>
            </div>
            <p><strong>{result.matched.route.name}</strong> ({result.matched.route.applicationName})</p>
            <p className="mono">
              Host: {result.matched.matchedHost} · Path: {result.matched.matchedPath} ·{" "}
              {labels.protection(result.matched.route.protection)} → {result.matched.route.upstreamClusterName}
            </p>
          </div>
        ) : (
          <p className="f-field__hint">{t("gateway.routes.sim.noMatch")}</p>
        )}

        {result.shadowed.length > 0 ? (
          <div>
            <p className="f-field__hint">{t("gateway.routes.sim.shadowed")}</p>
            <ul className="workspace-list">
              {result.shadowed.map((item) => (
                <li key={item.route.id}>
                  <span>{item.route.name} <small className="mono">P{item.route.priority} · {item.matchedPath}</small></span>
                  <Button size="small" variant="quiet" onClick={() => { onOpenRoute(item.route.id); onClose(); }}>
                    {t("gateway.routes.sim.openDetail")}
                  </Button>
                </li>
              ))}
            </ul>
          </div>
        ) : null}
      </div>
    </Modal>
  );
}
