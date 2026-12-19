import { useState } from "react";
import {
  errorMessage,
  fieldError,
  workspacesApi,
  type EnvironmentSummary,
  type EnvironmentTier,
} from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

type Props = {
  projectId: string;
  environment: EnvironmentSummary | null;
  onClose: () => void;
  onSaved: () => void;
};

const TIERS: EnvironmentTier[] = ["development", "staging", "production"];

export function EnvironmentFormDialog({ projectId, environment, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [slug, setSlug] = useState(environment?.slug ?? "");
  const [name, setName] = useState(environment?.name ?? "");
  const [tier, setTier] = useState<EnvironmentTier>(environment?.tier ?? "development");
  const [description, setDescription] = useState(environment?.description ?? "");
  const [requireApproval, setRequireApproval] = useState(
    environment ? environment.requireApprovalForDeploy : false,
  );
  const [requireMfa, setRequireMfa] = useState(
    environment ? environment.requireMfaForRelease : false,
  );
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  function changeTier(next: EnvironmentTier) {
    setTier(next);
    if (!environment) {
      const strict = next === "production";
      setRequireApproval(strict);
      setRequireMfa(strict);
    }
  }

  async function submit() {
    const trimmedName = name.trim();
    const trimmedSlug = slug.trim().toLowerCase();
    if (!trimmedName || (!environment && !trimmedSlug)) {
      setError(new Error(t("workspaces.invalidForm")));
      return;
    }

    setBusy(true);
    setError(null);
    try {
      const desc = description.trim() || null;
      if (environment) {
        await workspacesApi.updateEnvironment(environment.id, {
          name: trimmedName,
          tier,
          description: desc,
          requireApprovalForDeploy: requireApproval,
          requireMfaForRelease: requireMfa,
        });
      } else {
        await workspacesApi.createEnvironment(projectId, {
          slug: trimmedSlug,
          name: trimmedName,
          tier,
          description: desc,
          requireApprovalForDeploy: requireApproval,
          requireMfaForRelease: requireMfa,
        });
      }

      notify("success", t(environment ? "workspaces.envSaved" : "workspaces.envCreated"));
      onSaved();
    } catch (err) {
      setError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      title={t(environment ? "workspaces.editEnv" : "workspaces.newEnv")}
      onClose={busy ? () => undefined : onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={busy} onClick={() => void submit()}>{t("common.save")}</Button>
        </>
      }
    >
      <div className="f-form-grid">
        {!environment ? (
          <FormField
            id="env-slug"
            label={t("workspaces.slug")}
            hint={t("workspaces.slugHint")}
            error={fieldError(error, "slug")}
          >
            <Input value={slug} onChange={(event) => setSlug(event.target.value)} maxLength={48} />
          </FormField>
        ) : null}

        <FormField id="env-name" label={t("workspaces.name")} error={fieldError(error, "name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} maxLength={100} />
        </FormField>

        <FormField id="env-tier" label={t("workspaces.tier")} error={fieldError(error, "tier")}>
          <Select value={tier} onChange={(event) => changeTier(event.target.value as EnvironmentTier)}>
            {TIERS.map((item) => (
              <option key={item} value={item}>{t(`workspaces.tier.${item}`)}</option>
            ))}
          </Select>
        </FormField>

        <FormField id="env-desc" label={t("workspaces.description")}>
          <Input value={description} onChange={(event) => setDescription(event.target.value)} maxLength={500} />
        </FormField>

        <label className="f-check-option">
          <Checkbox checked={requireApproval} onChange={(event) => setRequireApproval(event.target.checked)} />
          <span>{t("workspaces.requireApproval")}</span>
        </label>

        <label className="f-check-option">
          <Checkbox checked={requireMfa} onChange={(event) => setRequireMfa(event.target.checked)} />
          <span>{t("workspaces.requireMfa")}</span>
        </label>

        {error && !fieldError(error, "slug") && !fieldError(error, "name") && !fieldError(error, "tier") ? (
          <p className="f-form-error f-span-2" role="alert">{errorMessage(error)}</p>
        ) : null}
      </div>
    </Modal>
  );
}
