import { FormField, Input, Select, Switch } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function DeploymentCreateFields({
  kind,
  onKind,
  certificatePush,
  onCertificatePush,
  cardoAuthVersion,
  onCardoAuthVersion,
  adminKey,
  onAdminKey,
  viewerKey,
  onViewerKey,
}: {
  kind: "managed" | "external";
  onKind: (value: "managed" | "external") => void;
  certificatePush: boolean;
  onCertificatePush: (value: boolean) => void;
  cardoAuthVersion: string;
  onCardoAuthVersion: (value: string) => void;
  adminKey: string;
  onAdminKey: (value: string) => void;
  viewerKey: string;
  onViewerKey: (value: string) => void;
}) {
  const { t } = useI18n();

  return (
    <>
      <FormField id="gateway-dep-kind" label={t("gateway.registry.form.kind")}
        hint={t(kind === "managed"
          ? "gateway.registry.kind.managedHint"
          : "gateway.registry.kind.externalHint")}>
        <Select value={kind} onChange={(event) => {
          const next = event.target.value as "managed" | "external";
          onKind(next);
        }}>
          <option value="managed">{t("gateway.registry.kind.managed")}</option>
          <option value="external">{t("gateway.registry.kind.external")}</option>
        </Select>
      </FormField>
      <FormField id="gateway-dep-cert-push" label={t("gateway.registry.form.certificatePush")}
        hint={t("gateway.registry.form.certificatePushHint")}>
        <Switch checked={certificatePush}
          onChange={(event) => onCertificatePush(event.target.checked)} />
      </FormField>
      <FormField id="gateway-dep-cardo-auth" label={t("gateway.registry.form.cardoAuthVersion")}
        hint={t("gateway.registry.form.cardoAuthVersionHint")}>
        <Input value={cardoAuthVersion} maxLength={50} placeholder="0.1"
          onChange={(event) => onCardoAuthVersion(event.target.value)} />
      </FormField>
      <FormField id="gateway-dep-admin-key" label={t("gateway.environments.adminKey")} required>
        <Input type="password" value={adminKey} onChange={(event) => onAdminKey(event.target.value)}
          autoComplete="new-password" />
      </FormField>
      <FormField id="gateway-dep-viewer-key" label={t("gateway.environments.viewerKey")} required>
        <Input type="password" value={viewerKey} onChange={(event) => onViewerKey(event.target.value)}
          autoComplete="new-password" />
      </FormField>
      <p className="f-field__hint">{t("gateway.environments.keysHint")}</p>
    </>
  );
}
