import { Link } from "react-router-dom";
import { useI18n } from "@/i18n/I18nProvider";
import "./NotFoundPage.css";

export function NotFoundPage() {
  const { t } = useI18n();

  return (
    <div className="not-found">
      <h1>{t("notFound.title")}</h1>
      <p>{t("notFound.body")}</p>
      <Link to="/identity/users">{t("nav.users")}</Link>
    </div>
  );
}
