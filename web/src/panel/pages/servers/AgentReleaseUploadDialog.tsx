import { useState } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import type { AgentRelease } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";

type Props = {
  onClose: () => void;
  onUploaded: (release: AgentRelease) => void;
};

export function AgentReleaseUploadDialog({ onClose, onUploaded }: Props) {
  const { t } = useI18n();
  const [version, setVersion] = useState("0.1.0");
  const [platform, setPlatform] = useState("linux");
  const [arch, setArch] = useState("amd64");
  const [file, setFile] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!file || !version.trim()) {
      setError(t("servers.updates.invalid"));
      return;
    }

    setBusy(true);
    setError(null);
    try {
      const release = await serversApi.uploadAgentRelease(version.trim(), platform, arch, file);
      onUploaded(release);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      title={t("servers.updates.uploadTitle")}
      description={t("servers.updates.uploadHint")}
      onClose={busy ? () => undefined : onClose}
      footer={
        <>
          <Button variant="quiet" disabled={busy} onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={busy} disabled={!file} onClick={() => void submit()}>
            {t("servers.updates.upload")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField id="release-version" label={t("servers.updates.version")}>
          <Input value={version} onChange={(event) => setVersion(event.target.value)} maxLength={64} />
        </FormField>
        <FormField id="release-platform" label={t("servers.updates.platform")}>
          <Select value={platform} onChange={(event) => setPlatform(event.target.value)}>
            <option value="linux">linux</option>
            <option value="windows">windows</option>
          </Select>
        </FormField>
        <FormField id="release-arch" label={t("servers.updates.arch")} className="f-span-2">
          <Select value={arch} onChange={(event) => setArch(event.target.value)}>
            <option value="amd64">amd64</option>
            <option value="arm64">arm64</option>
          </Select>
        </FormField>
        <FormField id="release-file" label={t("servers.updates.file")} className="f-span-2">
          <input
            className="f-control servers-file-input"
            type="file"
            onChange={(event) => setFile(event.target.files?.[0] ?? null)}
          />
        </FormField>
        {error ? <p className="f-form-error f-span-2" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
