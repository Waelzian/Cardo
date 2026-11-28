import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/api";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

const KINDS = [
  "",
  "upstream",
  "route",
  "stream_route",
  "ssl",
  "consumer",
  "credential",
  "consumer_group",
  "global_rule",
  "plugin_metadata",
  "service",
  "plugin_config",
  "proto",
];

/** 只读资源浏览器：观测值与受管期望值并列，密钥已在服务端脱敏。 */
export function ResourceBrowserDialog({
  deploymentId,
  canWrite,
  onClose,
}: {
  deploymentId: string;
  canWrite: boolean;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [kind, setKind] = useState("");
  const [search, setSearch] = useState("");
  const [selected, setSelected] = useState<{ kind: string; resourceId: string } | null>(null);

  const list = useQuery({
    queryKey: ["gateway-resources", deploymentId, kind, search],
    queryFn: () =>
      deploymentsApi.resources(deploymentId, {
        pageSize: 100,
        kind: kind || undefined,
        search: search || undefined,
      }),
  });

  const detail = useQuery({
    queryKey: ["gateway-resource", deploymentId, selected?.kind, selected?.resourceId],
    queryFn: () => deploymentsApi.resource(deploymentId, selected!.kind, selected!.resourceId),
    enabled: Boolean(selected),
  });

  const refresh = useMutation({
    mutationFn: () => deploymentsApi.refreshResources(deploymentId),
    onSuccess: (result) => {
      notify("success", `${t("gateway.resources.refreshed")} ${result.count}`);
      queryClient.invalidateQueries({ queryKey: ["gateway-resources", deploymentId] });
      setSelected(null);
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  return (
    <Modal
      title={t("gateway.resources.title")}
      description={t("gateway.resources.hint")}
      onClose={onClose}
      wide
      footer={
        <>
          {canWrite ? (
            <button
              type="button"
              className="btn"
              onClick={() => refresh.mutate()}
              disabled={refresh.isPending}
            >
              {refresh.isPending ? t("gateway.resources.refreshing") : t("gateway.resources.refresh")}
            </button>
          ) : null}
          <button type="button" className="btn btn-primary" onClick={onClose}>
            {t("common.close")}
          </button>
        </>
      }
    >
      <div className="form-grid form-grid--single">
        <div className="toolbar">
          <select value={kind} onChange={(event) => setKind(event.target.value)} aria-label={t("gateway.resources.kind")}>
            {KINDS.map((value) => (
              <option key={value || "all"} value={value}>
                {value || t("gateway.resources.allKinds")}
              </option>
            ))}
          </select>
          <input
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            placeholder={t("gateway.resources.search")}
            aria-label={t("gateway.resources.search")}
          />
          <span className="hint tnum">
            {t("common.total")} {list.data?.total ?? 0}
          </span>
        </div>

        <div className="table-scroll">
          <table className="data-table">
            <thead>
              <tr>
                <th scope="col">{t("gateway.resources.kind")}</th>
                <th scope="col">{t("gateway.resources.resourceId")}</th>
                <th scope="col">{t("gateway.resources.name")}</th>
                <th scope="col">{t("gateway.resources.type")}</th>
              </tr>
            </thead>
            <tbody>
              {(list.data?.items ?? []).map((row) => {
                const active =
                  selected?.kind === row.kind && selected?.resourceId === row.resourceId;

                return (
                  <tr
                    key={`${row.kind}:${row.resourceId}`}
                    className={`is-clickable${active ? " is-selected" : ""}`}
                    onClick={() => setSelected({ kind: row.kind, resourceId: row.resourceId })}
                  >
                    <td className="tnum">{row.kind}</td>
                    <td className="tnum">{row.resourceId.slice(0, 24)}</td>
                    <td>{row.name ?? "—"}</td>
                    <td>{row.managed ? t("gateway.resources.managed") : t("gateway.resources.external")}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>

        {list.data && list.data.items.length === 0 ? (
          <p className="hint">{t("gateway.resources.empty")}</p>
        ) : null}

        {selected && detail.data ? (
          <>
            <h3>
              {selected.kind} · {selected.resourceId}
            </h3>
            <p className="hint">
              {detail.data.managed
                ? t("gateway.resources.managedHint")
                : t("gateway.resources.externalHint")}
            </p>
            <h4>{t("gateway.resources.observed")}</h4>
            <pre className="native-body">{JSON.stringify(detail.data.observed, null, 2)}</pre>
            {detail.data.expected === null ? null : (
              <>
                <h4>{t("gateway.resources.expected")}</h4>
                <pre className="native-body">{JSON.stringify(detail.data.expected, null, 2)}</pre>
              </>
            )}
          </>
        ) : null}
      </div>
    </Modal>
  );
}
