import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { certificateIssuersApi, errorMessage } from "@/api";
import type { CertificateIssuer } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { CertificateIssuerFormDialog } from "./CertificateIssuerFormDialog";
import { CertificateIssuersTable } from "./CertificateIssuersTable";

export function CertificateIssuersPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const queryClient = useQueryClient();
  const [form, setForm] = useState<{ issuer: CertificateIssuer | null } | null>(null);
  const [confirm, setConfirm] = useState<CertificateIssuer | null>(null);
  const canWrite = hasPermission(user, "platform.settings.write");

  const issuers = useQuery({
    queryKey: ["certificate-issuers"],
    queryFn: certificateIssuersApi.list,
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["certificate-issuers"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-certificates"] });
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
    <div className="page">
      <PageHeader
        title={t("settings.certificateIssuers.title")}
        subtitle={t("settings.certificateIssuers.subtitle")}
        actions={
          canWrite ? (
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => setForm({ issuer: null })}
            >
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t("settings.certificateIssuers.new")}
            </button>
          ) : null
        }
      />

      <div style={{ flex: 1, minHeight: 0, overflow: "auto", marginTop: 16, paddingBottom: 8 }}>
        <section className="section" aria-label={t("settings.certificateIssuers.title")}>
          <header className="section-head">
            <div>
              <h2>{t("settings.certificateIssuers.listTitle")}</h2>
              <p>{t("settings.certificateIssuers.listHint")}</p>
            </div>
            <span className="tnum muted">{rows.length}</span>
          </header>

          <div className="section-body" style={{ padding: 0 }}>
            {issuers.isLoading ? (
              <div className="loading-block">
                <span className="spinner" aria-hidden="true" />
                {t("common.loading")}
              </div>
            ) : issuers.isError ? (
              <div style={{ padding: 16 }}>
                <div className="notice notice--error" role="status">
                  {errorMessage(issuers.error)}
                </div>
              </div>
            ) : (
              <CertificateIssuersTable
                rows={rows}
                testingId={test.isPending ? (test.variables ?? null) : null}
                canWrite={canWrite}
                onEdit={(issuer) => setForm({ issuer })}
                onTest={(issuer) => test.mutate(issuer.id)}
                onDelete={setConfirm}
              />
            )}
          </div>
        </section>
      </div>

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
    </div>
  );
}
