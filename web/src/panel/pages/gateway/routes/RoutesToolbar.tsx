import type { GatewayApplication } from "@/shared/api/types";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
    <div className="routes-toolbar">
      <label>
        <span className="sr-only">{t("common.search")}</span>
        <Input type="search" value={search} onChange={(event) => onSearch(event.target.value)}
          placeholder={t("gateway.routes.searchPlaceholder")} />
      </label>
      <label>
        <span className="sr-only">{t("gateway.routes.form.application")}</span>
        <Select value={applicationId} onChange={(event) => onApplicationId(event.target.value)}>
          <option value="all">{t("gateway.routes.filter.allApplications")}</option>
          {applications.map((application) => <option key={application.id} value={application.id}>{application.name}</option>)}
        </Select>
      </label>
      <label>
        <span className="sr-only">{t("gateway.routes.form.kind")}</span>
        <Select value={kind} onChange={(event) => onKind(event.target.value)}>
          <option value="all">{t("gateway.routes.filter.allKinds")}</option>
          <option value="http">{t("gateway.routes.kind.http")}</option>
          <option value="stream">{t("gateway.routes.kind.stream")}</option>
        </Select>
      </label>
      <span className="routes-toolbar-count tnum">{t("common.total")} {total}</span>
    </div>
  );
}
