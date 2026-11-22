import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import type { GatewayConsumer, GatewayConsumerGroup } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { Pagination } from "@/components/layout/Pagination";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { Tabs } from "@/components/layout/Tabs";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { ConsumerFormDialog } from "./ConsumerFormDialog";
import { ConsumerGroupFormDialog } from "./ConsumerGroupFormDialog";
import { ConsumerGroupLeaf } from "./ConsumerGroupLeaf";
import { ConsumerGroupsTable } from "./ConsumerGroupsTable";
import { ConsumerLeaf } from "./ConsumerLeaf";
import { ConsumersTable } from "./ConsumersTable";
import { CredentialsDialog } from "./CredentialsDialog";
import {
  useConsumersData,
  type ConsumerDeleteTarget,
  type ConsumersTab,
} from "./useConsumersData";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";

const PAGE_SIZE = 25;

export function ConsumersPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const [tab, setTab] = useState<ConsumersTab>("consumers");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [consumerForm, setConsumerForm] = useState<{ consumer: GatewayConsumer | null } | null>(null);
  const [groupForm, setGroupForm] = useState<{ group: GatewayConsumerGroup | null } | null>(null);
  const [credentialsFor, setCredentialsFor] = useState<GatewayConsumer | null>(null);
  const [confirm, setConfirm] = useState<ConsumerDeleteTarget | null>(null);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");

  const data = useConsumersData({
    deploymentId: scope.depId,
    tab,
    search: debounced,
    page,
    onRemoved: (kind) => {
      notify(
        "success",
        t(kind === "consumer" ? "gateway.consumers.deleted" : "gateway.consumers.groupDeleted"),
      );
      setConfirm(null);
    },
    onError: (message) => notify("error", message),
  });

  useEffect(() => {
    setPage(1);
    setSearch("");
  }, [scope.depId, tab]);

  const activeRows = tab === "consumers" ? data.consumerRows : data.groupRows;
  const total = tab === "consumers" ? data.consumerTotal : data.groupTotal;
  const disabled = activeRows.filter((row) => !row.enabled).length;

  return (
    <div className="page">
      <PageHeader
        title={t("gateway.consumers.title")}
        subtitle={t("gateway.consumers.subtitle")}
        actions={
          canWrite && scope.depId ? (
            <button
              type="button"
              className="btn btn-primary"
              onClick={() =>
                tab === "consumers"
                  ? setConsumerForm({ consumer: null })
                  : setGroupForm({ group: null })
              }
            >
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t(tab === "consumers" ? "gateway.consumers.new" : "gateway.consumers.newGroup")}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("gateway.consumers.title"), value: data.consumerCount },
          { label: t("gateway.consumers.groups"), value: data.groupCount },
          { label: t("gateway.consumers.recordsOnPage"), value: activeRows.length },
          { label: t("status.disabled"), value: disabled },
        ]}
      />

      <Tabs
        value={tab}
        onChange={setTab}
        ariaLabel={t("gateway.consumers.title")}
        items={[
          { key: "consumers", label: t("gateway.consumers.tabConsumers"), count: data.consumerCount },
          { key: "groups", label: t("gateway.consumers.tabGroups"), count: data.groupCount },
        ]}
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("gateway.consumers.title")}>
          {!scope.depId ? (
            <GatewayScopeEmpty />
          ) : (
            <>
              <div className="table-toolbar">
                <label className="field field-search">
                  <span className="sr-only">{t("common.search")}</span>
                  <input
                    type="search"
                    value={search}
                    onChange={(event) => {
                      setSearch(event.target.value);
                      setPage(1);
                    }}
                    placeholder={t("common.search")}
                  />
                </label>
                <span className="toolbar-count tnum">
                  {total} {t(tab === "consumers" ? "gateway.consumers.title" : "gateway.consumers.groups")}
                </span>
              </div>

              {tab === "consumers" ? (
                <ConsumersTable
                  rows={data.consumerRows}
                  selectedId={data.consumerId}
                  onSelect={data.setConsumerId}
                />
              ) : (
                <ConsumerGroupsTable
                  rows={data.groupRows}
                  selectedId={data.groupId}
                  onSelect={data.setGroupId}
                />
              )}

              <footer className="list-foot">
                <span className="tnum">
                  {t("common.total")} {total}
                </span>
                <Pagination page={page} pageSize={PAGE_SIZE} total={total} onPage={setPage} />
              </footer>
            </>
          )}
        </section>

        {tab === "consumers" && data.consumerDetail.data ? (
          <ConsumerLeaf
            key={data.consumerDetail.data.id}
            consumer={data.consumerDetail.data}
            canWrite={canWrite}
            onEdit={() => setConsumerForm({ consumer: data.consumerDetail.data! })}
            onCredentials={() => setCredentialsFor(data.consumerDetail.data!)}
            onDelete={() =>
              setConfirm({ kind: "consumer", consumer: data.consumerDetail.data! })
            }
          />
        ) : tab === "groups" && data.groupDetail.data ? (
          <ConsumerGroupLeaf
            key={data.groupDetail.data.id}
            group={data.groupDetail.data}
            canWrite={canWrite}
            onEdit={() => setGroupForm({ group: data.groupDetail.data! })}
            onDelete={() => setConfirm({ kind: "group", group: data.groupDetail.data! })}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{t("gateway.consumers.empty")}</h2>
            <p>{t("gateway.consumers.emptyHint")}</p>
          </aside>
        )}
      </div>

      {consumerForm && scope.depId ? (
        <ConsumerFormDialog
          deploymentId={scope.depId}
          consumer={consumerForm.consumer}
          groups={data.groupOptions}
          onClose={() => setConsumerForm(null)}
          onSaved={(saved) => {
            setConsumerForm(null);
            data.setConsumerId(saved.id);
            data.invalidate();
          }}
        />
      ) : null}

      {groupForm && scope.depId ? (
        <ConsumerGroupFormDialog
          deploymentId={scope.depId}
          group={groupForm.group}
          onClose={() => setGroupForm(null)}
          onSaved={(saved) => {
            setGroupForm(null);
            data.setGroupId(saved.id);
            data.invalidate();
          }}
        />
      ) : null}

      {credentialsFor ? (
        <CredentialsDialog
          consumer={credentialsFor}
          canWrite={canWrite}
          onClose={() => {
            setCredentialsFor(null);
            data.invalidate();
          }}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={t("common.delete")}
          message={t(
            confirm.kind === "consumer"
              ? "gateway.consumers.deleteConfirm"
              : "gateway.consumers.groupDeleteConfirm",
          )}
          busy={data.remove.isPending}
          onConfirm={() => data.remove.mutate(confirm)}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </div>
  );
}
