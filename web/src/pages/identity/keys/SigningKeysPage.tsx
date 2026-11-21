import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { RotateCw } from "lucide-react";
import { useState } from "react";
import { errorMessage, signingKeysApi } from "@/api";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { StatusMark, type MarkStatus } from "@/components/ui/StatusMark";
import { useToast } from "@/components/ui/Toast";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import { formatDateTime } from "@/lib/format";
import { hasPermission } from "@/lib/permissions";

function markFor(status: string): { status: MarkStatus; label: MessageKey } {
  if (status === "active") {
    return { status: "active", label: "keys.active" };
  }

  if (status === "retiring") {
    return { status: "pending", label: "keys.retiring" };
  }

  return { status: "disabled", label: "keys.retired" };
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

  return (
    <div className="page">
      <PageHeader
        title={t("keys.title")}
        subtitle={t("keys.subtitle")}
        actions={
          canRotate ? (
            <button type="button" className="btn btn-primary" onClick={() => setConfirmRotate(true)}>
              <RotateCw size={13} strokeWidth={1.5} aria-hidden="true" />
              {t("keys.rotate")}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("keys.summary.total"), value: all.length },
          { label: t("keys.summary.active"), value: active },
          { label: t("keys.summary.next"), value: retiring },
          { label: t("keys.summary.retired"), value: retired },
        ]}
      />

      <div className="page-body page-body--wide">
        <section className="list-card" aria-label={t("keys.title")}>
          {all.length === 0 ? (
            <div className="table-empty">
              <h2>{keys.isLoading ? t("common.loading") : t("keys.empty")}</h2>
            </div>
          ) : (
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>{t("keys.kid")}</th>
                    <th>{t("keys.algorithm")}</th>
                    <th>{t("common.status")}</th>
                    <th>{t("keys.createdAt")}</th>
                    <th>{t("keys.activatedAt")}</th>
                    <th>{t("keys.retireAt")}</th>
                    <th>{t("keys.retiredAt")}</th>
                  </tr>
                </thead>
                <tbody>
                  {all.map((key) => {
                    const mark = markFor(key.status);
                    return (
                      <tr key={key.kid}>
                        <td className="mono cell-strong">{key.kid}</td>
                        <td className="cell-num">{key.algorithm}</td>
                        <td>
                          <StatusMark status={mark.status} label={t(mark.label)} />
                        </td>
                        <td className="cell-num">{formatDateTime(key.createdAt, lang)}</td>
                        <td className="cell-num">{formatDateTime(key.activatedAt, lang)}</td>
                        <td className="cell-num">{formatDateTime(key.retireAt, lang)}</td>
                        <td className="cell-num">{formatDateTime(key.retiredAt, lang)}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </section>
      </div>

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
