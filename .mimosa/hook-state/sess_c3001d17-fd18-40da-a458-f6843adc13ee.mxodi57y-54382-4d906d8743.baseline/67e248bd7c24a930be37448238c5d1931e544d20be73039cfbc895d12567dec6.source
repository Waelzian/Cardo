import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus, Trash2 } from "lucide-react";
import { useEffect, useState } from "react";
import { errorMessage, streamProfileApi } from "@/panel/api";
import type { StreamListener } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { ActionWithReason } from "@/shared/components/ui/ActionWithReason";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, Input, Select } from "@/shared/components/ui/FormControls";
import { FormSkeleton, StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { useStreamCapabilityReason } from "./useStreamCapabilityReason";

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
  const streamReason = useStreamCapabilityReason(deploymentId, t);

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
      footer={<Button variant="secondary" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("gateway.pluginPacks.streamHint")}</p>

        {error ? <p className="f-notice f-notice--danger" role="alert">{error}</p> : null}

        <div className="f-dialog-actions">
          <StatusBadge tone={profile.data?.status === "applied" ? "success" : "neutral"}>
            {t(`gateway.pluginPacks.streamStatus.${profile.data?.status ?? "draft"}` as MessageKey)}
          </StatusBadge>
          <span className="f-field__hint">
            revision {profile.data?.revision ?? 0}
            {profile.data?.appliedRevision ? ` · applied ${profile.data.appliedRevision}` : ""}
          </span>
          {profile.data?.lastError ? <span className="f-field__hint">{profile.data.lastError}</span> : null}
        </div>

        {profile.isLoading ? (
          <FormSkeleton label={t("common.loading")} fields={3} />
        ) : listeners.length === 0 ? (
          <p className="f-field__hint">{t("gateway.pluginPacks.streamAdd")}</p>
        ) : (
          <div className="f-resource-scroll">
            <table className="f-resource-table">
              <thead>
                <tr>
                  <th scope="col">{t("gateway.pluginPacks.streamProtocol")}</th>
                  <th scope="col">{t("gateway.pluginPacks.streamPort")}</th>
                  <th scope="col">{t("gateway.pluginPacks.streamTls")}</th>
                  <th scope="col">{t("gateway.pluginPacks.streamPassthrough")}</th>
                  <th scope="col"><span className="sr-only">{t("common.actions")}</span></th>
                </tr>
              </thead>
              <tbody>
                {listeners.map((listener, index) => (
                  <tr key={`${listener.protocol}-${listener.port}-${index}`}>
                    <td>
                      <Select
                        aria-label={t("gateway.pluginPacks.streamProtocol")}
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
                      </Select>
                    </td>
                    <td>
                      <Input
                        aria-label={t("gateway.pluginPacks.streamPort")}
                        type="number"
                        min={1}
                        max={65535}
                        value={listener.port}
                        disabled={!canWrite}
                        onChange={(event) => update(index, { port: Number(event.target.value) })}
                      />
                    </td>
                    <td>
                      <Checkbox
                        aria-label={t("gateway.pluginPacks.streamTls")}
                        checked={listener.tls}
                        disabled={!canWrite || listener.protocol === "udp"}
                        onChange={(event) => update(index, { tls: event.target.checked })}
                      />
                    </td>
                    <td>
                      <Checkbox
                        aria-label={t("gateway.pluginPacks.streamPassthrough")}
                        checked={listener.tlsPassthrough}
                        disabled={!canWrite || listener.protocol === "udp"}
                        onChange={(event) => update(index, { tlsPassthrough: event.target.checked })}
                      />
                    </td>
                    <td>
                      {canWrite ? (
                        <Button
                          size="small"
                          variant="quiet"
                          aria-label={t("common.remove")}
                          onClick={() => setListeners((current) => current.filter((_, i) => i !== index))}
                        >
                          <Trash2 size={13} strokeWidth={1.5} aria-hidden="true" />
                        </Button>
                      ) : null}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        {canWrite ? (
          <div className="f-dialog-actions">
            <Button
              size="small"
              variant="secondary"
              onClick={() => setListeners((current) => [...current, { ...empty }])}
            >
              <Plus size={13} strokeWidth={1.5} aria-hidden="true" />
              {t("gateway.pluginPacks.streamAdd")}
            </Button>
            <Button size="small" variant="secondary" busy={save.isPending} onClick={() => save.mutate()}>
              {t("common.save")}
            </Button>
            <ActionWithReason reason={streamReason}>
              <Button
                size="small"
                busy={apply.isPending}
                disabled={profile.data?.revision === 0}
                onClick={() => apply.mutate()}
              >
                {apply.isPending ? t("gateway.pluginPacks.streamApplying") : t("gateway.pluginPacks.streamApply")}
              </Button>
            </ActionWithReason>
            <ActionWithReason reason={streamReason}>
              <Button
                size="small"
                variant="quiet"
                busy={rollback.isPending}
                onClick={() => rollback.mutate()}
              >
                {t("gateway.pluginPacks.streamRollback")}
              </Button>
            </ActionWithReason>
            <Button
              size="small"
              variant="quiet"
              busy={importActual.isPending}
              onClick={() => importActual.mutate()}
            >
              {t("gateway.pluginPacks.streamImport")}
            </Button>
            <a className="f-button f-button--secondary f-button--small" href={streamProfileApi.bundleUrl(deploymentId)}>
              {t("gateway.pluginPacks.streamBundle")}
            </a>
          </div>
        ) : null}
      </div>
    </Modal>
  );
}
