import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, pluginInstallationsApi } from "@/panel/api";
import type { GatewayAgentInfo, PluginPack } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";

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
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={install.isPending}
            disabled={!packId || !versionId}
            onClick={() => install.mutate()}
          >
            {install.isPending ? t("gateway.pluginPacks.installing") : t("gateway.pluginPacks.install")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("gateway.pluginPacks.installHint")}</p>

        {error ? <p className="f-notice f-notice--danger" role="alert">{error}</p> : null}
        {agents.length === 0 ? (
          <p className="f-notice f-notice--danger" role="alert">
            {t("gateway.pluginPacks.noOnlineAgents")}
          </p>
        ) : null}

        <div className="f-form-grid">
          <FormField id="plugin-install-pack" label={t("gateway.pluginPacks.plugin")} className="f-span-2">
            <Select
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
            </Select>
          </FormField>

          <FormField id="plugin-install-version" label={t("gateway.pluginPacks.packageVersion")}>
            <Select
              value={versionId}
              onChange={(event) => setVersionId(event.target.value)}
            >
              {versions.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.version} · {t(`gateway.pluginPacks.signatureState.${item.signatureStatus}` as MessageKey)}
                </option>
              ))}
            </Select>
          </FormField>

          <FormField id="plugin-install-agents" label={t("gateway.pluginPacks.targetInstances")}>
            <Select value="all" disabled>
              <option value="all">
                {agents.map((agent) => agent.instanceName ?? agent.name).join("、") || "—"}
              </option>
            </Select>
          </FormField>

          <FormField id="plugin-install-note" label={t("gateway.pluginPacks.notes")} className="f-span-2">
            <Input value={note} onChange={(event) => setNote(event.target.value)} />
          </FormField>
        </div>

        <p className="f-field__hint">{t("gateway.pluginPacks.installEffects")}</p>
      </div>
    </Modal>
  );
}
