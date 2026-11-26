import type { GatewayApplication } from "@/api/types";
import { useI18n } from "@/i18n/I18nProvider";

export function RoutesToolbar({
  search,
  onSearch,
  applicationId,
  onApplicationId,
  applications,
  kind,
  onKind,
  total,
}: {
  search: string;
  onSearch: (value: string) => void;
  applicationId: string;
  onApplicationId: (value: string) => void;
  applications: GatewayApplication[];
  kind: string;
  onKind: (value: string) => void;
  total: number;
}) {
  const { t } = useI18n();

  return (
    <div className="table-toolbar">
      <label className="field field-search">
        <span className="sr-only">{t("common.search")}</span>
        <input
          type="search"
          value={search}
          onChange={(event) => onSearch(event.target.value)}
          placeholder={t("gateway.routes.searchPlaceholder")}
        />
      </label>

      <label className="field">
        <span className="sr-only">{t("gateway.routes.form.application")}</span>
        <select value={applicationId} onChange={(event) => onApplicationId(event.target.value)}>
          <option value="all">{t("gateway.routes.filter.allApplications")}</option>
          {applications.map((application) => (
            <option key={application.id} value={application.id}>
              {application.name}
            </option>
          ))}
        </select>
      </label>

      <label className="field">
        <span className="sr-only">{t("gateway.routes.form.kind")}</span>
        <select value={kind} onChange={(event) => onKind(event.target.value)}>
          <option value="all">{t("gateway.routes.filter.allKinds")}</option>
          <option value="http">{t("gateway.routes.kind.http")}</option>
          <option value="stream">{t("gateway.routes.kind.stream")}</option>
        </select>
      </label>

      <span className="toolbar-count tnum">
        {total} {t("gateway.routes.title")}
      </span>
    </div>
  );
}
