import type { UserSummary } from "@/shared/api/types";

export function exportUsersCsv(rows: UserSummary[]) {
  const header = [
    "id",
    "userName",
    "displayName",
    "email",
    "status",
    "roles",
    "groups",
    "mfa",
    "lastLoginAt",
  ];
  const lines = rows.map((row) =>
    [
      row.id,
      row.userName,
      row.displayName,
      row.email ?? "",
      row.status,
      row.roles.map((role) => role.name).join(" "),
      row.groups.join(" "),
      row.hasTotp ? "totp" : row.passkeyCount > 0 ? "passkey" : "",
      row.lastLoginAt ?? "",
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
  link.download = `cardo-users-${new Date().toISOString().slice(0, 10)}.csv`;
  link.click();
  URL.revokeObjectURL(url);
}
