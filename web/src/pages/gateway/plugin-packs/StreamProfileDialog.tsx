import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus, Trash2 } from "lucide-react";
import { useEffect, useState } from "react";
import { errorMessage, streamProfileApi } from "@/api";
import type { StreamListener } from "@/api/types";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";

const empty: StreamListener = { protocol: "tcp", port: 9100, tls: false, tlsPassthrough: false };

export function StreamProfileDialog({
  deploymentId,
  deploymentName,
  canWrite,
  onClose,
}: {
  deploymentId: string;
  deploymentName: string;
  canWrite: boolean;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [listeners, setListeners] = useState<StreamListener[]>([]);
  const [loaded, setLoaded] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const profile = useQuery({
    queryKey: ["gateway-stream-profile", deploymentId],
    queryFn: () => streamProfileApi.get(deploymentId),
    refetchInterval: (query) => (query.state.data?.status === "applying" ? 2000 : false),
  });

  useEffect(() => {
    if (profile.data && !loaded) {
      setListeners(profile.data.listeners);
      setLoaded(true);
    }
  }, [profile.data, loaded]);

  const invalidate = () =>
    queryClient.invalidateQueries({ queryKey: ["gateway-stream-profile", deploymentId] });

  const save = useMutation({
    mutationFn: () => streamProfileApi.update(deploymentId, listeners, profile.data?.version ?? null),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.streamSaved"));
      setError(null);
      invalidate();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const apply = useMutation({
    mutationFn: () => streamProfileApi.apply(deploymentId),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.streamApplying"));
      invalidate();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const rollback = useMutation({
    mutationFn: () => streamProfileApi.rollback(deploymentId),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.streamRollbackRequested"));
      invalidate();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const importActual = useMutation({
    mutationFn: () => streamProfileApi.import(deploymentId),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.streamImported"));
      setLoaded(false);
      invalidate();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const update = (index: number, patch: Partial<StreamListener>) =>
    setListeners((current) =>
      current.map((item, position) => (position === index ? { ...item, ...patch } : item)));

  return (
    <Modal
      title={t("gateway.pluginPacks.streamTitle", { name: deploymentName })}
      onClose={onClose}
      footer={
        <button type="button" className="btn" onClick={onClose}>
          {t("common.close")}
        </button>
      }
    >
      <p className="hint">{t("gateway.pluginPacks.streamHint")}</p>

      {error ? <div className="notice notice--error">{error}</div> : null}

      <div className="form-actions" style={{ marginBottom: 12 }}>
        <span className="tag">
          {t(`gateway.pluginPacks.streamStatus.${profile.data?.status ?? "draft"}` as MessageKey)}
        </span>
        <span className="hint tnum">
          revision {profile.data?.revision ?? 0}
          {profile.data?.appliedRevision ? ` · applied ${profile.data.appliedRevision}` : ""}
        </span>
        {profile.data?.lastError ? <span className="hint">{profile.data.lastError}</span> : null}
      </div>

      {profile.isLoading ? (
        <div className="loading-block"><span className="spinner" aria-hidden="true" />{t("common.loading")}</div>
      ) : (
        <div className="table-scroll">
          <table className="data-table">
            <thead>
              <tr>
                <th>{t("gateway.pluginPacks.streamProtocol")}</th>
                <th>{t("gateway.pluginPacks.streamPort")}</th>
                <th>{t("gateway.pluginPacks.streamTls")}</th>
                <th>{t("gateway.pluginPacks.streamPassthrough")}</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {listeners.map((listener, index) => (
                <tr key={`${listener.protocol}-${listener.port}-${index}`}>
                  <td>
                    <select
                      value={listener.protocol}
                      disabled={!canWrite}
                      onChange={(event) =>
                        update(index, {
                          protocol: event.target.value as StreamListener["protocol"],
                          tls: false,
                          tlsPassthrough: false,
                        })}
                    >
                      <option value="tcp">TCP</option>
                      <option value="udp">UDP</option>
                    </select>
                  </td>
                  <td>
                    <input
                      className="tnum"
                      type="number"
                      min={1}
                      max={65535}
                      value={listener.port}
                      disabled={!canWrite}
                      onChange={(event) => update(index, { port: Number(event.target.value) })}
                    />
                  </td>
                  <td>
                    <input
                      type="checkbox"
                      checked={listener.tls}
                      disabled={!canWrite || listener.protocol === "udp"}
                      onChange={(event) => update(index, { tls: event.target.checked })}
                    />
                  </td>
                  <td>
                    <input
                      type="checkbox"
                      checked={listener.tlsPassthrough}
                      disabled={!canWrite || listener.protocol === "udp"}
                      onChange={(event) => update(index, { tlsPassthrough: event.target.checked })}
                    />
                  </td>
                  <td className="cell-action">
                    {canWrite ? (
                      <button
                        type="button"
                        className="btn btn-small btn-quiet"
                        onClick={() => setListeners((current) => current.filter((_, i) => i !== index))}
                      >
                        <Trash2 size={13} strokeWidth={1.5} aria-hidden="true" />
                      </button>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {canWrite ? (
        <div className="form-actions" style={{ marginTop: 12 }}>
          <button type="button" className="btn btn-small" onClick={() => setListeners((current) => [...current, { ...empty }])}>
            <Plus size={13} strokeWidth={1.5} aria-hidden="true" />
            {t("gateway.pluginPacks.streamAdd")}
          </button>
          <button type="button" className="btn btn-small" disabled={save.isPending} onClick={() => save.mutate()}>
            {save.isPending ? t("common.saving") : t("common.save")}
          </button>
          <button
            type="button"
            className="btn btn-primary btn-small"
            disabled={apply.isPending || profile.data?.revision === 0}
            onClick={() => apply.mutate()}
          >
            {apply.isPending ? t("gateway.pluginPacks.streamApplying") : t("gateway.pluginPacks.streamApply")}
          </button>
          <button
            type="button"
            className="btn btn-small btn-quiet"
            disabled={rollback.isPending}
            onClick={() => rollback.mutate()}
          >
            {t("gateway.pluginPacks.streamRollback")}
          </button>
          <button
            type="button"
            className="btn btn-small btn-quiet"
            disabled={importActual.isPending}
            onClick={() => importActual.mutate()}
          >
            {t("gateway.pluginPacks.streamImport")}
          </button>
          <a className="btn btn-small" href={streamProfileApi.bundleUrl(deploymentId)}>
            {t("gateway.pluginPacks.streamBundle")}
          </a>
        </div>
      ) : null}
    </Modal>
  );
}
