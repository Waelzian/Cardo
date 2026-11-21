import { Download, Plus } from "lucide-react";
import { useMemo, useState, type KeyboardEvent as ReactKeyboardEvent } from "react";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import { users, type UserStatus } from "@/data/users";
import { UserLeaf } from "./UserLeaf";
import { UsersTable } from "./UsersTable";
import "./UsersPage.css";

type StatusTab = "all" | UserStatus;

const tabs: { key: StatusTab; labelKey: MessageKey }[] = [
  { key: "all", labelKey: "users.tabs.all" },
  { key: "active", labelKey: "status.active" },
  { key: "pending", labelKey: "status.pending" },
  { key: "disabled", labelKey: "status.disabled" },
];

function downloadCsv(rows: typeof users) {
  const header = ["accession", "name", "email", "status", "roles", "groups", "mfa", "last_seen"];
  const lines = rows.map((user) =>
    [
      user.accession,
      user.name,
      user.email,
      user.status,
      user.roles.join(" "),
      user.groups.join(" "),
      user.mfa ?? "",
      user.lastSeen ?? "",
    ]
      .map((value) => `"${value.replaceAll('"', '""')}"`)
      .join(","),
  );

  const blob = new Blob([[header.join(","), ...lines].join("\n")], {
    type: "text/csv;charset=utf-8",
  });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = "cardo-users.csv";
  link.click();
  URL.revokeObjectURL(url);
}

export function UsersPage() {
  const { t } = useI18n();
  const [query, setQuery] = useState("");
  const [status, setStatus] = useState<StatusTab>("all");
  const [group, setGroup] = useState("all");
  const [role, setRole] = useState("all");
  const [selectedId, setSelectedId] = useState(users[0]?.id ?? "");

  const groups = useMemo(
    () => [...new Set(users.flatMap((user) => user.groups))].sort((a, b) => a.localeCompare(b)),
    [],
  );
  const roles = useMemo(
    () => [...new Set(users.flatMap((user) => user.roles))].sort((a, b) => a.localeCompare(b)),
    [],
  );
  const counts = useMemo(
    () => ({
      all: users.length,
      active: users.filter((user) => user.status === "active").length,
      pending: users.filter((user) => user.status === "pending").length,
      disabled: users.filter((user) => user.status === "disabled").length,
      mfa: users.filter((user) => user.mfa !== null).length,
    }),
    [],
  );

  const filtered = useMemo(() => {
    const needle = query.trim().toLowerCase();

    return users.filter((user) => {
      if (status !== "all" && user.status !== status) {
        return false;
      }
      if (group !== "all" && !user.groups.includes(group)) {
        return false;
      }
      if (role !== "all" && !user.roles.includes(role)) {
        return false;
      }
      if (!needle) {
        return true;
      }

      return (
        user.name.toLowerCase().includes(needle) ||
        user.email.toLowerCase().includes(needle) ||
        user.accession.toLowerCase().includes(needle)
      );
    });
  }, [query, status, group, role]);

  const selected = filtered.find((user) => user.id === selectedId) ?? filtered[0] ?? null;

  function onTabKeyDown(event: ReactKeyboardEvent<HTMLDivElement>) {
    if (event.key !== "ArrowRight" && event.key !== "ArrowLeft") {
      return;
    }

    event.preventDefault();
    const current = tabs.findIndex((tab) => tab.key === status);
    const offset = event.key === "ArrowRight" ? 1 : tabs.length - 1;
    const next = tabs[(current + offset) % tabs.length];
    setStatus(next.key);
    document.getElementById(`tab-${next.key}`)?.focus();
  }

  return (
    <div className="page">
      <header className="page-head">
        <div>
          <h1>{t("users.title")}</h1>
          <p>{t("users.subtitle")}</p>
        </div>
        <div className="page-actions">
          <button type="button" className="btn btn-primary">
            <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
            {t("users.invite")}
          </button>
        </div>
      </header>

      <div className="summary">
        <div>
          <span>{t("users.summary.users")}</span>
          <b className="tnum">{counts.all}</b>
        </div>
        <div>
          <span>{t("users.summary.active")}</span>
          <b className="tnum">{counts.active}</b>
        </div>
        <div>
          <span>{t("users.summary.pending")}</span>
          <b className="tnum">{counts.pending}</b>
        </div>
        <div>
          <span>{t("users.summary.mfa")}</span>
          <b className="tnum">
            {counts.mfa}
            <em>/{counts.all}</em>
          </b>
        </div>
      </div>

      <div className="tabs" role="tablist" aria-label={t("users.title")} onKeyDown={onTabKeyDown}>
        {tabs.map((tab) => (
          <button
            key={tab.key}
            id={`tab-${tab.key}`}
            type="button"
            role="tab"
            aria-selected={status === tab.key}
            aria-controls="users-table"
            tabIndex={status === tab.key ? 0 : -1}
            onClick={() => setStatus(tab.key)}
          >
            {t(tab.labelKey)}
            <span className="tnum">{counts[tab.key]}</span>
          </button>
        ))}
      </div>

      <div className="page-body">
        <section className="list-card" id="users-table" aria-label={t("users.title")}>
          <div className="table-toolbar">
            <label className="field field-search">
              <span className="sr-only">{t("users.searchPlaceholder")}</span>
              <input
                id="page-search"
                type="search"
                value={query}
                onChange={(event) => setQuery(event.target.value)}
                placeholder={t("users.searchPlaceholder")}
              />
            </label>

            <label className="field">
              <span className="sr-only">{t("users.table.groups")}</span>
              <select value={group} onChange={(event) => setGroup(event.target.value)}>
                <option value="all">{t("users.groupAll")}</option>
                {groups.map((name) => (
                  <option key={name} value={name}>
                    {name}
                  </option>
                ))}
              </select>
            </label>

            <label className="field">
              <span className="sr-only">{t("users.table.roles")}</span>
              <select value={role} onChange={(event) => setRole(event.target.value)}>
                <option value="all">{t("users.roleAll")}</option>
                {roles.map((name) => (
                  <option key={name} value={name}>
                    {name}
                  </option>
                ))}
              </select>
            </label>

            <span className="toolbar-count tnum">
              {filtered.length} {t("users.results")}
            </span>

            <button
              type="button"
              className="btn btn-ghost btn-small"
              onClick={() => downloadCsv(filtered)}
            >
              <Download size={13} strokeWidth={1.5} aria-hidden="true" />
              {t("users.export")}
            </button>
          </div>

          <UsersTable rows={filtered} selectedId={selected?.id ?? null} onSelect={setSelectedId} />

          <footer className="list-foot">
            <span className="tnum">
              1–{filtered.length} / {users.length}
            </span>
            <span className="tnum">{t("users.pagerLabel")}</span>
          </footer>
        </section>

        {selected ? (
          <UserLeaf key={selected.id} user={selected} />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{t("empty.title")}</h2>
            <p>{t("empty.body")}</p>
          </aside>
        )}
      </div>
    </div>
  );
}
