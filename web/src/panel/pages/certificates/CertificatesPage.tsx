import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useSearchParams } from "react-router-dom";
import {
  certificateBindingsApi,
  certificateIssuersApi,
  certificatesApi,
  errorMessage,
} from "@/panel/api";
import type { Certificate } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { CertificateBindingDialog } from "./CertificateBindingDialog";
import { CertificateDetail } from "./CertificateDetail";
import { CertificateFormDialog } from "./CertificateFormDialog";
import { CertificateTabs, type CertificateTab } from "./CertificateTabs";
import { CertificatesListView } from "./CertificatesListView";
import { CertificateIssuersPage } from "./issuers/CertificateIssuersPage";
import "../identity/shared/IdentityWorkspace.css";

const PAGE_SIZE = 25;
type View = { kind: "list" } | { kind: "detail"; id: string };

export function CertificatesPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const queryClient = useQueryClient();
  const [params, setParams] = useSearchParams();
  const [search, setSearch] = useState("");
  const [source, setSource] = useState("all");
  const [status, setStatus] = useState("all");
  const [page, setPage] = useState(1);
  const [view, setView] = useState<View>({ kind: "list" });
  const [form, setForm] = useState<{ certificate: Certificate | null } | null>(null);
  const [attaching, setAttaching] = useState<Certificate | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<Certificate | null>(null);
  const [detachingId, setDetachingId] = useState<string | null>(null);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "certificates.write");
  const canManageBindings =
    canWrite && hasPermission(user, "gateway.write") && hasPermission(user, "gateway.read");
  const canManageIssuers = hasPermission(user, "platform.settings.read");
  const detailId = view.kind === "detail" ? view.id : null;
  const tab: CertificateTab = canManageIssuers && params.get("tab") === "issuers" ? "issuers" : "certificates";

  function setTab(next: CertificateTab) {
    if (next === "issuers" && !canManageIssuers) {
      return;
    }

    const nextParams = new URLSearchParams(params);
    if (next === "issuers") {
      nextParams.set("tab", "issuers");
    } else {
      nextParams.delete("tab");
    }
    setParams(nextParams, { replace: true });
  }

  const issuers = useQuery({
    queryKey: ["certificate-issuers"],
    queryFn: certificateIssuersApi.list,
    staleTime: 60_000,
  });

  const summary = useQuery({
    queryKey: ["certificates-summary"],
    queryFn: certificatesApi.summary,
    refetchInterval: 30_000,
  });

  const list = useQuery({
    queryKey: ["certificates", source, status, debounced, page],
    queryFn: () => certificatesApi.list({
      source: source === "all" ? undefined : source,
      status: status === "all" ? undefined : status,
      search: debounced || undefined,
      page,
      pageSize: PAGE_SIZE,
    }),
    placeholderData: keepPreviousData,
    refetchInterval: (query) => {
      const busy = query.state.data?.items?.some((item) =>
        item.status === "pending" || item.status === "issuing");
      return busy ? 5_000 : 60_000;
    },
  });

  const detail = useQuery({
    queryKey: ["certificate", detailId],
    queryFn: () => certificatesApi.get(detailId!),
    enabled: Boolean(detailId),
    refetchInterval: (query) => {
      const value = query.state.data;
      const busy = value?.status === "pending" || value?.status === "issuing"
        || value?.bindings.some((binding) => binding.status === "syncing" || binding.status === "pending");
      return busy ? 5_000 : 60_000;
    },
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["certificates"] });
    queryClient.invalidateQueries({ queryKey: ["certificates-summary"] });
    queryClient.invalidateQueries({ queryKey: ["certificate"] });
    queryClient.invalidateQueries({ queryKey: ["certificate-bindings"] });
  };

  const remove = useMutation({
    mutationFn: (id: string) => certificatesApi.remove(id),
    onSuccess: () => {
      notify("success", t("certificates.deleted"));
      setConfirmDelete(null);
      setView({ kind: "list" });
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const renew = useMutation({
    mutationFn: (id: string) => certificatesApi.renew(id),
    onSuccess: () => {
      notify("success", t("certificates.renewRequested"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const detach = useMutation({
    mutationFn: (bindingId: string) => {
      setDetachingId(bindingId);
      return certificateBindingsApi.remove(bindingId);
    },
    onSuccess: () => {
      notify("success", t("certificates.detachSaved"));
      invalidate();
    },
    onSettled: () => setDetachingId(null),
    onError: (err) => notify("error", errorMessage(err)),
  });

  if (tab === "issuers") {
    return (
      <div className="workspace-page">
        <CertificateIssuersPage
          tabs={<CertificateTabs tab={tab} showIssuers={canManageIssuers} onTab={setTab} />}
        />
      </div>
    );
  }

  return (
    <div className="workspace-page">
      {view.kind === "detail" ? (
        <>
          <CertificateTabs tab={tab} showIssuers={canManageIssuers} onTab={setTab} />
          {detail.isError ? (
            <div className="f-load-error" role="alert">
              <h2>{t("certificates.loadError")}</h2>
              <p>{t("common.loadFailed")}</p>
              <Button size="small" onClick={() => { void detail.refetch(); }}>{t("common.retry")}</Button>
            </div>
          ) : detail.data ? (
            <CertificateDetail
              key={detail.data.id}
              certificate={detail.data}
              issuerName={issuers.data?.find((issuer) => issuer.id === detail.data.acmeIssuerId)?.name}
              canWrite={canWrite}
              canManageBindings={canManageBindings}
              renewing={renew.isPending && renew.variables === detail.data.id}
              detachingId={detachingId}
              onBack={() => setView({ kind: "list" })}
              onEdit={() => setForm({ certificate: detail.data })}
              onRenew={() => renew.mutate(detail.data.id)}
              onAttach={() => setAttaching(detail.data)}
              onDelete={() => setConfirmDelete(detail.data)}
              onDetach={(bindingId) => detach.mutate(bindingId)}
            />
          ) : <DetailSkeleton label={t("common.loading")} />}
        </>
      ) : (
        <CertificatesListView
          tab={tab}
          showIssuers={canManageIssuers}
          onTab={setTab}
          canWrite={canWrite}
          summary={summary.data}
          rows={list.data?.items ?? []}
          total={list.data?.total}
          loading={list.isLoading}
          fetching={list.isFetching || summary.isFetching}
          error={list.error}
          isError={list.isError}
          search={search}
          source={source}
          status={status}
          page={page}
          onSearch={(value) => { setSearch(value); setPage(1); }}
          onSource={(value) => { setSource(value); setPage(1); }}
          onStatus={(value) => { setStatus(value); setPage(1); }}
          onPage={setPage}
          onRefresh={() => { void list.refetch(); void summary.refetch(); }}
          onCreate={() => setForm({ certificate: null })}
          onSelect={(id) => setView({ kind: "detail", id })}
        />
      )}

      {form ? (
        <CertificateFormDialog
          certificate={form.certificate}
          issuers={issuers.data ?? []}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            invalidate();
            setView({ kind: "detail", id: saved.id });
          }}
        />
      ) : null}

      {attaching ? (
        <CertificateBindingDialog
          certificate={attaching}
          onClose={() => setAttaching(null)}
          onSaved={() => {
            setAttaching(null);
            invalidate();
          }}
        />
      ) : null}

      {confirmDelete ? (
        <ConfirmDialog
          title={t("common.delete")}
          message={t("certificates.deleteConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirmDelete.id)}
          onClose={() => setConfirmDelete(null)}
        />
      ) : null}
    </div>
  );
}
