import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { alertChannelsApi, errorMessage } from "@/panel/api";
import type { AlertChannel } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { AlertChannelDialog } from "./AlertChannelDialog";

type Props = {
  canWrite: boolean;
};

export function AlertChannelsSection({ canWrite }: Props) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState<{ channel: AlertChannel | null } | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<AlertChannel | null>(null);
  const [testingId, setTestingId] = useState<string | null>(null);

  const channels = useQuery({
    queryKey: ["alert-channels"],
    queryFn: alertChannelsApi.list,
  });

  const remove = useMutation({
    mutationFn: (id: string) => alertChannelsApi.remove(id),
    onSuccess: () => {
      notify("success", t("alertChannels.deleted"));
      setDeleteTarget(null);
      void queryClient.invalidateQueries({ queryKey: ["alert-channels"] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  async function runTest(channel: AlertChannel) {
    setTestingId(channel.id);
    try {
      const result = await alertChannelsApi.test(channel.id);
      if (result.success) {
        notify("success", t("alertChannels.testOk"));
      } else {
        notify("error", result.error ?? t("alertChannels.testFailed"));
      }
      void queryClient.invalidateQueries({ queryKey: ["alert-channels"] });
    } catch (err) {
      notify("error", errorMessage(err));
    } finally {
      setTestingId(null);
    }
  }

  const columns: ResourceColumn<AlertChannel>[] = [
    {
      key: "name",
      label: t("alertChannels.name"),
      rowHeader: true,
      cell: (row) => (
        <div>
          <div><strong>{row.name}</strong></div>
          <div className="f-field__hint">{t(`alertChannels.kind.${row.kind}`)}</div>
        </div>
      ),
    },
    {
      key: "target",
      label: t("alertChannels.target"),
      cell: (row) => (
        <div>
          <code>{row.urlHint}</code>
          <div className="f-field__hint">
            {t(`alertChannels.severity.${row.minSeverity}`)}
            {row.hasSecret ? ` · ${t("alertChannels.secretConfigured")}` : ""}
          </div>
        </div>
      ),
    },
    {
      key: "status",
      label: t("alertChannels.status"),
      cell: (row) => (
        <StatusBadge tone={row.enabled ? "success" : "neutral"}>
          {row.enabled ? t("common.enabled") : t("common.disabled")}
        </StatusBadge>
      ),
    },
    {
      key: "test",
      label: t("alertChannels.lastTest"),
      cell: (row) => {
        if (!row.lastTestedAt) {
          return <span className="f-field__hint">{t("alertChannels.neverTested")}</span>;
        }
        return (
          <div>
            <StatusBadge tone={row.lastTestOk ? "success" : "danger"}>
              {row.lastTestOk ? t("alertChannels.testOk") : t("alertChannels.testFailed")}
            </StatusBadge>
            <div className="f-field__hint">
              {row.lastTestError ? row.lastTestError : formatDateTime(row.lastTestedAt, lang)}
            </div>
          </div>
        );
      },
    },
    {
      key: "actions",
      label: t("alertChannels.actions"),
      cell: (row) => canWrite ? (
        <div className="workspace-inline-actions">
          <Button
            size="small"
            variant="secondary"
            busy={testingId === row.id}
            onClick={() => void runTest(row)}
          >
            {testingId === row.id ? t("alertChannels.testing") : t("alertChannels.test")}
          </Button>
          <Button size="small" variant="quiet" onClick={() => setEditing({ channel: row })}>
            {t("common.edit")}
          </Button>
          <Button size="small" variant="danger" onClick={() => setDeleteTarget(row)}>
            {t("common.delete")}
          </Button>
        </div>
      ) : "—",
    },
  ];

  return (
    <WorkspaceSection
      title={t("alertChannels.title")}
      description={t("alertChannels.description")}
      actions={canWrite ? (
        <Button size="small" variant="secondary" onClick={() => setEditing({ channel: null })}>
          {t("alertChannels.add")}
        </Button>
      ) : null}
    >
      {channels.isLoading ? (
        <TableSkeleton label={t("common.loading")} rows={2} columns={5} />
      ) : channels.isError ? (
        <p className="f-form-error" role="alert">{t("alertChannels.loadError")}</p>
      ) : !channels.data || channels.data.length === 0 ? (
        <EmptyState
          plain
          title={t("alertChannels.empty")}
          description={t("alertChannels.emptyHint")}
        />
      ) : (
        <ResourceTable
          caption={t("alertChannels.title")}
          rows={channels.data}
          columns={columns}
          rowKey={(row) => row.id}
        />
      )}

      {editing ? (
        <AlertChannelDialog
          channel={editing.channel}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            void queryClient.invalidateQueries({ queryKey: ["alert-channels"] });
          }}
        />
      ) : null}

      {deleteTarget ? (
        <ConfirmDialog
          title={t("alertChannels.deleteTitle")}
          message={t("alertChannels.deleteMessage", { name: deleteTarget.name })}
          busy={remove.isPending}
          onClose={() => setDeleteTarget(null)}
          onConfirm={() => remove.mutate(deleteTarget.id)}
        />
      ) : null}
    </WorkspaceSection>
  );
}
