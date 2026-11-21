import { PivotMark } from "@/components/brand/PivotMark";
import { StatusMark } from "@/components/ui/StatusMark";
import { aliceReferences, type UserRecord, type UserReference } from "@/data/users";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import "./UserLeaf.css";

const refKeys: Record<UserReference["key"], MessageKey> = {
  sessions: "leaf.sessions",
  clients: "leaf.clients",
  assignments: "leaf.assignments",
  groups: "leaf.groups",
};

function referencesFor(user: UserRecord): UserReference[] {
  if (user.accession === "U-0184") {
    return aliceReferences;
  }

  return [
    { key: "sessions", count: 0, tone: "strong" },
    { key: "clients", count: 0, tone: "medium" },
    { key: "assignments", count: user.roles.length, tone: "dim" },
    { key: "groups", count: user.groups.length, tone: "medium" },
  ];
}

export function UserLeaf({ user }: { user: UserRecord }) {
  const { t } = useI18n();

  return (
    <aside className="leaf" aria-label={`${t("leaf.record")} ${user.accession}`}>
      <i className="leaf-hinge" aria-hidden="true" />
      <PivotMark size={16} className="leaf-pivot" />

      <p className="leaf-record">
        {t("leaf.record")} <span className="tnum">{user.accession}</span>
      </p>
      <h2>{user.name}</h2>
      <p className="leaf-email">{user.email}</p>
      <StatusMark status={user.status} />

      <dl className="leaf-meta">
        <div>
          <dt>{t("leaf.role")}</dt>
          <dd>{user.roles.join(", ") || "—"}</dd>
        </div>
        <div>
          <dt>{t("leaf.group")}</dt>
          <dd>{user.groups.join(", ") || "—"}</dd>
        </div>
        <div>
          <dt>{t("leaf.mfa")}</dt>
          <dd>{user.mfa ? (user.mfa === "totp" ? "TOTP" : "Passkey") : "—"}</dd>
        </div>
        <div>
          <dt>{t("leaf.lastSeen")}</dt>
          <dd className="tnum">{user.lastSeen ?? "—"}</dd>
        </div>
      </dl>

      <h3>{t("leaf.seeAlso")}</h3>
      <ul className="leaf-refs">
        {referencesFor(user).map((ref) => (
          <li key={ref.key} className={`ref ref--${ref.tone}`}>
            <i aria-hidden="true" />
            <span>{t(refKeys[ref.key])}</span>
            <b className="tnum">{ref.count}</b>
          </li>
        ))}
      </ul>

      <footer className="leaf-foot">
        <span>identity.users</span>
        <span className="tnum">14:32</span>
      </footer>
    </aside>
  );
}
