import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { appsApi, errorMessage } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { EnvRows, PortRows, VolumeRows } from "./quickCreate/QuickRows";
import { emptyProcessDraft, ProcessFields, type ProcessDraft } from "./quickCreate/ProcessFields";
import { RuntimeChoices } from "./quickCreate/RuntimeChoices";
import {
  buildQuickManifest,
  rowId,
  slugify,
  type EnvRow,
  type PortRow,
  type RuntimeKind,
  type VolumeRow,
} from "./quickCreate/quickManifest";

export function QuickCreateAppDialog({ nodeId, onClose, onSaved }: {
  nodeId: string | null;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const navigate = useNavigate();
  const canDeploy = hasPermission(user, "apps.deploy");
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [slugTouched, setSlugTouched] = useState(false);
  const [version, setVersion] = useState("1.0.0");
  const [description, setDescription] = useState("");
  const [runtime, setRuntime] = useState<RuntimeKind>("container");
  const [image, setImage] = useState("");
  const [process, setProcess] = useState<ProcessDraft>(emptyProcessDraft);
  const [ports, setPorts] = useState<PortRow[]>([
    { id: rowId(), containerPort: "80", hostPort: "8080", protocol: "tcp" },
  ]);
  const [envs, setEnvs] = useState<EnvRow[]>([]);
  const [volumes, setVolumes] = useState<VolumeRow[]>([]);
  const [deployAfter, setDeployAfter] = useState(false);
  const [error, setError] = useState<string | null>(null);

  function changeName(value: string) {
    setName(value);
    if (!slugTouched) {
      setSlug(slugify(value));
    }
  }

  const upload = useMutation({
    mutationFn: (file: File) => appsApi.artifacts.upload(file),
    onSuccess: (artifact) => {
      setProcess((current) => ({
        ...current,
        artifactUrl: artifact.url,
        sha256: artifact.sha256,
        artifactName: artifact.fileName,
      }));
      setError(null);
      notify("success", t("apps.quick.artifactUploaded", { name: artifact.fileName }));
    },
    onError: (err) => {
      const message = errorMessage(err);
      setError(message);
      notify("error", message);
    },
  });

  const publish = useMutation({
    mutationFn: (manifest: string) => appsApi.packages.publish(manifest, null),
    onSuccess: (detail) => {
      notify("success", t("apps.quick.created", { name: detail.summary.name }));
      onSaved();
      onClose();
      if (deployAfter && canDeploy) {
        const query = nodeId ? `?nodeId=${encodeURIComponent(nodeId)}` : "";
        navigate(`/apps/packages/${detail.summary.id}/deploy${query}`);
      }
    },
    onError: (err) => {
      const message = errorMessage(err);
      setError(message);
      notify("error", message);
    },
  });

  function submit() {
    const result = buildQuickManifest({
      name,
      slug,
      version,
      description,
      runtime,
      image,
      process,
      ports,
      envs,
      volumes,
    });
    if (!result.ok) {
      setError(t(result.error));
      return;
    }

    setError(null);
    publish.mutate(result.manifest);
  }

  const busy = publish.isPending || upload.isPending;

  return (
    <Modal
      title={t("apps.quick.title")}
      description={t("apps.quick.hint")}
      onClose={onClose}
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={busy} onClick={submit}>
            {t(deployAfter && canDeploy ? "apps.quick.publishAndDeploy" : "apps.quick.publish")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <RuntimeChoices runtime={runtime} onChange={setRuntime} />

        <div className="apps-form-grid">
          <FormField id="quick-name" label={t("apps.quick.name")} required>
            <Input
              id="quick-name"
              value={name}
              onChange={(event) => changeName(event.target.value)}
              placeholder={t("apps.quick.namePlaceholder")}
            />
          </FormField>
          <FormField id="quick-slug" label={t("apps.quick.slug")} hint={t("apps.quick.slugHint")} required>
            <Input
              id="quick-slug"
              className="mono"
              value={slug}
              onChange={(event) => {
                setSlugTouched(true);
                setSlug(event.target.value);
              }}
            />
          </FormField>
          <FormField id="quick-version" label={t("apps.quick.version")} required>
            <Input
              id="quick-version"
              className="mono"
              value={version}
              onChange={(event) => setVersion(event.target.value)}
            />
          </FormField>

          {runtime === "container" ? (
            <FormField id="quick-image" label={t("apps.quick.image")} hint={t("apps.quick.imageHint")} required>
              <Input
                id="quick-image"
                className="mono"
                value={image}
                onChange={(event) => setImage(event.target.value)}
                placeholder="nginx:alpine"
              />
            </FormField>
          ) : null}

          <FormField id="quick-description" label={t("apps.quick.description")} className="f-span-2">
            <Textarea
              id="quick-description"
              rows={2}
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </FormField>
        </div>

        {runtime === "process" ? (
          <>
            <ProcessFields
              draft={process}
              onChange={(patch) => setProcess((current) => ({ ...current, ...patch }))}
              uploadPending={upload.isPending}
              onUpload={(file) => upload.mutate(file)}
            />
            <PortRows rows={ports} onChange={setPorts} />
            <EnvRows rows={envs} onChange={setEnvs} />
          </>
        ) : (
          <>
            <PortRows rows={ports} onChange={setPorts} />
            <EnvRows rows={envs} onChange={setEnvs} />
            <VolumeRows rows={volumes} onChange={setVolumes} />
          </>
        )}

        {canDeploy && (
          <label className="f-check-option">
            <Checkbox checked={deployAfter} onChange={(event) => setDeployAfter(event.target.checked)} />
            <span>{t("apps.quick.deployAfter")}</span>
          </label>
        )}

        {error ? <p className="apps-notice apps-notice--error" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
