import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/panel/api";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
            <Button
              variant="secondary"
              busy={refresh.isPending}
              onClick={() => refresh.mutate()}
            >
              {refresh.isPending ? t("gateway.resources.refreshing") : t("gateway.resources.refresh")}
            </Button>
          ) : null}
          <Button onClick={onClose}>{t("common.close")}</Button>
        </>
      }
    >
      <div className="f-stack">
        <div className="f-dialog-actions">
          <Select
            aria-label={t("gateway.resources.kind")}
            value={kind}
            onChange={(event) => setKind(event.target.value)}
          >
            {KINDS.map((value) => (
              <option key={value || "all"} value={value}>
                {value || t("gateway.resources.allKinds")}
              </option>
            ))}
          </Select>
          <Input
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            placeholder={t("gateway.resources.search")}
            aria-label={t("gateway.resources.search")}
          />
          <span className="f-field__hint">
            {t("common.total")} {list.data?.total ?? 0}
          </span>
        </div>

        {list.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={4} rows={4} />
        ) : list.isError ? (
          <p className="f-notice f-notice--danger" role="alert">{errorMessage(list.error)}</p>
        ) : (
          <div className="f-resource-scroll">
            <table className="f-resource-table">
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
                    <tr key={`${row.kind}:${row.resourceId}`}>
                      <td>{row.kind}</td>
                      <td>
                        <button
                          type="button"
                          className="f-record-link"
                          aria-current={active ? "true" : undefined}
                          onClick={() => setSelected({ kind: row.kind, resourceId: row.resourceId })}
                        >
                          {row.resourceId.slice(0, 24)}
                        </button>
                      </td>
                      <td>{row.name ?? "—"}</td>
                      <td>{row.managed ? t("gateway.resources.managed") : t("gateway.resources.external")}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}

        {list.data && list.data.items.length === 0 ? (
          <p className="f-field__hint">{t("gateway.resources.empty")}</p>
        ) : null}

        {selected ? (
          detail.isLoading ? (
            <TableSkeleton label={t("common.loading")} columns={3} rows={3} />
          ) : detail.isError ? (
            <p className="f-notice f-notice--danger" role="alert">{errorMessage(detail.error)}</p>
          ) : detail.data ? (
            <section className="f-dialog-section">
              <h3>
                {selected.kind} · {selected.resourceId}
              </h3>
              <p className="f-field__hint">
                {detail.data.managed
                  ? t("gateway.resources.managedHint")
                  : t("gateway.resources.externalHint")}
              </p>
              <h4>{t("gateway.resources.observed")}</h4>
              <pre className="f-code-block">{JSON.stringify(detail.data.observed, null, 2)}</pre>
              {detail.data.expected === null ? null : (
                <>
                  <h4>{t("gateway.resources.expected")}</h4>
                  <pre className="f-code-block">{JSON.stringify(detail.data.expected, null, 2)}</pre>
                </>
              )}
            </section>
          ) : null
        ) : null}
      </div>
    </Modal>
  );
}
