import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { RotateCw } from "lucide-react";
import { useState } from "react";
import { errorMessage, signingKeysApi } from "@/panel/api";
import type { SigningKeyInfo } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import "../shared/IdentityWorkspace.css";

function statusFor(status: string): { tone: "success" | "warning" | "neutral"; label: MessageKey } {
  if (status === "active") return { tone: "success", label: "keys.active" };
  if (status === "retiring") return { tone: "warning", label: "keys.retiring" };
  return { tone: "neutral", label: "keys.retired" };
}

export function SigningKeysPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canRotate = hasPermission(user, "signing_keys.rotate");
  const [confirmRotate, setConfirmRotate] = useState(false);

  const keys = useQuery({ queryKey: ["signing-keys"], queryFn: signingKeysApi.list, staleTime: 30_000 });

  const rotate = useMutation({
    mutationFn: () => signingKeysApi.rotate(),
    onSuccess: () => {
      notify("success", t("keys.rotated"));
      queryClient.invalidateQueries({ queryKey: ["signing-keys"] });
      setConfirmRotate(false);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const all = keys.data ?? [];
  const active = all.filter((key) => key.status === "active").length;
  const retiring = all.filter((key) => key.status === "retiring").length;
  const retired = all.filter((key) => key.status === "retired").length;
  const summary = [
    { label: t("keys.summary.total"), value: all.length },
    { label: t("keys.summary.active"), value: active },
    { label: t("keys.summary.next"), value: retiring },
    { label: t("keys.summary.retired"), value: retired },
  ];

  const columns: ResourceColumn<SigningKeyInfo>[] = [
    {
      key: "kid",
      label: t("keys.kid"),
      rowHeader: true,
      cell: (key) => <span className="mono">{key.kid}</span>,
    },
    { key: "algorithm", label: t("keys.algorithm"), cell: (key) => key.algorithm },
    {
      key: "status",
      label: t("common.status"),
      cell: (key) => {
        const status = statusFor(key.status);
        return <StatusBadge tone={status.tone}>{t(status.label)}</StatusBadge>;
      },
    },
    { key: "created", label: t("keys.createdAt"), cell: (key) => formatDateTime(key.createdAt, lang) },
    { key: "activated", label: t("keys.activatedAt"), cell: (key) => formatDateTime(key.activatedAt, lang) },
    { key: "retireAt", label: t("keys.retireAt"), cell: (key) => formatDateTime(key.retireAt, lang) },
    { key: "retiredAt", label: t("keys.retiredAt"), cell: (key) => formatDateTime(key.retiredAt, lang) },
  ];

  return (
    <div className="identity-workspace">
      <WorkspaceHeading
        title={t("keys.title")}
        description={t("keys.subtitle")}
        actions={canRotate && (
          <Button variant="primary" onClick={() => setConfirmRotate(true)}>
            <RotateCw size={17} aria-hidden="true" />{t("keys.rotate")}
          </Button>
        )}
      />
      <dl className="f-summary">
        {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
      </dl>

      {keys.isError && !keys.data ? (
        <div className="f-load-error" role="alert">
          <h2>{t("keys.loadError")}</h2>
          <p>{t("common.loadFailed")}</p>
          <Button size="small" onClick={() => { void keys.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : keys.isLoading ? (
        <TableSkeleton label={t("common.loading")} columns={4} rows={4} />
      ) : all.length === 0 ? (
        <EmptyState title={t("keys.empty")} />
      ) : (
        <ResourceTable caption={t("keys.title")} rows={all} columns={columns} rowKey={(key) => key.kid} />
      )}

      {confirmRotate ? (
        <ConfirmDialog
          title={t("keys.rotateConfirm")}
          message={t("keys.rotate")}
          busy={rotate.isPending}
          onConfirm={() => rotate.mutate()}
          onClose={() => setConfirmRotate(false)}
        />
      ) : null}
    </div>
  );
}
