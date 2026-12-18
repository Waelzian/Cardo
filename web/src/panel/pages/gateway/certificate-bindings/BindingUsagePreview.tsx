import { useQuery } from "@tanstack/react-query";
import { certificateBindingsApi, errorMessage } from "@/panel/api";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function BindingUsagePreview({ bindingId }: { bindingId: string }) {
  const { t } = useI18n();
  const usage = useQuery({
    queryKey: ["certificate-binding-usage", bindingId],
    queryFn: () => certificateBindingsApi.usage(bindingId),
  });

  if (usage.isLoading) {
    return <p className="f-muted">{t("common.loading")}</p>;
  }

  if (usage.isError) {
    return <p className="f-notice" role="alert">{errorMessage(usage.error)}</p>;
  }

  if (!usage.data) {
    return null;
  }

  const { blockers, warnings, upstreams, routes } = usage.data;
  if (blockers.length === 0 && warnings.length === 0 && upstreams.length === 0 && routes.length === 0) {
    return null;
  }

  return (
    <div className="f-notice" role="status">
      {warnings.map((item) => <p key={item}>{item}</p>)}
      {blockers.length > 0 ? <p>{t("certificates.form.bindingBlocked")}: {blockers.join(" / ")}</p> : null}
      {upstreams.length > 0 ? <p>{t("certificates.form.bindingUpstreams")}: {upstreams.map((x) => x.name).join("、")}</p> : null}
      {routes.length > 0 ? <p>{t("certificates.form.bindingRoutes")}: {routes.map((x) => x.name).join("、")}</p> : null}
    </div>
  );
}
