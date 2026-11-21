import { ArrowLeft } from "lucide-react";
import { Link, useNavigate } from "react-router-dom";
import { PortalShell } from "@/components/portal/PortalShell";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { homePathFor } from "@/lib/permissions";

export function ForbiddenPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const navigate = useNavigate();

  return (
    <div className="page">
      <header className="page-head">
        <div>
          <h1>403</h1>
          <p>{t("notFound.body")}</p>
        </div>
        <div className="page-actions">
          <button type="button" className="btn" onClick={() => navigate(homePathFor(user))}>
            <ArrowLeft size={13} strokeWidth={1.5} aria-hidden="true" />
            {t("common.back")}
          </button>
        </div>
      </header>
      <div className="page-body page-body--wide">
        <section className="list-card">
          <div className="table-empty">
            <h2>403</h2>
            <p>{t("notFound.body")}</p>
          </div>
        </section>
      </div>
    </div>
  );
}

export function NotFoundPage() {
  const { t } = useI18n();
  const { user } = useSession();

  return (
    <div className="page">
      <div className="table-empty">
        <h1 style={{ fontSize: 40, letterSpacing: "-0.04em", margin: 0 }}>404</h1>
        <h2>{t("notFound.title")}</h2>
        <p>{t("notFound.body")}</p>
        <Link className="btn btn-small" to={homePathFor(user)}>
          {t("common.back")}
        </Link>
      </div>
    </div>
  );
}

export function PublicNotFoundPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const target = user ? homePathFor(user) : "/login";

  return (
    <PortalShell
      title={t("notFound.title")}
      footer={<Link className="link-button" to={target}>{t("common.back")}</Link>}
    >
      <div className="table-empty" style={{ minHeight: 160, padding: 0 }}>
        <h1 style={{ fontSize: 40, letterSpacing: "-0.04em", margin: 0 }}>404</h1>
        <p>{t("notFound.body")}</p>
      </div>
    </PortalShell>
  );
}
