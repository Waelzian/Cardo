import { Link } from "react-router-dom";
import { useI18n } from "@/i18n/I18nProvider";
import { users } from "@/data/users";
import "./OverviewPage.css";

const rows = [
  { key: "overview.users" as const, value: users.length, href: "/identity/users" },
  { key: "overview.groups" as const, value: new Set(users.flatMap((u) => u.groups)).size, href: "/identity/users" },
  { key: "overview.clients" as const, value: 8, href: "/identity/users" },
  { key: "overview.resources" as const, value: 2, href: "/identity/users" },
];

export function OverviewPage() {
  const { t } = useI18n();

  return (
    <div className="page">
      <header className="page-head">
        <div>
          <h1>{t("overview.title")}</h1>
          <p>{t("overview.subtitle")}</p>
        </div>
      </header>

      <section className="overview-ledger" aria-label={t("overview.title")}>
        {rows.map((row) => (
          <Link key={row.key} to={row.href} className="overview-row">
            <span>{t(row.key)}</span>
            <b className="tnum">{row.value}</b>
          </Link>
        ))}
      </section>
    </div>
  );
}
