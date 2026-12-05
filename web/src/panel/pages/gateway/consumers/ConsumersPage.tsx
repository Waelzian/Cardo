import { useEffect, useLayoutEffect, useRef, useState } from "react";
import type { GatewayConsumer, GatewayConsumerGroup } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton, SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { ConsumerDetailView } from "./ConsumerDetailView";
import { ConsumerFormDialog } from "./ConsumerFormDialog";
import { ConsumerGroupDetailView } from "./ConsumerGroupDetailView";
import { ConsumerGroupFormDialog } from "./ConsumerGroupFormDialog";
import { ConsumersListView } from "./ConsumersListView";
import { CredentialsDialog } from "./CredentialsDialog";
import { useConsumersData, type ConsumerDeleteTarget, type ConsumersTab } from "./useConsumersData";
import "../../identity/shared/IdentityWorkspace.css";

const PAGE_SIZE = 25;
type View = { kind: "list" } | { kind: "detail" };

export function ConsumersPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const [tab, setTab] = useState<ConsumersTab>("consumers");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [view, setView] = useState<View>({ kind: "list" });
  const [consumerForm, setConsumerForm] = useState<{ consumer: GatewayConsumer | null } | null>(null);
  const [groupForm, setGroupForm] = useState<{ group: GatewayConsumerGroup | null } | null>(null);
  const [credentialsFor, setCredentialsFor] = useState<GatewayConsumer | null>(null);
  const [confirm, setConfirm] = useState<ConsumerDeleteTarget | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");

  const data = useConsumersData({
    deploymentId: scope.depId,
    tab,
    search: debounced,
    page,
    onRemoved: (kind) => {
      notify("success", t(kind === "consumer" ? "gateway.consumers.deleted" : "gateway.consumers.groupDeleted"));
      setConfirm(null);
    },
    onError: (message) => notify("error", message),
  });

  useEffect(() => {
    setPage(1);
    setSearch("");
  }, [scope.depId, tab]);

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

  function openConsumer(id: string) {
    data.setConsumerId(id);
    move({ kind: "detail" });
  }

  function openGroup(id: string) {
    data.setGroupId(id);
    move({ kind: "detail" });
  }

  function changeTab(next: ConsumersTab) {
    setTab(next);
    move({ kind: "list" });
  }

  if (!scope.depId) {
    return (
      <div className="workspace-page">
        <WorkspaceHeading title={t("gateway.consumers.title")} description={t("gateway.consumers.subtitle")} />
        {scope.loading ? <SummarySkeleton label={t("common.loading")} cells={2} /> : <GatewayScopeEmpty />}
      </div>
    );
  }

  const activeRows = tab === "consumers" ? data.consumerRows : data.groupRows;
  const total = tab === "consumers" ? data.consumerTotal : data.groupTotal;
  const disabled = activeRows.filter((row) => !row.enabled).length;
  const summary = [
    { label: t("gateway.consumers.title"), value: data.consumerCount },
    { label: t("gateway.consumers.groups"), value: data.groupCount },
    { label: t("gateway.consumers.recordsOnPage"), value: activeRows.length },
    { label: t("status.disabled"), value: disabled },
  ];
  const tabs = [
    { key: "consumers" as const, label: t("gateway.consumers.tabConsumers"), count: data.consumerCount },
    { key: "groups" as const, label: t("gateway.consumers.tabGroups"), count: data.groupCount },
  ];

  return (
    <div className="workspace-page" ref={pane} tabIndex={-1}>
      {view.kind === "detail" ? (
        tab === "consumers" ? (
          data.consumerDetail.isError ? (
            <div className="f-load-error" role="alert">
              <h2>{t("gateway.consumers.loadError")}</h2>
              <p>{t("common.loadFailed")}</p>
              <Button size="small" onClick={() => { void data.consumerDetail.refetch(); }}>{t("common.retry")}</Button>
            </div>
          ) : data.consumerDetail.data ? (
            <ConsumerDetailView
              consumer={data.consumerDetail.data}
              canWrite={canWrite}
              onBack={() => move({ kind: "list" })}
              onEdit={() => setConsumerForm({ consumer: data.consumerDetail.data! })}
              onCredentials={() => setCredentialsFor(data.consumerDetail.data!)}
              onDelete={() => setConfirm({ kind: "consumer", consumer: data.consumerDetail.data! })}
            />
          ) : <DetailSkeleton label={t("common.loading")} />
        ) : data.groupDetail.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("gateway.consumers.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={() => { void data.groupDetail.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : data.groupDetail.data ? (
          <ConsumerGroupDetailView
            group={data.groupDetail.data}
            canWrite={canWrite}
            onBack={() => move({ kind: "list" })}
            onEdit={() => setGroupForm({ group: data.groupDetail.data! })}
            onDelete={() => setConfirm({ kind: "group", group: data.groupDetail.data! })}
          />
        ) : <DetailSkeleton label={t("common.loading")} />
      ) : data.listLoading ? (
        <TableSkeleton label={t("common.loading")} columns={5} />
      ) : data.listError ? (
        <div className="f-load-error" role="alert">
          <h2>{t("gateway.consumers.loadError")}</h2>
          <p>{t("common.loadFailed")}</p>
          <Button size="small" onClick={data.refetchList}>{t("common.retry")}</Button>
        </div>
      ) : (
        <ConsumersListView
          canWrite={canWrite}
          summary={summary}
          tabs={tabs}
          tab={tab}
          onTab={changeTab}
          search={search}
          onSearch={(value) => { setSearch(value); setPage(1); }}
          total={total}
          consumers={data.consumerRows}
          groups={data.groupRows}
          onNew={() => tab === "consumers"
            ? setConsumerForm({ consumer: null })
            : setGroupForm({ group: null })}
          onOpenConsumer={openConsumer}
          onOpenGroup={openGroup}
          page={page}
          onPage={setPage}
          pageSize={PAGE_SIZE}
        />
      )}

      {consumerForm ? (
        <ConsumerFormDialog
          deploymentId={scope.depId}
          consumer={consumerForm.consumer}
          groups={data.groupOptions}
          onClose={() => setConsumerForm(null)}
          onSaved={(saved) => {
            setConsumerForm(null);
            data.setConsumerId(saved.id);
            data.invalidate();
            setTab("consumers");
            move({ kind: "detail" });
          }}
        />
      ) : null}

      {groupForm ? (
        <ConsumerGroupFormDialog
          deploymentId={scope.depId}
          group={groupForm.group}
          onClose={() => setGroupForm(null)}
          onSaved={(saved) => {
            setGroupForm(null);
            data.setGroupId(saved.id);
            data.invalidate();
            setTab("groups");
            move({ kind: "detail" });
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
          message={t(confirm.kind === "consumer"
            ? "gateway.consumers.deleteConfirm"
            : "gateway.consumers.groupDeleteConfirm")}
          busy={data.remove.isPending}
          onConfirm={() => data.remove.mutate(confirm, {
            onSuccess: () => { if (view.kind === "detail") move({ kind: "list" }); },
          })}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </div>
  );
}
