import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, registryApi } from "@/panel/api";
import type { GatewayCapabilities, GatewayKind } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select, Switch } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export type RegistryFormEntry = {
  id: string;
  kind: GatewayKind;
  capabilities: GatewayCapabilities;
  cardoAuthVersion: string | null;
  version: string | null;
};

export function RegistryFormDialog({ entry, onClose, onSaved }: {
  entry: RegistryFormEntry;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [kind, setKind] = useState<GatewayKind>(entry.kind);
  const [certificatePush, setCertificatePush] = useState(entry.capabilities.certificatePush);
  const [cardoAuthVersion, setCardoAuthVersion] = useState(entry.cardoAuthVersion ?? "");
  const [error, setError] = useState<unknown>(null);
  const changingKind = kind !== entry.kind;

  const mutation = useMutation({
    mutationFn: () => registryApi.update(entry.id, {
      kind,
      certificatePushEnabled: certificatePush,
      cardoAuthVersion: cardoAuthVersion.trim() || null,
      version: entry.version ?? "",
    }),
    onSuccess: () => {
      notify("success", t("gateway.registry.form.saved"));
      onSaved();
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t("gateway.registry.form.title")}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()}
            busy={mutation.isPending} disabled={!entry.version}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("gateway.registry.form.hint")}</p>

        <FormField id="registry-kind" label={t("gateway.registry.form.kind")}
          hint={t(kind === "managed" ? "gateway.registry.kind.managedHint" : "gateway.registry.kind.externalHint")}>
          <Select value={kind} onChange={(event) => setKind(event.target.value as GatewayKind)}>
            <option value="managed">{t("gateway.registry.kind.managed")}</option>
            <option value="external">{t("gateway.registry.kind.external")}</option>
          </Select>
        </FormField>

        {changingKind ? (
          <p className="f-field__hint" role="note">{t("gateway.registry.form.kindChangeHint")}</p>
        ) : null}

        <FormField id="registry-certificate-push" label={t("gateway.registry.form.certificatePush")}
          hint={t("gateway.registry.form.certificatePushHint")}>
          <Switch checked={certificatePush}
            onChange={(event) => setCertificatePush(event.target.checked)} />
        </FormField>

        {kind === "external" && certificatePush ? (
          <p className="f-field__hint" role="note">{t("gateway.registry.form.externalPushHint")}</p>
        ) : null}

        <FormField id="registry-cardo-auth-version" label={t("gateway.registry.form.cardoAuthVersion")}
          hint={t("gateway.registry.form.cardoAuthVersionHint")}>
          <Input value={cardoAuthVersion} maxLength={50} placeholder="0.1"
            onChange={(event) => setCardoAuthVersion(event.target.value)} />
        </FormField>

        {error ? <p className="f-form-error" role="alert">{errorMessage(error)}</p> : null}
      </div>
    </Modal>
  );
}
