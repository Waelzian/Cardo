import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { certificateIssuersApi, certificatesApi, errorMessage } from "@/api";
import type { GatewayCertificate } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { useToast } from "@/components/ui/Toast";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { CertificateDeleteDialog } from "./CertificateDeleteDialog";
import { CertificateFormDialog } from "./CertificateFormDialog";
import { CertificateLeaf } from "./CertificateLeaf";
import { CertificatesListCard } from "./CertificatesListCard";

const PAGE_SIZE = 25;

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
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [form, setForm] = useState<{ certificate: GatewayCertificate | null } | null>(null);
  const [confirm, setConfirm] = useState<GatewayCertificate | null>(null);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");
  const canReadIssuers = hasPermission(user, "platform.settings.read");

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
    queryFn: () =>
      certificatesApi.list(scope.depId!, {
        usage: usage === "all" ? undefined : usage,
        status: status === "all" ? undefined : status,
        search: debounced || undefined,
        page,
        pageSize: PAGE_SIZE,
      }),
    enabled: Boolean(scope.depId),
    placeholderData: keepPreviousData,
    refetchInterval: (query) => {
      const items = query.state.data?.items;
      const busy = items?.some(
        (item) => item.status === "pending" || item.status === "issuing",
      );
      return busy ? 5_000 : 60_000;
    },
  });

  useEffect(() => {
    setPage(1);
    setSelectedId(null);
  }, [scope.depId, usage, status]);

  const rows = list.data?.items ?? [];

  useEffect(() => {
    if (rows.length === 0) {
      setSelectedId(null);
      return;
    }

    if (!selectedId || !rows.some((row) => row.id === selectedId)) {
      setSelectedId(rows[0].id);
    }
  }, [rows, selectedId]);

  const detail = useQuery({
    queryKey: ["gateway-certificate", selectedId],
    queryFn: () => certificatesApi.get(selectedId!),
    enabled: Boolean(selectedId),
    refetchInterval: (query) => {
      const value = query.state.data;
      return value &&
        ["pending", "issuing", "sync_pending", "sync_failed"].includes(value.status)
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
      setSelectedId(null);
      invalidate();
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

  return (
    <div className="page">
      <PageHeader
        title={t("gateway.certificates.title")}
        subtitle={t("gateway.certificates.subtitle")}
        actions={
          canReadIssuers || (canWrite && scope.depId) ? (
            <>
              {canReadIssuers ? (
                <Link className="btn" to="/identity/certificate-issuers">
                  {t("settings.certificateIssuers.title")}
                </Link>
              ) : null}
              {canWrite && scope.depId ? (
                <button
                  type="button"
                  className="btn btn-primary"
                  onClick={() => setForm({ certificate: null })}
                >
                  <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
                  {t("gateway.certificates.new")}
                </button>
              ) : null}
            </>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          {
            label: t("gateway.certificates.title"),
            value: summary.data?.total ?? list.data?.total ?? "—",
          },
          {
            label: t("gateway.certificates.usage.server"),
            value: summary.data?.server ?? "—",
          },
          {
            label: t("gateway.certificates.usage.client"),
            value: summary.data?.client ?? "—",
          },
          {
            label: t("gateway.certificates.attention"),
            value: summary.data?.attention ?? "—",
          },
        ]}
      />

      <div className="page-body">
        <CertificatesListCard
          deploymentId={scope.depId}
          rows={rows}
          total={list.data?.total ?? 0}
          loading={list.isLoading}
          selectedId={selectedId}
          onSelect={setSelectedId}
          search={search}
          onSearch={(value) => {
            setSearch(value);
            setPage(1);
          }}
          usage={usage}
          onUsage={setUsage}
          status={status}
          onStatus={setStatus}
          onRefresh={() => {
            queryClient.invalidateQueries({ queryKey: ["gateway-certificates"] });
            queryClient.invalidateQueries({ queryKey: ["gateway-certificate-summary"] });
          }}
          refreshing={list.isFetching || summary.isFetching}
          page={page}
          onPage={setPage}
        />

        {detail.data ? (
          <CertificateLeaf
            key={detail.data.id}
            certificate={detail.data}
            issuerName={
              issuers.data?.find((issuer) => issuer.id === detail.data.acmeIssuerId)?.name
            }
            canWrite={canWrite}
            canManageIssuers={canReadIssuers}
            renewing={renew.isPending && renew.variables === detail.data.id}
            onEdit={() => setForm({ certificate: detail.data })}
            onRenew={() => renew.mutate(detail.data.id)}
            onDelete={() => setConfirm(detail.data)}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{t("gateway.certificates.empty")}</h2>
            <p>{t("gateway.certificates.emptyHint")}</p>
          </aside>
        )}
      </div>

      {form && scope.depId ? (
        <CertificateFormDialog
          deploymentId={scope.depId}
          certificate={form.certificate}
          issuers={issuers.data ?? []}
          issuersLoading={issuers.isLoading}
          canReadIssuers={canReadIssuers}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            setSelectedId(saved.id);
            invalidate();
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
