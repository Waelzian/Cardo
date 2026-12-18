import type { EnvironmentSummary, ProjectSummary } from "@/panel/api";
import type { ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import type { MessageKey } from "@/shared/i18n/messages";

type Translate = (key: MessageKey, params?: Record<string, string | number>) => string;

export function buildProjectColumns(
  t: Translate,
  activeProjectId: string | null,
  onSelect: (id: string) => void,
  onEdit: (project: ProjectSummary) => void,
  onDelete: (project: ProjectSummary) => void,
): ResourceColumn<ProjectSummary>[] {
  return [
    {
      key: "name",
      label: t("workspaces.name"),
      rowHeader: true,
      cell: (row) => (
        <Button size="small" variant="quiet" onClick={() => onSelect(row.id)}>
          <span style={{ fontWeight: row.id === activeProjectId ? 600 : 400 }}>
            {row.name} ({row.slug})
          </span>
        </Button>
      ),
    },
    {
      key: "count",
      label: t("workspaces.envCount"),
      cell: (row) => (
        <span>
          {row.environmentCount}{" "}
          {row.isDefault ? <StatusBadge tone="neutral">{t("workspaces.defaultTag")}</StatusBadge> : null}
        </span>
      ),
    },
    {
      key: "actions",
      label: t("common.actions"),
      cell: (row) => (
        <div style={{ display: "flex", gap: "var(--c-space-2)", justifyContent: "flex-end" }}>
          <Button size="small" variant="secondary" onClick={() => onSelect(row.id)}>
            {t("workspaces.viewEnvs")}
          </Button>
          <Button size="small" variant="quiet" onClick={() => onEdit(row)}>
            {t("common.edit")}
          </Button>
          {!row.isDefault ? (
            <Button size="small" variant="danger" onClick={() => onDelete(row)}>
              {t("common.delete")}
            </Button>
          ) : null}
        </div>
      ),
    },
  ];
}

export function buildEnvironmentColumns(
  t: Translate,
  isPlatformAdmin: boolean,
  onMembers: (env: EnvironmentSummary) => void,
  onEdit: (env: EnvironmentSummary) => void,
  onDelete: (env: EnvironmentSummary) => void,
): ResourceColumn<EnvironmentSummary>[] {
  return [
    {
      key: "name",
      label: t("workspaces.name"),
      rowHeader: true,
      cell: (row) => (
        <div>
          <strong>{row.projectName} / {row.name}</strong>{" "}
          <code>{row.projectSlug}/{row.slug}</code>{" "}
          {row.isDefault ? <StatusBadge tone="neutral">{t("workspaces.defaultTag")}</StatusBadge> : null}
        </div>
      ),
    },
    {
      key: "tier",
      label: t("workspaces.tier"),
      cell: (row) => (
        <div style={{ display: "flex", gap: "var(--c-space-2)", flexWrap: "wrap" }}>
          <StatusBadge tone={row.tier === "production" ? "warning" : row.tier === "staging" ? "info" : "neutral"}>
            {t(`workspaces.tier.${row.tier}` as MessageKey)}
          </StatusBadge>
          {row.requireApprovalForDeploy ? <StatusBadge tone="info">{t("workspaces.badge.approval")}</StatusBadge> : null}
          {row.requireMfaForRelease ? <StatusBadge tone="warning">{t("workspaces.badge.mfa")}</StatusBadge> : null}
        </div>
      ),
    },
    {
      key: "actions",
      label: t("common.actions"),
      cell: (row) => (
        <div style={{ display: "flex", gap: "var(--c-space-2)", justifyContent: "flex-end" }}>
          <Button size="small" variant="secondary" onClick={() => onMembers(row)}>
            {t("workspaces.members")}
          </Button>
          {isPlatformAdmin ? (
            <>
              <Button size="small" variant="quiet" onClick={() => onEdit(row)}>
                {t("common.edit")}
              </Button>
              {!row.isDefault ? (
                <Button size="small" variant="danger" onClick={() => onDelete(row)}>
                  {t("common.delete")}
                </Button>
              ) : null}
            </>
          ) : null}
        </div>
      ),
    },
  ];
}
