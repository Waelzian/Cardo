import { useState } from "react";
import { alertChannelsApi, errorMessage, fieldError } from "@/panel/api";
import type {
  AlertChannel,
  AlertChannelKind,
  AlertChannelSeverity,
} from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

type Props = {
  channel: AlertChannel | null;
  onClose: () => void;
  onSaved: () => void;
};

const CHANNEL_KINDS: AlertChannelKind[] = ["feishu", "dingtalk", "wecom", "slack", "webhook"];
const CHANNEL_SEVERITIES: AlertChannelSeverity[] = ["info", "warning", "critical"];

export function AlertChannelDialog({ channel, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(channel?.name ?? "");
  const [kind, setKind] = useState<AlertChannelKind>(channel?.kind ?? "feishu");
  const [minSeverity, setMinSeverity] = useState<AlertChannelSeverity>(channel?.minSeverity ?? "warning");
  const [url, setUrl] = useState("");
  const [secret, setSecret] = useState("");
  const [clearSecret, setClearSecret] = useState(false);
  const [notifyOnResolved, setNotifyOnResolved] = useState(channel?.notifyOnResolved ?? true);
  const [enabled, setEnabled] = useState(channel?.enabled ?? true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  async function submit() {
    const trimmedName = name.trim();
    const trimmedUrl = url.trim();
    if (!trimmedName || (!channel && !trimmedUrl)) {
      setError(new Error(t("alertChannels.invalidForm")));
      return;
    }

    setBusy(true);
    setError(null);
    try {
      if (channel) {
        await alertChannelsApi.update(channel.id, {
          name: trimmedName,
          kind,
          enabled,
          minSeverity,
          notifyOnResolved,
          url: trimmedUrl || null,
          secret: clearSecret ? null : (secret.trim() || null),
          clearSecret,
        });
      } else {
        await alertChannelsApi.create({
          name: trimmedName,
          kind,
          enabled,
          minSeverity,
          notifyOnResolved,
          url: trimmedUrl,
          secret: secret.trim() || null,
        });
      }

      notify("success", t(channel ? "alertChannels.saved" : "alertChannels.created"));
      onSaved();
    } catch (err) {
      setError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      title={t(channel ? "alertChannels.editTitle" : "alertChannels.createTitle")}
      description={t("alertChannels.formHint")}
      wide
      onClose={busy ? () => undefined : onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={busy} onClick={() => void submit()}>
            {t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField id="alert-channel-name" label={t("alertChannels.name")} error={fieldError(error, "name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} maxLength={100} />
        </FormField>

        <FormField id="alert-channel-kind" label={t("alertChannels.kind")} error={fieldError(error, "kind")}>
          <Select value={kind} onChange={(event) => setKind(event.target.value as AlertChannelKind)}>
            {CHANNEL_KINDS.map((option) => (
              <option key={option} value={option}>{t(`alertChannels.kind.${option}`)}</option>
            ))}
          </Select>
        </FormField>

        <FormField
          id="alert-channel-url"
          label={t("alertChannels.url")}
          hint={channel ? `${t("alertChannels.urlEditHint")} (${channel.urlHint})` : undefined}
          error={fieldError(error, "url")}
          className="f-span-2"
        >
          <Input
            type="url"
            value={url}
            onChange={(event) => setUrl(event.target.value)}
            placeholder="https://open.feishu.cn/open-apis/bot/v2/hook/..."
          />
        </FormField>

        <FormField
          id="alert-channel-secret"
          label={t("alertChannels.secret")}
          hint={t("alertChannels.secretEditHint")}
          className="f-span-2"
        >
          <Input
            type="password"
            value={secret}
            onChange={(event) => {
              setSecret(event.target.value);
              if (event.target.value) setClearSecret(false);
            }}
            disabled={clearSecret}
            autoComplete="new-password"
          />
        </FormField>

        <FormField id="alert-channel-severity" label={t("alertChannels.minSeverity")}>
          <Select
            value={minSeverity}
            onChange={(event) => setMinSeverity(event.target.value as AlertChannelSeverity)}
          >
            {CHANNEL_SEVERITIES.map((option) => (
              <option key={option} value={option}>{t(`alertChannels.severity.${option}`)}</option>
            ))}
          </Select>
        </FormField>

        <FormField id="alert-channel-resolved" label={t("alertChannels.notifyOnResolved")}>
          <Checkbox
            checked={notifyOnResolved}
            onChange={(event) => setNotifyOnResolved(event.target.checked)}
          />
        </FormField>

        <FormField id="alert-channel-enabled" label={t("alertChannels.enabled")}>
          <Checkbox
            checked={enabled}
            onChange={(event) => setEnabled(event.target.checked)}
          />
        </FormField>

        {channel?.hasSecret ? (
          <FormField id="alert-channel-clear-secret" label={t("alertChannels.clearSecret")}>
            <Checkbox
              checked={clearSecret}
              onChange={(event) => {
                setClearSecret(event.target.checked);
                if (event.target.checked) setSecret("");
              }}
            />
          </FormField>
        ) : null}

        {error ? (
          <p className="f-form-error f-span-2" role="alert">
            {error instanceof Error && !(error as { code?: string }).code
              ? error.message
              : errorMessage(error)}
          </p>
        ) : null}
      </div>
    </Modal>
  );
}
