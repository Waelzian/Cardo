import { useMutation } from "@tanstack/react-query";
import { Upload } from "lucide-react";
import { useRef } from "react";
import { appsApi, errorMessage } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { FreeformState } from "./freeformModel";
import { Section, SelectField, Text, Toggle } from "./fields";

export function FreeformProcessFields({ state, set }: {
  state: FreeformState;
  set: (next: FreeformState) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const fileRef = useRef<HTMLInputElement>(null);
  const patch = (values: Partial<FreeformState>) => set({ ...state, ...values });

  const upload = useMutation({
    mutationFn: (file: File) => appsApi.artifacts.upload(file),
    onSuccess: (artifact) => {
      patch({ artifactUrl: artifact.url, artifactSha: artifact.sha256 });
      notify("success", t("freeform.artifactUploaded"));
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  return (
    <>
      <Section title={t("freeform.section.artifact")} description={t("freeform.artifactHint")}>
        <div className="freeform-row freeform-row--wide">
          <Text id="ff-artifact" label={t("freeform.artifactUrl")} mono
            value={state.artifactUrl} onChange={(value) => patch({ artifactUrl: value })} />
          <Text id="ff-sha" label="SHA-256" mono
            value={state.artifactSha} onChange={(value) => patch({ artifactSha: value })} />
          <input ref={fileRef} type="file" hidden
            onChange={(event) => {
              const file = event.target.files?.[0];
              if (file) {
                upload.mutate(file);
              }
              event.target.value = "";
            }} />
          <Button size="small" variant="secondary" busy={upload.isPending}
            onClick={() => fileRef.current?.click()}>
            <Upload size={14} aria-hidden="true" />{t("freeform.uploadArtifact")}
          </Button>
        </div>
      </Section>

      <Section title={t("freeform.section.command")}>
        <Text id="ff-command" label={t("freeform.command")} mono required
          value={state.command} onChange={(value) => patch({ command: value })} hint={t("freeform.commandHint")} />
        <Text id="ff-args" label={t("freeform.args")} mono
          value={state.args} onChange={(value) => patch({ args: value })} />
        <Text id="ff-workdir" label={t("freeform.workingDir")} mono
          value={state.workingDir} onChange={(value) => patch({ workingDir: value })} />
        <Text id="ff-user" label={t("freeform.user")}
          value={state.user} onChange={(value) => patch({ user: value })} placeholder="cardo-app" />
      </Section>

      <Section title={t("freeform.section.service")}>
        <Toggle id="ff-onboot" label={t("freeform.enableOnBoot")} checked={state.enableOnBoot}
          onChange={(value) => patch({ enableOnBoot: value })} />
        <Text id="ff-kill" label={t("freeform.killSignal")} mono
          value={state.killSignal} onChange={(value) => patch({ killSignal: value })} placeholder="SIGTERM" />
        <Text id="ff-stop" label={t("freeform.timeoutStop")} mono
          value={state.timeoutStopSeconds} onChange={(value) => patch({ timeoutStopSeconds: value })} />
        <Text id="ff-delay" label={t("freeform.restartDelay")} mono
          value={state.restartDelaySeconds} onChange={(value) => patch({ restartDelaySeconds: value })} />
        <Text id="ff-after" label="After" mono value={state.after}
          onChange={(value) => patch({ after: value })} placeholder="docker.service, network-online.target" />
        <Text id="ff-requires" label="Requires" mono value={state.requires}
          onChange={(value) => patch({ requires: value })} />
        <Text id="ff-reload" label="ExecReload" mono value={state.execReload}
          onChange={(value) => patch({ execReload: value })} placeholder="/usr/bin/app -reload" />
      </Section>

      <Section title={t("freeform.section.limits")}>
        <Text id="ff-cpuquota" label="CPUQuota" mono value={state.cpuQuota}
          onChange={(value) => patch({ cpuQuota: value })} placeholder="150%" />
        <Text id="ff-memmax" label="MemoryMax" mono value={state.memoryMax}
          onChange={(value) => patch({ memoryMax: value })} placeholder="512M" />
        <Text id="ff-memhigh" label="MemoryHigh" mono value={state.memoryHigh}
          onChange={(value) => patch({ memoryHigh: value })} placeholder="400M" />
        <Text id="ff-tasks" label="TasksMax" mono value={state.tasksMax}
          onChange={(value) => patch({ tasksMax: value })} />
        <Text id="ff-nofile" label="LimitNOFILE" mono value={state.limitNOFILE}
          onChange={(value) => patch({ limitNOFILE: value })} />
        <Toggle id="ff-nnp" label="NoNewPrivileges" checked={state.noNewPrivileges}
          onChange={(value) => patch({ noNewPrivileges: value })} />
        <SelectField id="ff-protect" label="ProtectSystem" value={state.protectSystem}
          onChange={(value) => patch({ protectSystem: value })}>
          <option value="">{t("freeform.none")}</option>
          <option value="strict">strict</option>
          <option value="full">full</option>
          <option value="yes">yes</option>
        </SelectField>
        <Text id="ff-rw" label="ReadWritePaths" mono value={state.readWritePaths}
          onChange={(value) => patch({ readWritePaths: value })}
          hint={t("freeform.readWritePathsHint")} />
      </Section>

      <Section title={t("freeform.section.data")}>
        <Text id="ff-data" label={t("freeform.dataDirs")} mono value={state.dataDirs}
          onChange={(value) => patch({ dataDirs: value })} hint={t("freeform.dataDirsHint")} />
        <SelectField id="ff-logmode" label={t("freeform.logMode")} value={state.logMode}
          onChange={(value) => patch({ logMode: value as "journal" | "file" })}>
          <option value="journal">journal</option>
          <option value="file">file</option>
        </SelectField>
        {state.logMode === "file" ? (
          <>
            <Text id="ff-logsize" label={t("freeform.logMaxSize")} mono value={state.logMaxSizeMB}
              onChange={(value) => patch({ logMaxSizeMB: value })} />
            <Text id="ff-logfiles" label={t("freeform.logMaxFiles")} mono value={state.logMaxFiles}
              onChange={(value) => patch({ logMaxFiles: value })} />
          </>
        ) : null}
      </Section>
    </>
  );
}
