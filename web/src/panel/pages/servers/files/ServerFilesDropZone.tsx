import { useState } from "react";
import { errorMessage } from "@/panel/api";
import type { ServerFileEntry } from "@/shared/api/types";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ServerFilesTable } from "../ServerFilesTable";
import { fromDataTransfer, type UploadItem } from "./uploadTree";

type Props = {
  serverId: string;
  rows: ServerFileEntry[];
  loading: boolean;
  fetching: boolean;
  canWrite: boolean;
  uploadBusy: boolean;
  selected: Set<string>;
  onUploadItems: (items: UploadItem[]) => Promise<void>;
  onToggle: (entry: ServerFileEntry) => void;
  onOpen: (entry: ServerFileEntry) => void;
  onEdit: (entry: ServerFileEntry) => void;
  onRename: (entry: ServerFileEntry) => void;
  onDelete: (entry: ServerFileEntry) => void;
  onChmod: (entry: ServerFileEntry) => void;
  onExtract: (entry: ServerFileEntry) => void;
};

export function ServerFilesDropZone(props: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [dragOver, setDragOver] = useState(false);

  return (
    <section
      aria-busy={props.fetching}
      className={dragOver ? "servers-drop-zone servers-drop-zone--active" : "servers-drop-zone"}
      onDragOver={(event) => {
        event.preventDefault();
        if (!props.canWrite || props.uploadBusy) { return; }
        setDragOver(true);
      }}
      onDragLeave={() => setDragOver(false)}
      onDrop={(event) => {
        event.preventDefault();
        setDragOver(false);
        if (!props.canWrite || props.uploadBusy) { return; }
        void fromDataTransfer(event.dataTransfer.items)
          .then(props.onUploadItems)
          .catch((error) => notify("error", errorMessage(error)));
      }}
    >
      {props.loading ? (
        <TableSkeleton label={t("common.loading")} columns={6} />
      ) : props.rows.length === 0 ? (
        <EmptyState title={t("servers.files.empty")} description={t("servers.files.emptyHint")} />
      ) : (
        <ServerFilesTable
          serverId={props.serverId}
          rows={props.rows}
          canWrite={props.canWrite}
          selected={props.selected}
          onToggle={props.onToggle}
          onOpen={props.onOpen}
          onEdit={props.onEdit}
          onRename={props.onRename}
          onDelete={props.onDelete}
          onChmod={props.onChmod}
          onExtract={props.onExtract}
        />
      )}
      {dragOver ? <p className="servers-drop-hint">{t("servers.files.dropHint")}</p> : null}
    </section>
  );
}
