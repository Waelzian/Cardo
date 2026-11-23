import { useQuery } from "@tanstack/react-query";
import { ArrowUpRight } from "lucide-react";
import { Link } from "react-router-dom";
import { overviewApi, settingsApi } from "@/api";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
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
  const canGateway = hasPermission(user, "gateway.read");
  const total = identity?.users ?? 0;
  const active = identity?.activeUsers ?? 0;
  const activeRatio = total === 0 ? "—" : `${Math.round((active / total) * 100)}%`;

  return (
    <div className="page">
      <PageHeader
        title={t("overview.title")}
        subtitle={t("overview.subtitle")}
        actions={
          canUsers ? (
            <Link className="btn btn-small" to="/identity/users">
              {t("overview.openUsers")}
              <ArrowUpRight size={13} strokeWidth={1.5} aria-hidden="true" />
            </Link>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("overview.users"), value: total },
          { label: t("overview.activeUsers"), value: active },
          { label: t("overview.groups"), value: identity?.groups ?? 0 },
          { label: t("overview.clients"), value: identity?.clients ?? 0 },
        ]}
      />

      <div className="overview-grid">
        <section className="section" aria-labelledby="overview-identity">
          <header className="section-head">
            <div>
              <h2 id="overview-identity">{t("overview.identity")}</h2>
              <p>{t("overview.identityHint")}</p>
            </div>
          </header>
          <div className="overview-rows">
            <OverviewRow
              label={t("overview.users")}
              value={total}
              to={canUsers ? "/identity/users" : undefined}
            />
            <OverviewRow
              label={t("overview.activeUsers")}
              value={active}
              suffix={activeRatio}
            />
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
        </section>

        {canGateway ? (
          <section className="section" aria-labelledby="overview-gateway">
            <header className="section-head">
              <div>
                <h2 id="overview-gateway">{t("nav.gateway")}</h2>
                <p>{t("gateway.environments.subtitle")}</p>
              </div>
              <Link className="btn btn-small btn-quiet" to="/gateway/environments">
                {t("nav.gatewayEnvironments")}
              </Link>
            </header>
            <div className="overview-rows">
              <OverviewRow
                label={t("gateway.environments.summary.environments")}
                value={gateway?.environments ?? 0}
              />
              <OverviewRow
                label={t("gateway.environments.summary.deployments")}
                value={gateway?.deployments ?? 0}
                to="/gateway/environments"
              />
              <OverviewRow
                label={t("gateway.environments.health.healthy")}
                value={gateway?.healthy ?? 0}
              />
              <OverviewRow
                label={t("gateway.environments.health.unreachable")}
                value={gateway?.unreachable ?? 0}
              />
              <OverviewRow
                label={t("gateway.drift.status.open")}
                value={gateway?.pendingDrift ?? 0}
                to="/gateway/drift"
              />
              <OverviewRow
                label={t("gateway.certificates.status.expiring")}
                value={gateway?.certificatesExpiring ?? 0}
                to="/gateway/certificates"
              />
              <OverviewRow
                label={t("gateway.certificates.status.expired")}
                value={gateway?.certificatesExpired ?? 0}
                to="/gateway/certificates"
              />
            </div>
          </section>
        ) : null}

        <section className="section" aria-labelledby="overview-platform">
          <header className="section-head">
            <div>
              <h2 id="overview-platform">{t("overview.platform")}</h2>
              <p>{overview.data?.product ?? "Cardo"}</p>
            </div>
            {canSettings ? (
              <Link className="btn btn-small btn-quiet" to="/identity/settings">
                {t("overview.openSettings")}
              </Link>
            ) : null}
          </header>
          <div className="section-body">
            <dl className="meta-grid">
              <div>
                <dt>{t("settings.version")}</dt>
                <dd className="tnum">{overview.data?.version ?? "—"}</dd>
              </div>
              <div>
                <dt>{t("settings.database")}</dt>
                <dd className="tnum">{shortDatabaseVersion(info.data?.databaseVersion)}</dd>
              </div>
              <div>
                <dt>{t("settings.userCount")}</dt>
                <dd className="tnum">{info.data?.userCount ?? total}</dd>
              </div>
              <div>
                <dt>{t("settings.uptime")}</dt>
                <dd className="tnum">
                  {info.data ? formatUptime(info.data.uptimeSeconds, lang) : "—"}
                </dd>
              </div>
              <div>
                <dt>{t("settings.publicBaseUrl")}</dt>
                <dd>{info.data?.publicBaseUrl ?? t("settings.publicBaseUrlMissing")}</dd>
              </div>
              <div>
                <dt>{t("overview.serverTime")}</dt>
                <dd className="tnum">
                  {formatDateTime(overview.data?.serverTime ?? info.data?.serverTime, lang)}
                </dd>
              </div>
            </dl>
          </div>
        </section>

        <section className="section overview-quick" aria-labelledby="overview-links">
          <header className="section-head">
            <div>
              <h2 id="overview-links">{t("overview.quickLinks")}</h2>
            </div>
          </header>
          <div className="overview-links">
            {canGateway ? (
              <QuickLink to="/gateway/environments" label={t("nav.gatewayEnvironments")} />
            ) : null}
            {canGateway ? (
              <QuickLink to="/gateway/releases" label={t("nav.gatewayReleases")} />
            ) : null}
            {canUsers ? <QuickLink to="/identity/users" label={t("nav.users")} /> : null}
            {hasPermission(user, "groups.read") ? (
              <QuickLink to="/identity/groups" label={t("nav.groups")} />
            ) : null}
            {hasPermission(user, "roles.read") ? (
              <QuickLink to="/identity/roles" label={t("nav.roles")} />
            ) : null}
            {canClients ? <QuickLink to="/identity/clients" label={t("nav.clients")} /> : null}
            {hasPermission(user, "resources.read") ? (
              <QuickLink to="/identity/resources" label={t("nav.resources")} />
            ) : null}
            {hasPermission(user, "signing_keys.read") ? (
              <QuickLink to="/identity/signing-keys" label={t("nav.keys")} />
            ) : null}
            {canSettings ? (
              <QuickLink to="/identity/settings" label={t("nav.settings")} />
            ) : null}
          </div>
        </section>

        <section className="section overview-quick" aria-labelledby="overview-account">
          <header className="section-head">
            <div>
              <h2 id="overview-account">{t("nav.account")}</h2>
              <p>{user?.userName}</p>
            </div>
          </header>
          <div className="overview-links">
            <QuickLink to="/account/profile" label={t("nav.accountProfile")} />
            <QuickLink to="/account/security" label={t("nav.accountSecurity")} />
            <QuickLink to="/account/sessions" label={t("nav.accountSessions")} />
            <QuickLink to="/account/authorizations" label={t("nav.accountAuthorizations")} />
          </div>
        </section>
      </div>

      {overview.isError ? (
        <div className="notice notice--error" role="alert">
          {t("common.loadFailed")}
        </div>
      ) : null}
    </div>
  );
}

function OverviewRow({
  label,
  value,
  suffix,
  to,
}: {
  label: string;
  value: number;
  suffix?: string;
  to?: string;
}) {
  const content = (
    <>
      <span>{label}</span>
      <b className="tnum">
        {value}
        {suffix ? <em>{suffix}</em> : null}
      </b>
    </>
  );

  return to ? (
    <Link className="overview-row" to={to}>
      {content}
    </Link>
  ) : (
    <div className="overview-row">{content}</div>
  );
}

function QuickLink({ to, label }: { to: string; label: string }) {
  return (
    <Link className="overview-chip" to={to}>
      {label}
      <ArrowUpRight size={12} strokeWidth={1.5} aria-hidden="true" />
    </Link>
  );
}
