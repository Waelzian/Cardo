import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import type { UserSummary } from "@/api/types";

type Props = {
  rows: UserSummary[];
  selectedId: string | null;
  onSelect: (id: string) => void;
};

export function UsersTable({ rows, selectedId, onSelect }: Props) {
  const { t, lang } = useI18n();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("users.empty")}</h2>
        <p>{t("users.emptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("common.id")}</th>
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
              <tr
                key={user.id}
                className={`is-clickable${selected ? " is-selected" : ""}`}
                onClick={() => onSelect(user.id)}
                aria-selected={selected}
              >
                <td className="cell-num" style={{ width: 96 }}>
                  <span style={{ display: "inline-flex", alignItems: "center", gap: 7 }}>
                    <i
                      aria-hidden="true"
                      style={{
                        width: 5,
                        height: 5,
                        borderRadius: "50%",
                        background: selected ? "var(--pivot)" : "transparent",
                      }}
                    />
                    {user.id.slice(0, 8)}
                  </span>
                </td>
                <td>
                  <div className="cell-primary">
                    <b>{user.displayName}</b>
                    <span>{user.userName}{user.email ? ` · ${user.email}` : ""}</span>
                  </div>
                </td>
                <td>
                  <StatusMark status={user.status} />
                </td>
                <td>
                  <div className="inline-list">
                    {user.roles.length === 0 ? (
                      <span className="muted">—</span>
                    ) : (
                      user.roles.map((role) => (
                        <span className="tag" key={role.id}>
                          {role.name}
                        </span>
                      ))
                    )}
                  </div>
                </td>
                <td>{user.groups.join(", ") || <span className="muted">—</span>}</td>
                <td className="cell-num">
                  {user.hasTotp ? "TOTP" : user.passkeyCount > 0 ? "Passkey" : "—"}
                </td>
                <td className="cell-num">{formatDateTime(user.lastLoginAt, lang)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
