import type { MarkStatus } from "@/shared/components/ui/StatusMark";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";

const health: Record<string, { status: MarkStatus; key: MessageKey }> = {
  healthy: { status: "active", key: "gateway.environments.health.healthy" },
  unknown: { status: "pending", key: "gateway.environments.health.unknown" },
  unreachable: { status: "disabled", key: "gateway.environments.health.unreachable" },
  unauthorized: { status: "disabled", key: "gateway.environments.health.unauthorized" },
};

const release: Record<string, { status: MarkStatus; key: MessageKey }> = {
  converged: { status: "active", key: "gateway.releases.status.converged" },
  queued: { status: "pending", key: "gateway.releases.status.queued" },
  applying: { status: "pending", key: "gateway.releases.status.applying" },
  rolled_back: { status: "disabled", key: "gateway.releases.status.rolled_back" },
  blocked: { status: "disabled", key: "gateway.releases.status.blocked" },
  inconsistent: { status: "disabled", key: "gateway.releases.status.inconsistent" },
};

const drift: Record<string, { status: MarkStatus; key: MessageKey }> = {
  open: { status: "pending", key: "gateway.drift.status.open" },
  resolved: { status: "active", key: "gateway.drift.status.resolved" },
};

const run: Record<string, { status: MarkStatus; key: MessageKey }> = {
  running: { status: "pending", key: "gateway.drift.runs.status.running" },
  converged: { status: "active", key: "gateway.drift.runs.status.converged" },
  failed: { status: "disabled", key: "gateway.drift.runs.status.failed" },
  inconsistent: { status: "disabled", key: "gateway.drift.runs.status.inconsistent" },
};

const routeKindKeys: Record<string, MessageKey> = {
  http: "gateway.routes.kind.http",
  stream: "gateway.routes.kind.stream",
};

const protectionKeys: Record<string, MessageKey> = {
  bearer: "gateway.routes.form.bearer",
  anonymous: "gateway.routes.form.anonymous",
  api_key: "gateway.routes.form.apiKey",
  native: "gateway.routes.form.native",
};

const certificateUsageKeys: Record<string, MessageKey> = {
  server: "gateway.certificates.usage.server",
  client: "gateway.certificates.usage.client",
};

const certificateSourceKeys: Record<string, MessageKey> = {
  manual: "gateway.certificates.source.manual",
  acme: "gateway.certificates.source.acme",
};

const lbTypeKeys: Record<string, MessageKey> = {
  roundrobin: "gateway.upstreams.lb.roundrobin",
  least_conn: "gateway.upstreams.lb.least_conn",
  chash: "gateway.upstreams.lb.chash",
  ewma: "gateway.upstreams.lb.ewma",
};

const passHostKeys: Record<string, MessageKey> = {
  node: "gateway.upstreams.form.node",
  pass: "gateway.upstreams.form.pass",
  rewrite: "gateway.upstreams.form.rewrite",
};

export function useGatewayLabels() {
  const { t } = useI18n();

  return {
    health: (value: string) => {
      const item = health[value] ?? health.unknown;
      return { status: item.status, label: t(item.key) };
    },
    release: (value: string | null | undefined) => {
      if (!value) {
        return { status: "pending" as MarkStatus, label: t("gateway.environments.noRelease") };
      }

      const item = release[value] ?? release.queued;
      return { status: item.status, label: t(item.key) };
    },
    drift: (value: string) => {
      const item = drift[value] ?? drift.open;
      return { status: item.status, label: t(item.key) };
    },
    run: (value: string) => {
      const item = run[value] ?? run.running;
      return { status: item.status, label: t(item.key) };
    },
    change: (value: string) => {
      const action =
        value === "added" ? "create" : value === "removed" ? "delete" : "update";
      return t(`gateway.releases.action.${action}` as MessageKey);
    },
    itemType: (value: string) => {
      const key = `gateway.drift.item.${value}` as MessageKey;
      return t(key in gatewayKeys ? key : "gateway.drift.item.modified");
    },
    streamSupport: (value: boolean | null | undefined) =>
      value === true
        ? t("gateway.environments.stream.supported")
        : value === false
          ? t("gateway.environments.stream.unsupported")
          : t("gateway.environments.stream.unknown"),
    routeKind: (value: string) => {
      const key = routeKindKeys[value];
      return key ? t(key) : value;
    },
    protection: (value: string) => {
      const key = protectionKeys[value];
      return key ? t(key) : value;
    },
    certificateUsage: (value: string) => {
      const key = certificateUsageKeys[value];
      return key ? t(key) : value;
    },
    certificateSource: (value: string) => {
      const key = certificateSourceKeys[value];
      return key ? t(key) : value;
    },
    lbType: (value: string) => {
      const key = lbTypeKeys[value];
      return key ? t(key) : value;
    },
    passHost: (value: string) => {
      const key = passHostKeys[value];
      return key ? t(key) : value;
    },
  };
}

const gatewayKeys: Record<string, true> = {
  "gateway.releases.action.create": true,
  "gateway.releases.action.update": true,
  "gateway.releases.action.delete": true,
  "gateway.releases.action.verify": true,
  "gateway.drift.item.missing": true,
  "gateway.drift.item.modified": true,
  "gateway.drift.item.orphan": true,
};

export function shortHash(value: string | null | undefined, keep = 8): string {
  if (!value) {
    return "—";
  }

  return value.length <= keep * 2 ? value : `${value.slice(0, keep)}…`;
}
