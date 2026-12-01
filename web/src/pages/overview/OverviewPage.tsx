import { useQuery } from "@tanstack/react-query";
import { ArrowUpRight } from "lucide-react";
import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { overviewApi, settingsApi } from "@/api";
import { WorkspaceHeading, WorkspaceSection } from "@/components/layout/FocusWorkspace";
import { Button } from "@/components/ui/Button";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime, formatUptime, shortDatabaseVersion } from "@/lib/format";
import { hasPermission } from "@/lib/permissions";
import "./OverviewPage.css";

export function OverviewPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const canSettings = hasPermission(user, "platform.settings.read");
  const canUsers = hasPermission(user, "users.read");
  const canClients = hasPermission(user, "clients.read");
  const canGateway = hasPermission(user, "gateway.read");

  const overview = useQuery({
    queryKey: ["overview"],
    queryFn: overviewApi.get,
    staleTime: 30_000,
  });

  const info = useQuery({
    queryKey: ["platform-info"],
    queryFn: settingsApi.info,
    staleTime: 30_000,
  });

  const identity = overview.data?.identity;
  const gateway = overview.data?.gateway;
  const total = identity?.users ?? 0;
  const active = identity?.activeUsers ?? 0;
  const activeRatio = total === 0 ? "—" : `${Math.round((active / total) * 100)}%`;

  return (
    <div className="overview-workspace">
      <WorkspaceHeading
        title={t("overview.title")}
        description={t("overview.subtitle")}
        actions={canUsers ? (
          <Link className="f-button f-button--quiet f-button--small" to="/identity/users">
            {t("overview.openUsers")}<ArrowUpRight size={16} aria-hidden="true" />
          </Link>
        ) : null}
      />

      {overview.isError && !overview.data ? (
        <div className="f-load-error" role="alert">
          <h2>{t("common.loadFailed")}</h2>
          <p>{t("overview.subtitle")}</p>
          <Button size="small" onClick={() => { void overview.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : overview.isLoading || !overview.data ? (
        <OverviewSkeleton label={t("common.loading")} />
      ) : (
        <>
          <dl className="f-summary">
            <SummaryItem label={t("overview.users")} value={total} />
            <SummaryItem label={t("overview.activeUsers")} value={active} />
            <SummaryItem label={t("overview.groups")} value={identity?.groups ?? 0} />
            <SummaryItem label={t("overview.clients")} value={identity?.clients ?? 0} />
          </dl>

          <div className="overview-grid">
            <WorkspaceSection title={t("overview.identity")} description={t("overview.identityHint")}>
              <div className="overview-rows">
                <OverviewRow label={t("overview.users")} value={total} to={canUsers ? "/identity/users" : undefined} />
                <OverviewRow label={t("overview.activeUsers")} value={active} suffix={activeRatio} />
                <OverviewRow
                  label={t("overview.groups")}
                  value={identity?.groups ?? 0}
                  to={hasPermission(user, "groups.read") ? "/identity/groups" : undefined}
                />
                <OverviewRow
                  label={t("overview.clients")}
                  value={identity?.clients ?? 0}
                  to={canClients ? "/identity/clients" : undefined}
                />
                <OverviewRow
                  label={t("overview.resources")}
                  value={identity?.resources ?? 0}
                  to={hasPermission(user, "resources.read") ? "/identity/resources" : undefined}
                />
              </div>
            </WorkspaceSection>

            {canGateway ? (
              <WorkspaceSection
                title={t("nav.gateway")}
                description={t("gateway.environments.subtitle")}
              >
                <div className="overview-rows">
                  <OverviewRow label={t("gateway.environments.summary.environments")} value={gateway?.environments ?? 0} />
                  <OverviewRow label={t("gateway.environments.summary.deployments")} value={gateway?.deployments ?? 0}
                    to="/gateway/environments" />
                  <OverviewRow label={t("gateway.environments.health.healthy")} value={gateway?.healthy ?? 0} />
                  <OverviewRow label={t("gateway.environments.health.unreachable")} value={gateway?.unreachable ?? 0} />
                  <OverviewRow label={t("gateway.drift.status.open")} value={gateway?.pendingDrift ?? 0} to="/gateway/drift" />
                  <OverviewRow label={t("gateway.certificates.status.expiring")} value={gateway?.certificatesExpiring ?? 0}
                    to="/gateway/certificates" />
                  <OverviewRow label={t("gateway.certificates.status.expired")} value={gateway?.certificatesExpired ?? 0}
                    to="/gateway/certificates" />
                </div>
              </WorkspaceSection>
            ) : null}

            <WorkspaceSection
              title={t("overview.platform")}
              description={overview.data?.product ?? "Cardo"}
            >
              <dl className="overview-meta">
                <MetaItem label={t("settings.version")} value={overview.data?.version ?? "—"} />
                <MetaItem label={t("settings.database")} value={shortDatabaseVersion(info.data?.databaseVersion)} />
                <MetaItem label={t("settings.userCount")} value={info.data?.userCount ?? total} />
                <MetaItem
                  label={t("settings.uptime")}
                  value={info.data ? formatUptime(info.data.uptimeSeconds, lang) : "—"}
                />
                <MetaItem
                  label={t("settings.publicBaseUrl")}
                  value={info.data?.publicBaseUrl ?? t("settings.publicBaseUrlMissing")}
                />
                <MetaItem
                  label={t("overview.serverTime")}
                  value={formatDateTime(overview.data?.serverTime ?? info.data?.serverTime, lang)}
                />
              </dl>
              {canSettings ? (
                <div className="overview-section-foot">
                  <Link className="f-button f-button--quiet f-button--small" to="/identity/settings">
                    {t("overview.openSettings")}<ArrowUpRight size={16} aria-hidden="true" />
                  </Link>
                </div>
              ) : null}
            </WorkspaceSection>

            <WorkspaceSection title={t("overview.quickLinks")}>
              <nav className="overview-links" aria-label={t("overview.quickLinks")}>
                {canGateway ? <QuickLink to="/gateway/environments" label={t("nav.gatewayEnvironments")} /> : null}
                {canGateway ? <QuickLink to="/gateway/releases" label={t("nav.gatewayReleases")} /> : null}
                {canUsers ? <QuickLink to="/identity/users" label={t("nav.users")} /> : null}
                {hasPermission(user, "groups.read") ? <QuickLink to="/identity/groups" label={t("nav.groups")} /> : null}
                {hasPermission(user, "roles.read") ? <QuickLink to="/identity/roles" label={t("nav.roles")} /> : null}
                {canClients ? <QuickLink to="/identity/clients" label={t("nav.clients")} /> : null}
                {hasPermission(user, "resources.read") ? (
                  <QuickLink to="/identity/resources" label={t("nav.resources")} />
                ) : null}
                {hasPermission(user, "signing_keys.read") ? (
                  <QuickLink to="/identity/signing-keys" label={t("nav.keys")} />
                ) : null}
                {canSettings ? <QuickLink to="/identity/settings" label={t("nav.settings")} /> : null}
              </nav>
            </WorkspaceSection>

            <WorkspaceSection title={t("nav.account")} description={user?.userName}>
              <nav className="overview-links" aria-label={t("nav.account")}>
                <QuickLink to="/account/profile" label={t("nav.accountProfile")} />
                <QuickLink to="/account/security" label={t("nav.accountSecurity")} />
                <QuickLink to="/account/sessions" label={t("nav.accountSessions")} />
                <QuickLink to="/account/authorizations" label={t("nav.accountAuthorizations")} />
              </nav>
            </WorkspaceSection>
          </div>
        </>
      )}
    </div>
  );
}

function SummaryItem({ label, value }: { label: string; value: ReactNode }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>{value}</dd>
    </div>
  );
}

/** Page-shaped loading state: summary strip plus three section stacks. */
function OverviewSkeleton({ label }: { label: string }) {
  return (
    <div className="f-skeleton" role="status">
      <span className="sr-only">{label}</span>
      <div aria-hidden="true">
        <div className="f-skel-summary">
          {Array.from({ length: 4 }, (_, cell) => (
            <div className="f-skel-summary__cell" key={cell}>
              <span className="f-skel-bar" />
              <span className="f-skel-bar f-skel-bar--soft" />
            </div>
          ))}
        </div>
        <div className="overview-grid">
          {Array.from({ length: 3 }, (_, section) => (
            <div className="overview-skel-section" key={section}>
              <span className="f-skel-bar overview-skel-section__title" />
              <div className="f-skel-list">
                {Array.from({ length: 4 }, (_, row) => (
                  <div className="f-skel-list__row" key={row}>
                    <span className="f-skel-bar" />
                    <span className="f-skel-bar f-skel-bar--soft" />
                  </div>
                ))}
              </div>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}

function OverviewRow({ label, value, suffix, to }: {
  label: string;
  value: number;
  suffix?: string;
  to?: string;
}) {
  const content = (
    <>
      <span>{label}</span>
      <b>{value}{suffix ? <em>{suffix}</em> : null}</b>
    </>
  );

  return to
    ? <Link className="overview-row" to={to}>{content}</Link>
    : <div className="overview-row">{content}</div>;
}

function MetaItem({ label, value }: { label: string; value: ReactNode }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>{value}</dd>
    </div>
  );
}

function QuickLink({ to, label }: { to: string; label: string }) {
  return (
    <Link className="overview-chip" to={to}>
      {label}<ArrowUpRight size={14} aria-hidden="true" />
    </Link>
  );
}
