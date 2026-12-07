import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState, type ReactNode } from "react";
import { certificateIssuersApi, errorMessage } from "@/panel/api";
import type { CertificateIssuer } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { CertificateIssuerFormDialog } from "./CertificateIssuerFormDialog";
import { CertificateIssuersTable } from "./CertificateIssuersTable";
import "../../identity/shared/IdentityWorkspace.css";

export function CertificateIssuersPage({ tabs }: { tabs?: ReactNode }) {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const queryClient = useQueryClient();
  const [form, setForm] = useState<{ issuer: CertificateIssuer | null } | null>(null);
  const [confirm, setConfirm] = useState<CertificateIssuer | null>(null);
  const canWrite = hasPermission(user, "platform.settings.write");

  const issuers = useQuery({ queryKey: ["certificate-issuers"], queryFn: certificateIssuersApi.list });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["certificate-issuers"] });
    queryClient.invalidateQueries({ queryKey: ["certificates"] });
  };

  const test = useMutation({
    mutationFn: (id: string) => certificateIssuersApi.test(id),
    onSuccess: (result) => {
      notify(result.ok ? "success" : "error", result.message);
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const remove = useMutation({
    mutationFn: (id: string) => certificateIssuersApi.remove(id),
    onSuccess: () => {
      notify("success", t("settings.certificateIssuers.deleted"));
      setConfirm(null);
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const rows = issuers.data ?? [];

  return (
    <>
      <WorkspaceHeading
        title={t("settings.certificateIssuers.title")}
        description={t("settings.certificateIssuers.subtitle")}
        actions={canWrite && (
          <Button variant="primary" onClick={() => setForm({ issuer: null })}>
            <Plus size={17} aria-hidden="true" />{t("settings.certificateIssuers.new")}
          </Button>
        )}
      />

      {/* 页签由证书中心统一提供，落在标题之下、内容之上。 */}
      {tabs}

      <WorkspaceSection
        title={t("settings.certificateIssuers.listTitle")}
        description={t("settings.certificateIssuers.listHint")}
      >
        {issuers.isError && !issuers.data ? (
          <div className="f-load-error" role="alert">
            <h2>{t("settings.certificateIssuers.loadError")}</h2>
            <p>{errorMessage(issuers.error)}</p>
            <Button size="small" onClick={() => { void issuers.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : issuers.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={6} rows={4} />
        ) : (
          <CertificateIssuersTable
            rows={rows}
            testingId={test.isPending ? (test.variables ?? null) : null}
            canWrite={canWrite}
            onEdit={(issuer) => setForm({ issuer })}
            onTest={(issuer) => test.mutate(issuer.id)}
            onDelete={setConfirm}
            onCreate={canWrite ? () => setForm({ issuer: null }) : undefined}
          />
        )}
      </WorkspaceSection>

      {form ? (
        <CertificateIssuerFormDialog
          issuer={form.issuer}
          onClose={() => setForm(null)}
          onSaved={() => {
            setForm(null);
            invalidate();
          }}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={t("common.delete")}
          message={t("settings.certificateIssuers.deleteConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirm.id)}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </>
  );
}
