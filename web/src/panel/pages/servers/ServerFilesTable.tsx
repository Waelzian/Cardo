import { ChevronRight, Download } from "lucide-react";
import { serversApi } from "@/panel/api";
import type { ServerFileEntry } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { ActionMenu, type ActionMenuItem } from "@/shared/components/ui/ActionMenu";
import { Checkbox } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { formatBytes } from "./serverFormat";

const ARCHIVE_PATTERN = /\.(zip|tar\.gz|tgz)$/i;

export function isArchive(name: string): boolean {
  return ARCHIVE_PATTERN.test(name);
}

export function ServerFilesTable({
  serverId,
  rows,
  canWrite,
  selected,
  onToggle,
  onOpen,
  onEdit,
  onRename,
  onDelete,
  onChmod,
  onExtract,
}: {
  serverId: string;
  rows: ServerFileEntry[];
  canWrite: boolean;
  selected: ReadonlySet<string>;
  onToggle: (entry: ServerFileEntry) => void;
  onOpen: (entry: ServerFileEntry) => void;
  onEdit: (entry: ServerFileEntry) => void;
  onRename: (entry: ServerFileEntry) => void;
  onDelete: (entry: ServerFileEntry) => void;
  onChmod: (entry: ServerFileEntry) => void;
  onExtract: (entry: ServerFileEntry) => void;
}) {
  const { t, lang } = useI18n();

  const columns: ResourceColumn<ServerFileEntry>[] = [
    {
      key: "select",
      label: t("servers.files.select"),
      cell: (entry) => (
        <Checkbox
          checked={selected.has(entry.path)}
          aria-label={`${t("servers.files.select")} ${entry.name}`}
          onChange={() => onToggle(entry)}
        />
      ),
    },
    {
      key: "name",
      label: t("servers.files.name"),
      rowHeader: true,
      cell: (entry) => entry.isDirectory ? (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onOpen(entry)}>
            {entry.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
        </div>
      ) : (
        <span className="servers-mono">{entry.name}</span>
      ),
    },
    {
      key: "type",
      label: t("servers.files.type"),
      cell: (entry) => t(entry.isDirectory ? "servers.files.folder" : "servers.files.file"),
    },
    {
      key: "size",
      label: t("servers.files.size"),
      cell: (entry) => (entry.isDirectory ? "—" : formatBytes(entry.size)),
    },
    {
      key: "modified",
      label: t("servers.files.modified"),
      cell: (entry) => formatDateTime(entry.modifiedAt, lang),
    },
    {
      key: "mode",
      label: t("servers.files.mode"),
      cell: (entry) => <span className="servers-mono">{entry.mode}</span>,
    },
    {
      key: "actions",
      label: t("servers.actions"),
      cell: (entry) => {
        const items: ActionMenuItem[] = [];

        if (!entry.isDirectory) {
          items.push({
            key: "edit",
            label: t("servers.files.edit"),
            onSelect: () => onEdit(entry),
          });
        }

        if (canWrite) {
          items.push(
            { key: "chmod", label: t("servers.files.chmod"), onSelect: () => onChmod(entry) },
          );

          if (!entry.isDirectory && isArchive(entry.name)) {
            items.push({
              key: "extract",
              label: t("servers.files.extract"),
              onSelect: () => onExtract(entry),
            });
          }

          items.push(
            { key: "rename", label: t("servers.files.rename"), onSelect: () => onRename(entry) },
            { key: "delete", label: t("servers.files.delete"), onSelect: () => onDelete(entry), danger: true },
          );
        }

        return (
          <div className="servers-file-row-actions">
            {!entry.isDirectory ? (
              <a
                className="f-button f-button--quiet f-button--small"
                href={serversApi.files.downloadUrl(serverId, entry.path)}
                download
              >
                <Download size={15} aria-hidden="true" />{t("servers.files.download")}
              </a>
            ) : null}
            {items.length > 0 ? (
              <ActionMenu
                label={t("servers.actions")}
                ariaLabel={`${t("servers.actions")} ${entry.name}`}
                items={items}
              />
            ) : null}
          </div>
        );
      },
    },
  ];

  return (
    <ResourceTable
      caption={t("servers.files.title")}
      rows={rows}
      columns={columns}
      rowKey={(entry) => entry.path}
    />
  );
}
