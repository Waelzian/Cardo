import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import type { UserRecord } from "@/data/users";
import "./UsersTable.css";

type Props = {
  rows: UserRecord[];
  selectedId: string | null;
  onSelect: (id: string) => void;
};

export function UsersTable({ rows, selectedId, onSelect }: Props) {
  const { t } = useI18n();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("empty.title")}</h2>
        <p>{t("empty.body")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table>
        <thead>
          <tr>
            <th scope="col">{t("users.table.number")}</th>
            <th scope="col">{t("users.table.user")}</th>
            <th scope="col">{t("users.table.status")}</th>
            <th scope="col">{t("users.table.roles")}</th>
            <th scope="col">{t("users.table.groups")}</th>
            <th scope="col">MFA</th>
            <th scope="col">{t("users.table.lastSeen")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((user) => {
            const selected = user.id === selectedId;

            return (
              <tr key={user.id} className={selected ? "is-selected" : undefined}>
                <td className="cell-no">
                  <i className="pivot" aria-hidden="true" />
                  <span className="acc tnum">{user.accession}</span>
                </td>
                <td className="cell-user">
                  <button
                    type="button"
                    className="user-button"
                    aria-pressed={selected}
                    onClick={() => onSelect(user.id)}
                  >
                    <span className="user-name">{user.name}</span>
                    <span className="user-email">{user.email}</span>
                  </button>
                </td>
                <td>
                  <StatusMark status={user.status} />
                </td>
                <td className="cell-roles">
                  {user.roles.length === 0 ? (
                    <span className="muted">—</span>
                  ) : (
                    user.roles.map((role) => (
                      <span className="tag" key={role}>
                        {role}
                      </span>
                    ))
                  )}
                </td>
                <td className="cell-groups">{user.groups.join(", ")}</td>
                <td className="cell-mfa">{user.mfa ? (user.mfa === "totp" ? "TOTP" : "Passkey") : <span className="muted">—</span>}</td>
                <td className="cell-seen tnum">{user.lastSeen ?? <span className="muted">—</span>}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
