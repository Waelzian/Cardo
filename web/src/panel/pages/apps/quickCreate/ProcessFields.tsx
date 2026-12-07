import { Upload } from "lucide-react";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { PlatformKind } from "./quickManifest";

export type ProcessDraft = {
  platform: PlatformKind;
  artifactUrl: string;
  sha256: string;
  artifactName: string;
  command: string;
  args: string;
  workingDir: string;
};

export const emptyProcessDraft: ProcessDraft = {
  platform: "linux",
  artifactUrl: "",
  sha256: "",
  artifactName: "",
  command: "",
  args: "",
  workingDir: "",
};

export function ProcessFields({ draft, onChange, uploadPending, onUpload }: {
  draft: ProcessDraft;
  onChange: (patch: Partial<ProcessDraft>) => void;
  uploadPending: boolean;
  onUpload: (file: File) => void;
}) {
  const { t } = useI18n();

  return (
    <fieldset className="apps-quick-fieldset">
      <legend>{t("apps.quick.artifact")}</legend>
      <p className="f-field__hint">{t("apps.quick.artifactHint")}</p>

      <div className="apps-artifact-upload">
        <label className="apps-file-trigger">
          <Upload size={14} aria-hidden="true" />
          {uploadPending ? t("apps.quick.uploading") : t("apps.quick.chooseArtifact")}
          <input
            type="file"
            className="sr-only"
            disabled={uploadPending}
            onChange={(event) => {
              const file = event.target.files?.[0];
              if (file) {
                onUpload(file);
              }
              event.currentTarget.value = "";
            }}
          />
        </label>
        <span className={`apps-artifact-name mono${draft.artifactName ? "" : " is-empty"}`}>
          {draft.artifactName || t("apps.quick.noArtifact")}
        </span>
      </div>

      <div className="apps-form-grid">
        <FormField
          id="quick-platform"
          label={t("apps.quick.platform")}
          hint={t("apps.quick.platformHint")}
        >
          <Select
            id="quick-platform"
            value={draft.platform}
            onChange={(event) => onChange({ platform: event.target.value as PlatformKind })}
          >
            <option value="linux">{t("apps.quick.platform.linux")}</option>
            <option value="windows">{t("apps.quick.platform.windows")}</option>
          </Select>
        </FormField>

        <FormField
          id="quick-artifact-url"
          label={t("apps.quick.artifactUrl")}
          hint={t("apps.quick.artifactUrlHint")}
          className="f-span-2"
        >
          <Input
            id="quick-artifact-url"
            className="mono"
            value={draft.artifactUrl}
            onChange={(event) => onChange({ artifactUrl: event.target.value })}
            placeholder="/api/apps/artifacts/… 或 https://…"
          />
        </FormField>

        <FormField id="quick-sha256" label={t("apps.quick.sha256")} hint={t("apps.quick.sha256Hint")}>
          <Input
            id="quick-sha256"
            className="mono"
            value={draft.sha256}
            onChange={(event) => onChange({ sha256: event.target.value.toLowerCase() })}
            placeholder="64 位十六进制"
          />
        </FormField>

        <FormField id="quick-workdir" label={t("apps.quick.workingDir")} hint={t("apps.quick.workingDirHint")}>
          <Input
            id="quick-workdir"
            className="mono"
            value={draft.workingDir}
            onChange={(event) => onChange({ workingDir: event.target.value })}
            placeholder="/opt/app"
          />
        </FormField>

        <FormField id="quick-command" label={t("apps.quick.command")} hint={t("apps.quick.commandHint")}>
          <Input
            id="quick-command"
            className="mono"
            value={draft.command}
            onChange={(event) => onChange({ command: event.target.value })}
            placeholder="./app 或 /usr/local/bin/app"
          />
        </FormField>

        <FormField id="quick-args" label={t("apps.quick.args")} hint={t("apps.quick.argsHint")}>
          <Input
            id="quick-args"
            className="mono"
            value={draft.args}
            onChange={(event) => onChange({ args: event.target.value })}
            placeholder="--listen :8080"
          />
        </FormField>
      </div>
    </fieldset>
  );
}
