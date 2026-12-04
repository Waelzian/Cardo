import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLayoutEffect, useRef, useState } from "react";
import { certificateIssuersApi, certificatesApi, errorMessage } from "@/panel/api";
import type { GatewayCertificate } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { DetailSkeleton, SummarySkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { CertificateDeleteDialog } from "./CertificateDeleteDialog";
import { CertificateDetailView } from "./CertificateDetailView";
import { CertificateFormDialog } from "./CertificateFormDialog";
import { CertificatesListView } from "./CertificatesListView";
import "../../identity/shared/IdentityWorkspace.css";

const PAGE_SIZE = 25;
type View = { kind: "list" } | { kind: "detail"; id: string };

export function CertificatesPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [search, setSearch] = useState("");
  const [usage, setUsage] = useState("all");
  const [status, setStatus] = useState("all");
  const [page, setPage] = useState(1);
  const [view, setView] = useState<View>({ kind: "list" });
  const [form, setForm] = useState<{ certificate: GatewayCertificate | null } | null>(null);
  const [confirm, setConfirm] = useState<GatewayCertificate | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");
  const canReadIssuers = hasPermission(user, "platform.settings.read");
  const certificatePushEnabled =
    scope.deployments.find((item) => item.id === scope.depId)?.certificatePushEnabled ?? true;

  const issuers = useQuery({
    queryKey: ["certificate-issuers"],
    queryFn: certificateIssuersApi.list,
    enabled: canReadIssuers,
    staleTime: 60_000,
  });
  const summary = useQuery({
    queryKey: ["gateway-certificate-summary", scope.depId],
    queryFn: () => certificatesApi.summary(scope.depId!),
    enabled: Boolean(scope.depId),
    refetchInterval: 30_000,
  });
  const list = useQuery({
    queryKey: ["gateway-certificates", scope.depId, usage, status, debounced, page],
    queryFn: () => certificatesApi.list(scope.depId!, {
      usage: usage === "all" ? undefined : usage,
      status: status === "all" ? undefined : status,
      search: debounced || undefined,
      page,
      pageSize: PAGE_SIZE,
    }),
    enabled: Boolean(scope.depId),
    placeholderData: keepPreviousData,
    refetchInterval: (query) => {
      const busy = query.state.data?.items?.some((item) =>
        item.status === "pending" || item.status === "issuing");
      return busy ? 5_000 : 60_000;
    },
  });

  const detailId = view.kind === "detail" ? view.id : null;
  const detail = useQuery({
    queryKey: ["gateway-certificate", detailId],
    queryFn: () => certificatesApi.get(detailId!),
    enabled: Boolean(detailId),
    refetchInterval: (query) => {
      const value = query.state.data;
      return value && ["pending", "issuing", "sync_pending", "sync_failed"].includes(value.status)
        ? 5_000
        : 60_000;
    },
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-certificates"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-certificate"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-certificate-summary"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
  };

  const remove = useMutation({
    mutationFn: (id: string) => certificatesApi.remove(id),
    onSuccess: () => {
      notify("success", t("gateway.certificates.deleted"));
      setConfirm(null);
      invalidate();
      if (view.kind === "detail") move({ kind: "list" });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const renew = useMutation({
    mutationFn: (id: string) => certificatesApi.renew(id),
    onSuccess: () => {
      notify("success", t("gateway.certificates.renewRequested"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  useLayoutEffect(() => {
    if (!moveFocus.current || !pane.current) return;
    moveFocus.current = false;
    const main = pane.current.closest("main");
    if (main) main.scrollTop = view.kind === "list" ? listScroll.current : 0;
    pane.current.focus({ preventScroll: true });
  }, [view]);

  function move(next: View) {
    const main = pane.current?.closest("main");
    if (view.kind === "list" && next.kind !== "list") listScroll.current = main?.scrollTop ?? 0;
    moveFocus.current = true;
    setView(next);
  }

  function changeFilter(setter: (value: string) => void, value: string) {
    setter(value);
    setPage(1);
    setView({ kind: "list" });
  }

  if (!scope.depId) {
    return (
      <div className="identity-workspace">
        <WorkspaceHeading title={t("gateway.certificates.title")} description={t("gateway.certificates.subtitle")} />
        {scope.loading ? <SummarySkeleton label={t("common.loading")} cells={2} /> : <GatewayScopeEmpty />}
      </div>
    );
  }

  const rows = list.data?.items ?? [];
  const summaryItems = [
    { label: t("gateway.certificates.title"), value: summary.data?.total ?? list.data?.total ?? "—" },
    { label: t("gateway.certificates.usage.server"), value: summary.data?.server ?? "—" },
    { label: t("gateway.certificates.usage.client"), value: summary.data?.client ?? "—" },
    { label: t("gateway.certificates.attention"), value: summary.data?.attention ?? "—" },
  ];
  const statusOptions: [string, string][] = [
    ["attention", t("gateway.certificates.attention")],
    ["expiring", t("gateway.certificates.status.expiring")],
    ["expired", t("gateway.certificates.status.expired")],
    ["failed", t("gateway.certificates.status.failed")],
    ["sync_pending", t("gateway.certificates.status.syncPending")],
    ["sync_failed", t("gateway.certificates.status.syncFailed")],
    ["issuing", t("gateway.certificates.status.issuing")],
  ];

  return (
    <div className="identity-workspace" ref={pane} tabIndex={-1}>
      {view.kind === "detail" ? (
        detail.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("gateway.certificates.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={() => { void detail.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : detail.data ? (
          <CertificateDetailView
            key={detail.data.id}
            certificate={detail.data}
            issuerName={issuers.data?.find((issuer) => issuer.id === detail.data.acmeIssuerId)?.name}
            canWrite={canWrite}
            canManageIssuers={canReadIssuers}
            canRenew={certificatePushEnabled}
            renewing={renew.isPending && renew.variables === detail.data.id}
            onBack={() => move({ kind: "list" })}
            onEdit={() => setForm({ certificate: detail.data })}
            onRenew={() => renew.mutate(detail.data.id)}
            onDelete={() => setConfirm(detail.data)}
          />
        ) : <DetailSkeleton label={t("common.loading")} />
      ) : (
        <CertificatesListView
          canWrite={canWrite}
          canReadIssuers={canReadIssuers}
          summary={summaryItems}
          search={search}
          usage={usage}
          status={status}
          statusOptions={statusOptions}
          onSearch={(value) => changeFilter(setSearch, value)}
          onUsage={(value) => changeFilter(setUsage, value)}
          onStatus={(value) => changeFilter(setStatus, value)}
          refreshing={list.isFetching || summary.isFetching}
          onRefresh={() => {
            queryClient.invalidateQueries({ queryKey: ["gateway-certificates"] });
            queryClient.invalidateQueries({ queryKey: ["gateway-certificate-summary"] });
          }}
          total={list.data?.total ?? 0}
          rows={rows}
          error={list.isError}
          loading={list.isLoading}
          onRetry={() => { void list.refetch(); }}
          onSelect={(id) => move({ kind: "detail", id })}
          onNew={() => setForm({ certificate: null })}
          page={page}
          onPage={setPage}
          pageSize={PAGE_SIZE}
          notice={certificatePushEnabled ? null : t("gateway.certificates.pushDisabled")}
        />
      )}

      {form ? (
        <CertificateFormDialog
          deploymentId={scope.depId}
          certificate={form.certificate}
          issuers={issuers.data ?? []}
          issuersLoading={issuers.isLoading}
          canReadIssuers={canReadIssuers}
          certificatePushEnabled={certificatePushEnabled}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            invalidate();
            move({ kind: "detail", id: saved.id });
          }}
        />
      ) : null}

      {confirm ? (
        <CertificateDeleteDialog
          certificate={confirm}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirm.id)}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </div>
  );
}
