import { Download, RotateCcw, Search } from "lucide-react";
import type { SecurityAuditSource } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  AUDIT_RANGES,
  type AuditFilters,
  type AuditRange,
} from "./auditFormat";

export function AuditToolbar({
  source,
  range,
  draft,
  loading,
  exportHref,
  onChange,
  onRange,
  onApply,
  onReset,
}: {
  source: SecurityAuditSource;
  range: AuditRange;
  draft: AuditFilters;
  loading: boolean;
  exportHref: string;
  onChange: (patch: Partial<AuditFilters>) => void;
  onRange: (range: AuditRange) => void;
  onApply: () => void;
  onReset: () => void;
}) {
  const { t } = useI18n();
  const gateway = source === "gateway";

  return (
    <form
      noValidate
      className="workspace-toolbar audit-toolbar"
      onSubmit={(event) => {
        event.preventDefault();
        onApply();
      }}
    >
      <Select
        value={range}
        aria-label={t("audit.table.time")}
        onChange={(event) => onRange(event.target.value as AuditRange)}
      >
        {AUDIT_RANGES.map((value) => (
          <option key={value} value={value}>{t(`audit.range.${value}`)}</option>
        ))}
      </Select>

      <Input
        type="search"
        value={draft.action}
        placeholder={t("audit.filter.action")}
        aria-label={t("audit.filter.action")}
        onChange={(event) => onChange({ action: event.target.value })}
      />

      <Input
        value={draft.actor}
        placeholder={t("audit.filter.actor")}
        aria-label={t("audit.filter.actor")}
        onChange={(event) => onChange({ actor: event.target.value })}
      />

      <Select
        value={draft.result}
        aria-label={t("audit.filter.result")}
        onChange={(event) => onChange({ result: event.target.value })}
      >
        <option value="">{t("audit.filter.allResults")}</option>
        <option value="success">{t("audit.result.success")}</option>
        <option value="failure">{t("audit.result.failure")}</option>
        <option value="deny">{t("audit.result.deny")}</option>
        <option value="allow">{t("audit.result.allow")}</option>
        <option value="error">{t("audit.result.error")}</option>
      </Select>

      {!gateway && (
        <Select
          value={draft.category}
          aria-label={t("audit.filter.category")}
          onChange={(event) => onChange({ category: event.target.value })}
        >
          <option value="">{t("audit.filter.allCategories")}</option>
          <option value="change">{t("audit.category.change")}</option>
          <option value="login">{t("audit.category.login")}</option>
          <option value="auth">{t("audit.category.auth")}</option>
        </Select>
      )}

      <Input
        value={draft.request}
        placeholder={t("audit.filter.request")}
        aria-label={t("audit.filter.request")}
        onChange={(event) => onChange({ request: event.target.value })}
      />

      {gateway && (
        <>
          <Input
            value={draft.gateway}
            placeholder={t("audit.filter.gateway")}
            aria-label={t("audit.filter.gateway")}
            onChange={(event) => onChange({ gateway: event.target.value })}
          />
          <Input
            value={draft.route}
            placeholder={t("audit.filter.route")}
            aria-label={t("audit.filter.route")}
            onChange={(event) => onChange({ route: event.target.value })}
          />
          <Input
            value={draft.reason}
            placeholder={t("audit.filter.reason")}
            aria-label={t("audit.filter.reason")}
            onChange={(event) => onChange({ reason: event.target.value })}
          />
        </>
      )}

      <div className="audit-toolbar__actions">
        <Button type="submit" busy={loading}>
          <Search size={16} aria-hidden="true" />{t("audit.filter.apply")}
        </Button>
        <Button variant="quiet" onClick={onReset} disabled={loading}>
          <RotateCcw size={16} aria-hidden="true" />{t("audit.filter.reset")}
        </Button>
        <a className="f-button f-button--secondary audit-export" href={exportHref}>
          <Download size={16} aria-hidden="true" />{t("audit.export")}
        </a>
      </div>
    </form>
  );
}
