import { ChevronRight, Download, Pencil } from "lucide-react";
import { serversApi } from "@/panel/api";
import type { ServerFileEntry } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { formatBytes } from "./serverFormat";

export function ServerFilesTable({ serverId, rows, canWrite, onOpen, onEdit, onRename, onDelete }: {
  serverId: string;
  rows: ServerFileEntry[];
  canWrite: boolean;
  onOpen: (entry: ServerFileEntry) => void;
  onEdit: (entry: ServerFileEntry) => void;
  onRename: (entry: ServerFileEntry) => void;
  onDelete: (entry: ServerFileEntry) => void;
}) {
  const { t, lang } = useI18n();

  const columns: ResourceColumn<ServerFileEntry>[] = [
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
      cell: (entry) => (
        <div className="servers-file-row-actions">
          {!entry.isDirectory ? (
            <>
              <a
                className="f-button f-button--quiet f-button--small"
                href={serversApi.files.downloadUrl(serverId, entry.path)}
                download
              >
                <Download size={15} aria-hidden="true" />{t("servers.files.download")}
              </a>
              <Button size="small" variant="quiet" onClick={() => onEdit(entry)}>
                <Pencil size={15} aria-hidden="true" />{t("servers.files.edit")}
              </Button>
            </>
          ) : null}
          {canWrite ? (
            <>
              <Button size="small" variant="quiet" onClick={() => onRename(entry)}>
                {t("servers.files.rename")}
              </Button>
              <Button size="small" variant="quiet" onClick={() => onDelete(entry)}>
                {t("servers.files.delete")}
              </Button>
            </>
          ) : null}
        </div>
      ),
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
