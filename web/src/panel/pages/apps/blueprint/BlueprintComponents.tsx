import type { AppManifestProcessView, AppManifestView } from "@/shared/api/types";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

type ContainerView = AppManifestView["spec"]["containers"][number];

export function formatMemory(value: number | null | undefined): string {
  if (value == null || !Number.isFinite(value) || value < 0) {
    return "—";
  }

  const units = ["B", "KB", "MB", "GB", "TB"];
  let size = value;
  let unit = 0;
  while (size >= 1024 && unit < units.length - 1) {
    size /= 1024;
    unit += 1;
  }
  return `${size >= 10 ? Math.round(size) : size.toFixed(1)} ${units[unit]}`;
}

function joinCommand(command?: string[] | string, args?: string[]): string {
  const head = Array.isArray(command) ? command : command ? [command] : [];
  return [...head, ...(args ?? [])].join(" ");
}

function formatHealth(health?: AppManifestView["spec"]["containers"][number]["healthCheck"]): string {
  if (!health) return "";
  if (health.type === "http") return health.url ?? "";
  if (health.type === "tcp") return health.port ? `tcp://127.0.0.1:${health.port}` : "";
  return (health.command ?? []).join(" ");
}

export function ContainerCard({ container }: { container: ContainerView }) {
  const { t } = useI18n();
  const command = joinCommand(container.command, container.args);
  const health = formatHealth(container.healthCheck);

  return (
    <article className="blueprint-container">
      <header className="blueprint-container__head">
        <span className="blueprint-container__mark" aria-hidden="true" />
        <h3>{container.name}</h3>
        <code className="mono blueprint-container__image">{container.image}</code>
      </header>
      <dl className="blueprint-facts">
        <div>
          <dt>{t("apps.blueprint.command")}</dt>
          <dd><code className="mono">{command || "—"}</code></dd>
        </div>
        <div>
          <dt>{t("apps.blueprint.limits")}</dt>
          <dd className="mono">
            CPU {container.resources?.cpus ?? "—"} · {formatMemory(container.resources?.memoryBytes)}
          </dd>
        </div>
        <div>
          <dt>{t("apps.blueprint.health")}</dt>
          <dd>
            {health
              ? (
                <code className="mono" title={health}>
                  {health}
                  {container.healthCheck
                    ? ` · ${container.healthCheck.intervalSeconds ?? 10}s / ${container.healthCheck.retries ?? 3}`
                    : ""}
                </code>
              )
              : t("apps.blueprint.noHealth")}
          </dd>
        </div>
      </dl>
    </article>
  );
}

export function ProcessCard({ process }: { process: AppManifestProcessView }) {
  const { t } = useI18n();
  const command = joinCommand(process.command, process.args);
  const health = formatHealth(process.healthCheck);
  const restart = process.restartPolicy ?? "always";
  const restartKey = restart === "never"
    ? "apps.blueprint.restart.never"
    : restart === "on-failure"
      ? "apps.blueprint.restart.on-failure"
      : "apps.blueprint.restart.always";

  return (
    <article className="blueprint-container">
      <header className="blueprint-container__head">
        <span className="blueprint-container__mark" aria-hidden="true" />
        <h3>{process.name}</h3>
        <StatusBadge tone="info">{t("apps.blueprint.process.runtime")}</StatusBadge>
      </header>
      <dl className="blueprint-facts">
        <div>
          <dt>{t("apps.blueprint.process.artifact")}</dt>
          <dd>
            {process.artifactUrl
              ? <code className="mono blueprint-artifact" title={process.artifactUrl}>{process.artifactUrl}</code>
              : <span>{t("apps.blueprint.process.artifactNone")}</span>}
          </dd>
        </div>
        <div>
          <dt>{t("apps.blueprint.command")}</dt>
          <dd><code className="mono">{command || "—"}</code></dd>
        </div>
        <div>
          <dt>{t("apps.blueprint.process.workdir")}</dt>
          <dd className="mono">
            {process.workingDir || t("apps.blueprint.process.defaultWorkdir")}
          </dd>
        </div>
        <div>
          <dt>{t("apps.blueprint.process.restart")}</dt>
          <dd>{t(restartKey)}</dd>
        </div>
        {process.user ? (
          <div>
            <dt>{t("apps.blueprint.process.user")}</dt>
            <dd className="mono">{process.user}</dd>
          </div>
        ) : null}
        <div>
          <dt>{t("apps.blueprint.health")}</dt>
          <dd>
            {health
              ? (
                <code className="mono" title={health}>
                  {health}
                  {process.healthCheck
                    ? ` · ${process.healthCheck.intervalSeconds ?? 10}s / ${process.healthCheck.retries ?? 3}`
                    : ""}
                </code>
              )
              : t("apps.blueprint.noHealth")}
          </dd>
        </div>
      </dl>
    </article>
  );
}
