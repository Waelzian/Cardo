import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, pluginInstallationsApi } from "@/api";
import type { GatewayAgentInfo, PluginPack } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";

export function PluginInstallDialog({
  deploymentId,
  packs,
  agents,
  onClose,
  onInstalled,
}: {
  deploymentId: string;
  packs: PluginPack[];
  agents: GatewayAgentInfo[];
  onClose: () => void;
  onInstalled: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [packId, setPackId] = useState(packs[0]?.id ?? "");
  const [versionId, setVersionId] = useState(
    packs[0]?.versions.find((item) => item.status === "approved" && item.hasArchive)?.id ?? "",
  );
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);

  const pack = packs.find((item) => item.id === packId);
  const versions = (pack?.versions ?? []).filter(
    (item) => item.status === "approved" && item.hasArchive,
  );

  const install = useMutation({
    mutationFn: () =>
      pluginInstallationsApi.install(deploymentId, {
        packId,
        versionId,
        note: note.trim() || null,
      }),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.installRequested"));
      onInstalled();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  return (
    <Modal
      title={t("gateway.pluginPacks.installTitle")}
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            disabled={!packId || !versionId || install.isPending}
            onClick={() => install.mutate()}
          >
            {install.isPending ? t("gateway.pluginPacks.installing") : t("gateway.pluginPacks.install")}
          </button>
        </>
      }
    >
      <p className="hint">{t("gateway.pluginPacks.installHint")}</p>

      {error ? <div className="notice notice--error">{error}</div> : null}
      {agents.length === 0 ? (
        <div className="notice notice--error">{t("gateway.pluginPacks.noOnlineAgents")}</div>
      ) : null}

      <div className="form-grid form-grid--single">
        <Field label={t("gateway.pluginPacks.plugin")} htmlFor="plugin-install-pack">
          <div className="field">
            <select
              id="plugin-install-pack"
              value={packId}
              onChange={(event) => {
                const next = event.target.value;
                setPackId(next);
                const nextPack = packs.find((item) => item.id === next);
                setVersionId(
                  nextPack?.versions.find((item) => item.status === "approved" && item.hasArchive)?.id ?? "",
                );
              }}
            >
              {packs.map((item) => (
                <option key={item.id} value={item.id}>{item.name}</option>
              ))}
            </select>
          </div>
        </Field>

        <Field label={t("gateway.pluginPacks.packageVersion")} htmlFor="plugin-install-version">
          <div className="field">
            <select
              id="plugin-install-version"
              value={versionId}
              onChange={(event) => setVersionId(event.target.value)}
            >
              {versions.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.version} · {t(`gateway.pluginPacks.signatureState.${item.signatureStatus}` as MessageKey)}
                </option>
              ))}
            </select>
          </div>
        </Field>

        <Field label={t("gateway.pluginPacks.agents")} htmlFor="plugin-install-agents">
          <div className="field">
            <select id="plugin-install-agents" value="all" disabled>
              <option value="all">
                {agents.map((agent) => agent.name).join("、") || "—"}
              </option>
            </select>
          </div>
        </Field>

        <Field label={t("gateway.pluginPacks.notes")} htmlFor="plugin-install-note">
          <div className="field">
            <input
              id="plugin-install-note"
              value={note}
              onChange={(event) => setNote(event.target.value)}
            />
          </div>
        </Field>
      </div>

      <p className="hint">{t("gateway.pluginPacks.installEffects")}</p>
    </Modal>
  );
}
