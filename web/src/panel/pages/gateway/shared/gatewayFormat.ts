import type { MarkStatus } from "@/shared/components/ui/StatusMark";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";

const health: Record<string, { status: MarkStatus; key: MessageKey }> = {
  healthy: { status: "active", key: "gateway.environments.health.healthy" },
  unknown: { status: "pending", key: "gateway.environments.health.unknown" },
  unreachable: { status: "failed", key: "gateway.environments.health.unreachable" },
  unauthorized: { status: "failed", key: "gateway.environments.health.unauthorized" },
};

const release: Record<string, { status: MarkStatus; key: MessageKey }> = {
  converged: { status: "active", key: "gateway.releases.status.converged" },
  queued: { status: "pending", key: "gateway.releases.status.queued" },
  applying: { status: "pending", key: "gateway.releases.status.applying" },
  rolled_back: { status: "failed", key: "gateway.releases.status.rolled_back" },
  blocked: { status: "failed", key: "gateway.releases.status.blocked" },
  inconsistent: { status: "failed", key: "gateway.releases.status.inconsistent" },
  cancelled: { status: "disabled", key: "gateway.releases.status.cancelled" },
};

const releaseSourceKeys: Record<string, MessageKey> = {
  publish: "gateway.releases.source.publish",
  rollback: "gateway.releases.source.rollback",
  acme: "gateway.releases.source.acme",
  credential_sync: "gateway.releases.source.credential_sync",
};

const releaseScopeKeys: Record<string, MessageKey> = {
  full: "gateway.releases.scope.full",
  certificates: "gateway.releases.scope.certificates",
  credentials: "gateway.releases.scope.credentials",
};

const releasePhaseKeys: Record<string, MessageKey> = {
  precheck: "gateway.releases.phase.precheck",
  apply: "gateway.releases.phase.apply",
  verify: "gateway.releases.phase.verify",
  compensate: "gateway.releases.phase.compensate",
  finalize: "gateway.releases.phase.finalize",
};

const releaseActionKeys: Record<string, MessageKey> = {
  create: "gateway.releases.action.create",
  update: "gateway.releases.action.update",
  delete: "gateway.releases.action.delete",
  verify: "gateway.releases.action.verify",
  finalize: "gateway.releases.action.finalize",
};

const compensationKeys: Record<string, MessageKey> = {
  not_needed: "gateway.releases.compensation.notNeeded",
  succeeded: "gateway.releases.compensation.succeeded",
  failed: "gateway.releases.compensation.failed",
};

const changeKindKeys: Record<string, MessageKey> = {
  application: "gateway.releases.changeKind.application",
  certificateBinding: "gateway.releases.changeKind.certificateBinding",
  consumerGroup: "gateway.releases.changeKind.consumerGroup",
  consumer: "gateway.releases.changeKind.consumer",
  credential: "gateway.releases.changeKind.credential",
  upstream: "gateway.releases.changeKind.upstream",
  destination: "gateway.releases.changeKind.destination",
  route: "gateway.releases.changeKind.route",
  routeBinding: "gateway.releases.changeKind.routeBinding",
  globalPlugin: "gateway.releases.changeKind.globalPlugin",
  pluginMetadata: "gateway.releases.changeKind.pluginMetadata",
  nativeResource: "gateway.releases.changeKind.nativeResource",
  resourcePatch: "gateway.releases.changeKind.resourcePatch",
};

const drift: Record<string, { status: MarkStatus; key: MessageKey }> = {
  open: { status: "pending", key: "gateway.drift.status.open" },
  resolved: { status: "active", key: "gateway.drift.status.resolved" },
};

const run: Record<string, { status: MarkStatus; key: MessageKey }> = {
  running: { status: "pending", key: "gateway.drift.runs.status.running" },
  converged: { status: "active", key: "gateway.drift.runs.status.converged" },
  failed: { status: "failed", key: "gateway.drift.runs.status.failed" },
  inconsistent: { status: "failed", key: "gateway.drift.runs.status.inconsistent" },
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
    releaseSource: (value: string) => {
      const key = releaseSourceKeys[value];
      return key ? t(key) : value;
    },
    releaseScope: (value: string) => {
      const key = releaseScopeKeys[value];
      return key ? t(key) : value;
    },
    phase: (value: string) => {
      const key = releasePhaseKeys[value];
      return key ? t(key) : value;
    },
    stepAction: (value: string) => {
      const key = releaseActionKeys[value];
      return key ? t(key) : value;
    },
    compensation: (value: string | null) => {
      if (!value) {
        return "—";
      }

      const key = compensationKeys[value];
      return key ? t(key) : value;
    },
    changeKind: (value: string) => {
      const key = changeKindKeys[value];
      return key ? t(key) : value;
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
