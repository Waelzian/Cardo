import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { appsApi, errorMessage } from "@/panel/api";
import type { FreeformDeploymentResult } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { FreeformContainerFields } from "./FreeformContainerFields";
import { FreeformProcessFields } from "./FreeformProcessFields";
import { emptyFreeform, toFreeformPayload, type FreeformState } from "./freeformModel";
import { Area, Section, SelectField, Text } from "./fields";
import "../../servers/containers/containers.css";

/** 自由部署：结构化表单直接编译为 manifest 并部署，不要求先发布应用包。 */
export function FreeformDeployDialog({ defaultNodeId, onClose }: {
  defaultNodeId?: string;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const navigate = useNavigate();
  const [state, setState] = useState<FreeformState>({
    ...emptyFreeform,
    nodeId: defaultNodeId ?? "",
  });
  const [result, setResult] = useState<FreeformDeploymentResult | null>(null);
  const [error, setError] = useState<unknown>(null);

  const nodes = useQuery({
    queryKey: ["app-placement", "freeform", state.runtime],
    queryFn: () => appsApi.placement({ runtime: state.runtime }),
    staleTime: 15_000,
  });

  const mutation = useMutation({
    mutationFn: () => appsApi.deployments.createFreeform(toFreeformPayload(state)),
    onSuccess: (value) => {
      setResult(value);
      notify("success", t("freeform.created"));
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  const patch = (values: Partial<FreeformState>) => setState((current) => ({ ...current, ...values }));
  const disabled = !state.name.trim()
    || !state.nodeId
    || (state.runtime === "container"
      ? !state.image.trim()
      : !state.command.trim() && !state.artifactUrl.trim());

  if (result) {
    return (
      <Modal
        title={t("freeform.created")}
        onClose={onClose}
        footer={(
          <>
            <Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>
            <Button variant="primary" onClick={() => { onClose(); navigate(`/apps/deployments/${result.deploymentId}`); }}>
              {t("freeform.openDeployment")}
            </Button>
          </>
        )}
      >
        <div className="f-stack">
          <p className="f-notice" role="status">{t("freeform.createdHint")}</p>
          <dl className="apps-meta">
            <div><dt>{t("freeform.package")}</dt><dd className="mono">{result.packageSlug}</dd></div>
            <div><dt>{t("freeform.version")}</dt><dd className="mono">{result.packageVersion}</dd></div>
          </dl>
        </div>
      </Modal>
    );
  }

  return (
    <Modal
      title={t("freeform.title")}
      description={t("freeform.subtitle")}
      wide
      onClose={onClose}
      footer={(
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={mutation.isPending} disabled={disabled}
            onClick={() => mutation.mutate()}>
            {mutation.isPending ? t("common.creating") : t("freeform.submit")}
          </Button>
        </>
      )}
    >
      <div className="f-stack freeform">
        <Section title={t("freeform.section.basic")}>
          <Text id="ff-name" label={t("freeform.name")} required value={state.name}
            onChange={(value) => patch({ name: value })} hint={t("freeform.nameHint")} />
          <FormField id="ff-node" label={t("freeform.node")} required>
            <Select value={state.nodeId} onChange={(event) => patch({ nodeId: event.target.value })}>
              <option value="">{t("common.select")}</option>
              {(nodes.data?.items ?? []).map((node) => (
                <option key={node.id} value={node.id} disabled={!node.eligible}>
                  {node.name}{node.eligible ? "" : ` · ${node.reasons.join(", ")}`}
                </option>
              ))}
            </Select>
          </FormField>
          <SelectField id="ff-runtime" label={t("freeform.runtime")} value={state.runtime}
            onChange={(value) => patch({ runtime: value as "container" | "process" })}>
            <option value="container">{t("freeform.runtime.container")}</option>
            <option value="process">{t("freeform.runtime.process")}</option>
          </SelectField>
        </Section>

        {state.runtime === "container" ? (
          <FreeformContainerFields state={state} set={setState} />
        ) : (
          <FreeformProcessFields state={state} set={setState} />
        )}

        <Section title={t("freeform.section.env")} description={t("freeform.envHint")}>
          <Area id="ff-env" label={t("freeform.env")} rows={4} value={state.envText}
            onChange={(value) => patch({ envText: value })} placeholder={"TZ=Asia/Shanghai\nLOG_LEVEL=info"} />
          <Area id="ff-secret" label={t("freeform.secrets")} rows={3} value={state.secretText}
            hint={t("freeform.secretsHint")}
            onChange={(value) => patch({ secretText: value })} placeholder="db_password=s3cret" />
        </Section>

        <Section title={t("freeform.section.health")} description={t("freeform.healthHint")}>
          <SelectField id="ff-health" label={t("freeform.healthType")} value={state.healthType}
            onChange={(value) => patch({ healthType: value as FreeformState["healthType"] })}>
            <option value="none">{t("freeform.none")}</option>
            <option value="command">{t("freeform.health.command")}</option>
            <option value="http">{t("freeform.health.http")}</option>
            <option value="tcp">{t("freeform.health.tcp")}</option>
          </SelectField>
          {state.healthType === "command" ? (
            <Text id="ff-health-command" label={t("freeform.healthCommand")} mono
              value={state.healthCommand} onChange={(value) => patch({ healthCommand: value })}
              placeholder="curl -fsS http://127.0.0.1:8080/ready" />
          ) : null}
          {state.healthType === "http" ? (
            <Text id="ff-health-url" label={t("freeform.healthUrl")} mono
              value={state.healthUrl} onChange={(value) => patch({ healthUrl: value })}
              placeholder="http://127.0.0.1:8080/ready" />
          ) : null}
          {state.healthType === "tcp" ? (
            <Text id="ff-health-port" label={t("freeform.healthPort")} mono
              value={state.healthPort} onChange={(value) => patch({ healthPort: value })} placeholder="8080" />
          ) : null}
          {state.healthType !== "none" ? (
            <>
              <Text id="ff-health-interval" label={t("freeform.healthInterval")} mono
                value={state.healthInterval} onChange={(value) => patch({ healthInterval: value })} />
              <Text id="ff-health-timeout" label={t("freeform.healthTimeout")} mono
                value={state.healthTimeout} onChange={(value) => patch({ healthTimeout: value })} />
              <Text id="ff-health-retries" label={t("freeform.healthRetries")} mono
                value={state.healthRetries} onChange={(value) => patch({ healthRetries: value })} />
            </>
          ) : null}
        </Section>

        {error ? <p className="f-form-error" role="alert">{errorMessage(error)}</p> : null}
      </div>
    </Modal>
  );
}
