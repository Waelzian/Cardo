import { useState } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import type { AgentRelease, Server } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";

type Props = {
  release: AgentRelease;
  servers: Server[];
  onClose: () => void;
  onCreated: (jobId: string) => void;
};

export function AgentUpdatePushDialog({ release, servers, onClose, onCreated }: Props) {
  const { t } = useI18n();
  const [scope, setScope] = useState("all");
  const [tag, setTag] = useState("");
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    setBusy(true);
    setError(null);
    try {
      const job = await serversApi.createAgentUpdateJob({
        releaseId: release.id,
        scopeMode: scope,
        scopeValue: scope === "tag" ? tag.trim() || null : null,
        serverIds: scope === "servers" ? [...selected] : null,
      });
      onCreated(job.id);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  const disabled = scope === "tag" ? !tag.trim() : scope === "servers" ? selected.size === 0 : false;
  // 已知平台/架构不匹配的服务器不提供手选；离线代理无法判断，保留并在推送后按平台跳过。
  const compatible = servers.filter((server) => {
    const agent = server.agent;
    return !agent?.os || !agent?.arch || (agent.os === release.platform && agent.arch === release.arch);
  });

  return (
    <Modal
      title={t("servers.updates.pushTitle")}
      description={`${release.version} · ${release.platform}/${release.arch}`}
      wide
      onClose={busy ? () => undefined : onClose}
      footer={
        <>
          <Button variant="quiet" disabled={busy} onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={busy} disabled={disabled} onClick={() => void submit()}>
            {t("servers.updates.push")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField id="update-scope" label={t("servers.updates.scope")}>
          <Select value={scope} onChange={(event) => setScope(event.target.value)}>
            <option value="all">{t("servers.updates.scopeAll")}</option>
            <option value="tag">{t("servers.updates.scopeTag")}</option>
            <option value="servers">{t("servers.updates.scopeServers")}</option>
          </Select>
        </FormField>

        {scope === "tag" ? (
          <FormField id="update-tag" label={t("servers.updates.tag")}>
            <Input value={tag} onChange={(event) => setTag(event.target.value)} placeholder="web" />
          </FormField>
        ) : null}

        {scope === "servers" ? (
          <fieldset className="f-field">
            <legend className="f-field__label">{t("servers.updates.servers")}</legend>
            <div className="f-form-grid">
              {compatible.map((server) => (
                <label key={server.id} className="f-check-option">
                  <Checkbox
                    checked={selected.has(server.id)}
                    onChange={(event) => {
                      setSelected((current) => {
                        const next = new Set(current);
                        if (event.target.checked) {
                          next.add(server.id);
                        } else {
                          next.delete(server.id);
                        }
                        return next;
                      });
                    }}
                  />
                  <span>{server.name}</span>
                </label>
              ))}
            </div>
          </fieldset>
        ) : null}

        <p className="f-field__hint">{t("servers.updates.grayHint")}</p>
        {error ? <p className="f-form-error" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
