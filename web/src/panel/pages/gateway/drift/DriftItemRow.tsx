import { useQuery } from "@tanstack/react-query";
import { ChevronDown, ChevronRight } from "lucide-react";
import { useMemo, useState } from "react";
import { deploymentsApi } from "@/panel/api";
import type { DriftItem } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { DiffFieldList } from "@/shared/components/ui/DiffFieldList";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { FilterChips } from "@/shared/components/ui/FilterChips";
import { JsonMergeView } from "@/shared/components/ui/JsonMergeView";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { diffJsonValues } from "@/shared/lib/jsonDiff";
import { shortHash, useGatewayLabels } from "../shared/gatewayFormat";

const TONE: Record<string, "warning" | "info" | "danger"> = {
  missing: "warning",
  modified: "info",
  orphan: "danger",
};

function pretty(value: unknown): string {
  if (value === null || value === undefined) {
    return "";
  }
  try {
    return JSON.stringify(value, null, 2) ?? "";
  } catch {
    return String(value);
  }
}

export function DriftItemRow({
  deploymentId,
  item,
  open,
  canPublish,
  canDisposition,
  onFix,
  onAccept,
  onIgnore,
  onDeleteOrphan,
}: {
  deploymentId: string;
  item: DriftItem;
  open: boolean;
  canPublish: boolean;
  canDisposition: boolean;
  onFix: () => void;
  onAccept: () => void;
  onIgnore: () => void;
  onDeleteOrphan: () => void;
}) {
  const { t } = useI18n();
  const labels = useGatewayLabels();
  const [expanded, setExpanded] = useState(false);
  const [mode, setMode] = useState<"fields" | "json">("fields");
  const detail = useQuery({
    queryKey: ["gateway-drift-resource", deploymentId, item.kind, item.resourceId],
    queryFn: () => deploymentsApi.resource(deploymentId, item.kind, item.resourceId),
    enabled: expanded,
    staleTime: 15_000,
  });
  const expected = detail.data?.expected ?? null;
  const observed = detail.data?.observed ?? null;
  const changes = useMemo(
    () => (expected != null && observed != null ? diffJsonValues(expected, observed) : []),
    [expected, observed],
  );
  const hasDetail = detail.data != null;
  const hasFields = changes.length > 0;

  return (
    <li className="f-drift-item" data-open={expanded ? "true" : undefined}>
      <div className="f-drift-item__head">
        <button
          type="button"
          className="f-drift-item__toggle"
          aria-expanded={expanded}
          aria-label={expanded ? t("gateway.drift.hideDiff") : t("gateway.drift.showDiff")}
          onClick={() => setExpanded((value) => !value)}
        >
          {expanded ? <ChevronDown size={15} aria-hidden="true" /> : <ChevronRight size={15} aria-hidden="true" />}
        </button>
        <div className="f-drift-item__identity">
          <span className="f-drift-item__line">
            <StatusBadge tone={TONE[item.type] ?? "neutral"}>{labels.itemType(item.type)}</StatusBadge>
            <span>
              {labels.changeKind(item.kind)} · <span className="mono" title={item.resourceId}>{shortHash(item.resourceId, 16)}</span>
            </span>
          </span>
          <small className="mono">{shortHash(item.expectedHash)} → {shortHash(item.observedHash)}</small>
        </div>
        {open && (canPublish || canDisposition) ? (
          <span className="f-drift-item__actions">
            {canPublish ? (
              item.type === "orphan" ? (
                <Button size="small" variant="danger" onClick={onDeleteOrphan}>
                  {t("gateway.drift.action.deleteOrphan")}
                </Button>
              ) : (
                <Button size="small" variant="secondary" onClick={onFix}>
                  {t("gateway.drift.action.fix")}
                </Button>
              )
            ) : null}
            {canDisposition ? (
              <>
                <Button size="small" variant="quiet" onClick={onAccept}>
                  {t("gateway.drift.action.accept")}
                </Button>
                <Button size="small" variant="quiet" onClick={onIgnore}>
                  {t("gateway.drift.action.ignore")}
                </Button>
              </>
            ) : null}
          </span>
        ) : null}
      </div>

      {expanded ? (
        <div className="f-drift-item__body">
          {detail.isLoading ? (
            <p className="f-field__hint">{t("common.loading")}</p>
          ) : detail.isError || !hasDetail ? (
            <p className="f-form-error" role="alert">{t("common.loadFailed")}</p>
          ) : (
            <>
              <p className="f-field__hint">{t("gateway.drift.diffHint")}</p>
              {observed == null ? (
                <p className="f-notice" role="status">{t("gateway.drift.missingObserved")}</p>
              ) : null}
              {expected == null ? (
                <p className="f-notice" role="status">{t("gateway.drift.missingExpected")}</p>
              ) : null}
              {hasFields ? (
                <FilterChips
                  size="small"
                  ariaLabel={t("gateway.drift.resourceDiff")}
                  value={mode}
                  onChange={setMode}
                  items={[
                    { value: "fields", label: t("common.diff.fields") },
                    { value: "json", label: t("common.diff.json") },
                  ]}
                />
              ) : null}
              {hasFields && mode === "fields" ? (
                <DiffFieldList changes={changes} />
              ) : (
                <JsonMergeView before={pretty(expected)} after={pretty(observed)} />
              )}
            </>
          )}
        </div>
      ) : null}
    </li>
  );
}
