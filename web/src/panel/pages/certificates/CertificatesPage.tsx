import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { useSearchParams } from "react-router-dom";
import {
  certificateBindingsApi,
  certificateIssuersApi,
  certificatesApi,
  errorMessage,
} from "@/panel/api";
import type { Certificate } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { CertificateBindingDialog } from "./CertificateBindingDialog";
import { CertificateDetail } from "./CertificateDetail";
import { CertificateFormDialog } from "./CertificateFormDialog";
import { CertificateList } from "./CertificateList";
import { CertificateIssuersPage } from "./issuers/CertificateIssuersPage";
import "../identity/shared/IdentityWorkspace.css";

const PAGE_SIZE = 25;
type Tab = "certificates" | "issuers";
type View = { kind: "list" } | { kind: "detail"; id: string };

export function CertificatesPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const queryClient = useQueryClient();
  const [params] = useSearchParams();
  const [tab, setTab] = useState<Tab>(params.get("tab") === "issuers" ? "issuers" : "certificates");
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
  const canManageIssuers = hasPermission(user, "platform.settings.read");
  const detailId = view.kind === "detail" ? view.id : null;

  const issuers = useQuery({
    queryKey: ["certificate-issuers"],
    queryFn: certificateIssuersApi.list,
    enabled: canManageIssuers,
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
        <CertificateTabs tab={tab} onTab={setTab} />
        <CertificateIssuersPage />
      </div>
    );
  }

  const rows = list.data?.items ?? [];
  const summaryItems = [
    { label: t("certificates.summary.total"), value: summary.data?.total ?? list.data?.total ?? "—" },
    { label: t("certificates.summary.attention"), value: summary.data?.attention ?? "—" },
    { label: t("certificates.summary.bindings"), value: summary.data?.bindings ?? "—" },
    { label: t("certificates.summary.bindingFailed"), value: summary.data?.bindingFailed ?? "—" },
  ];
  const statusOptions = [
    ["attention", t("certificates.status.attention")],
    ["expiring", t("certificates.status.expiring")],
    ["expired", t("certificates.status.expired")],
    ["failed", t("certificates.status.failed")],
    ["issuing", t("certificates.status.issuing")],
  ] as const;

  return (
    <div className="workspace-page">
      <CertificateTabs tab={tab} onTab={setTab} />

      {view.kind === "detail" ? (
        detail.isError ? (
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
            renewing={renew.isPending && renew.variables === detail.data.id}
            detachingId={detachingId}
            onBack={() => setView({ kind: "list" })}
            onEdit={() => setForm({ certificate: detail.data })}
            onRenew={() => renew.mutate(detail.data.id)}
            onAttach={() => setAttaching(detail.data)}
            onDelete={() => setConfirmDelete(detail.data)}
            onDetach={(bindingId) => detach.mutate(bindingId)}
          />
        ) : <DetailSkeleton label={t("common.loading")} />
      ) : (
        <>
          <WorkspaceHeading
            title={t("certificates.title")}
            description={t("certificates.subtitle")}
            actions={canWrite && (
              <Button variant="primary" onClick={() => setForm({ certificate: null })}>
                <Plus size={17} aria-hidden="true" />
                {t("certificates.new")}
              </Button>
            )}
          />

          <dl className="f-summary">
            {summaryItems.map((item) => (
              <div key={item.label}>
                <dt>{item.label}</dt>
                <dd>{item.value}</dd>
              </div>
            ))}
          </dl>

          <div className="workspace-toolbar">
            <Input
              placeholder={t("certificates.search")}
              value={search}
              onChange={(event) => { setSearch(event.target.value); setPage(1); }}
            />
            <Select
              value={source}
              onChange={(event) => { setSource(event.target.value); setPage(1); }}
            >
              <option value="all">{t("certificates.allSources")}</option>
              <option value="manual">{t("certificates.source.manual")}</option>
              <option value="acme">{t("certificates.source.acme")}</option>
            </Select>
            <Select
              value={status}
              onChange={(event) => { setStatus(event.target.value); setPage(1); }}
            >
              <option value="all">{t("certificates.allStatuses")}</option>
              {statusOptions.map(([value, label]) => (
                <option key={value} value={value}>{label}</option>
              ))}
            </Select>
            <Button
              size="small"
              variant="quiet"
              onClick={() => { void list.refetch(); void summary.refetch(); }}
              busy={list.isFetching || summary.isFetching}
            >
              {t("certificates.refresh")}
            </Button>
          </div>

          {list.isError ? (
            <div className="f-load-error" role="alert">
              <h2>{t("certificates.loadError")}</h2>
              <p>{errorMessage(list.error)}</p>
              <Button size="small" onClick={() => { void list.refetch(); }}>{t("common.retry")}</Button>
            </div>
          ) : list.isLoading ? (
            <TableSkeleton label={t("common.loading")} columns={6} rows={5} />
          ) : (
            <>
              <CertificateList rows={rows} onSelect={(id) => setView({ kind: "detail", id })} />
              <div className="f-pagination">
                <Button
                  size="small"
                  variant="quiet"
                  disabled={page <= 1}
                  onClick={() => setPage((value) => Math.max(1, value - 1))}
                >
                  {t("common.previous")}
                </Button>
                <span>{page} / {Math.max(1, Math.ceil((list.data?.total ?? 0) / PAGE_SIZE))}</span>
                <Button
                  size="small"
                  variant="quiet"
                  disabled={page * PAGE_SIZE >= (list.data?.total ?? 0)}
                  onClick={() => setPage((value) => value + 1)}
                >
                  {t("common.next")}
                </Button>
              </div>
            </>
          )}
        </>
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

function CertificateTabs({ tab, onTab }: { tab: Tab; onTab: (tab: Tab) => void }) {
  const { t } = useI18n();

  return (
    <FocusTabs
      items={[
        { key: "certificates", label: t("certificates.tabCertificates") },
        { key: "issuers", label: t("certificates.tabIssuers") },
      ]}
      value={tab}
      onChange={onTab}
      ariaLabel={t("certificates.title")}
    />
  );
}
