import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import {
  deploymentsApi,
  errorMessage,
  nativeResourcesApi,
  pluginInstallationsApi,
  unsafePluginsApi,
} from "@/panel/api";
import type { DeploymentSummary } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { StreamProfileDialog } from "../plugin-packs/StreamProfileDialog";

export function DeploymentSecurityDialog({
  deployment,
  onClose,
  onSaved,
}: {
  deployment: DeploymentSummary;
  onClose: () => void;
  onSaved: (deployment: DeploymentSummary) => void;
}) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const queryClient = useQueryClient();
  const [mode, setMode] = useState(deployment.identityMode);
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [streamOpen, setStreamOpen] = useState(false);

  const unsafe = useQuery({
    queryKey: ["gateway-unsafe-plugins", deployment.id],
    queryFn: () => unsafePluginsApi.get(deployment.id),
  });

  const native = useQuery({
    queryKey: ["gateway-native-resources", deployment.id],
    queryFn: () => nativeResourcesApi.list(deployment.id),
  });

  const changeMode = useMutation({
    mutationFn: () =>
      deploymentsApi.updateIdentityMode(deployment.id, {
        mode,
        version: deployment.version ?? "",
      }),
    onSuccess: (saved) => {
      notify("success", t("gateway.security.modeSaved"));
      onSaved(saved);
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const requestUnsafe = useMutation({
    mutationFn: () => unsafePluginsApi.request(deployment.id, note.trim() || null),
    onSuccess: () => {
      setNote("");
      notify("success", t("gateway.security.unsafeRequested"));
      queryClient.invalidateQueries({ queryKey: ["gateway-unsafe-plugins", deployment.id] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const approveUnsafe = useMutation({
    mutationFn: (requestId: string) => unsafePluginsApi.approve(deployment.id, requestId),
    onSuccess: () => {
      notify("success", t("gateway.security.unsafeEnabled"));
      queryClient.invalidateQueries({ queryKey: ["gateway-unsafe-plugins", deployment.id] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const disableUnsafe = useMutation({
    mutationFn: () => unsafePluginsApi.disable(deployment.id),
    onSuccess: () => {
      notify("success", t("gateway.security.unsafeDisabled"));
      queryClient.invalidateQueries({ queryKey: ["gateway-unsafe-plugins", deployment.id] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const toggleNative = useMutation({
    mutationFn: (enabled: boolean) =>
      nativeResourcesApi.updateSettings(deployment.id, enabled, deployment.version ?? ""),
    onSuccess: (saved) => {
      notify("success", t("gateway.security.nativeSaved"));
      queryClient.invalidateQueries({ queryKey: ["gateway-native-resources", deployment.id] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
      onSaved({ ...deployment, nativeResourcesEnabled: saved.enabled });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const toggleInstallations = useMutation({
    mutationFn: (enabled: boolean) =>
      pluginInstallationsApi.updateSettings(deployment.id, enabled),
    onSuccess: (saved) => {
      notify("success", t("gateway.security.pluginInstallSaved"));
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
      onSaved({ ...deployment, pluginInstallationsEnabled: saved.enabled });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const pending = unsafe.data?.requests.find((item) => item.status === "pending");
  const canApprove = Boolean(pending && pending.requestedBy !== user?.id);

  return (
    <Modal
      title={t("gateway.security.title")}
      onClose={onClose}
      footer={<Button variant="secondary" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-stack">
        <section className="f-dialog-section">
          <h3>{t("gateway.security.identityMode")}</h3>
          <p className="f-field__hint">{t("gateway.security.identityModeHint")}</p>
          <FormField id="gateway-identity-mode" label={t("gateway.security.mode")}>
            <Select
              value={mode}
              onChange={(event) => setMode(event.target.value as DeploymentSummary["identityMode"])}
            >
              <option value="cardo">{t("gateway.security.modeCardo")}</option>
              <option value="native">{t("gateway.security.modeNative")}</option>
              <option value="hybrid">{t("gateway.security.modeHybrid")}</option>
            </Select>
          </FormField>
          {error ? <p className="f-notice f-notice--danger" role="alert">{error}</p> : null}
          <div className="f-dialog-actions">
            <Button
              busy={changeMode.isPending}
              disabled={mode === deployment.identityMode}
              onClick={() => {
                setError(null);
                changeMode.mutate();
              }}
            >
              {t("gateway.security.saveMode")}
            </Button>
          </div>
        </section>

        <section className="f-dialog-section">
          <h3>{t("gateway.security.unsafeTitle")}</h3>
          <p className="f-field__hint">{t("gateway.security.unsafeHint")}</p>

          {unsafe.isLoading ? (
            <p className="f-field__hint" role="status">{t("common.loading")}</p>
          ) : unsafe.isError ? (
            <p className="f-notice f-notice--danger" role="alert">{errorMessage(unsafe.error)}</p>
          ) : unsafe.data?.enabled ? (
            <div className="f-dialog-actions">
              <StatusBadge tone="warning">{t("gateway.security.unsafeEnabledTag")}</StatusBadge>
              <Button
                size="small"
                variant="secondary"
                busy={disableUnsafe.isPending}
                onClick={() => disableUnsafe.mutate()}
              >
                {t("gateway.security.unsafeDisable")}
              </Button>
            </div>
          ) : pending ? (
            <div className="f-stack">
              <p className="f-field__hint">
                {t("gateway.security.unsafePending", { name: pending.requestedByName })}
              </p>
              <p className="f-field__hint">
                {new Date(pending.requestedAt).toLocaleString(lang === "zh" ? "zh-CN" : "en-US")}
              </p>
              {canApprove ? (
                <div className="f-dialog-actions">
                  <Button busy={approveUnsafe.isPending} onClick={() => approveUnsafe.mutate(pending.id)}>
                    {t("gateway.security.unsafeApprove")}
                  </Button>
                </div>
              ) : (
                <p className="f-field__hint">{t("gateway.security.unsafeWaitOther")}</p>
              )}
            </div>
          ) : (
            <>
              <FormField id="gateway-unsafe-note" label={t("gateway.security.unsafeNote")}>
                <Input
                  value={note}
                  onChange={(event) => setNote(event.target.value)}
                  placeholder={t("gateway.security.unsafeNotePlaceholder")}
                />
              </FormField>
              <div className="f-dialog-actions">
                <Button
                  variant="secondary"
                  busy={requestUnsafe.isPending}
                  onClick={() => requestUnsafe.mutate()}
                >
                  {t("gateway.security.unsafeRequest")}
                </Button>
              </div>
            </>
          )}
        </section>

        <section className="f-dialog-section">
          <h3>{t("gateway.security.nativeTitle")}</h3>
          <p className="f-field__hint">{t("gateway.security.nativeHint")}</p>

          {native.isLoading ? (
            <p className="f-field__hint" role="status">{t("common.loading")}</p>
          ) : native.isError ? (
            <p className="f-notice f-notice--danger" role="alert">{errorMessage(native.error)}</p>
          ) : (
            <div className="f-dialog-actions">
              <StatusBadge tone={native.data?.enabled ? "success" : "neutral"}>
                {native.data?.enabled
                  ? t("gateway.security.nativeEnabledTag")
                  : t("gateway.nativeResources.status.disabled")}
              </StatusBadge>
              <span className="f-field__hint">
                {t("gateway.security.nativeCounts", {
                  resources: native.data?.items.length ?? 0,
                  patches: native.data?.patchCount ?? 0,
                })}
              </span>
              <Button
                size="small"
                variant="secondary"
                busy={toggleNative.isPending}
                onClick={() => toggleNative.mutate(!native.data?.enabled)}
              >
                {native.data?.enabled
                  ? t("gateway.security.nativeDisable")
                  : t("gateway.security.nativeEnable")}
              </Button>
            </div>
          )}
        </section>

        <section className="f-dialog-section">
          <h3>{t("gateway.security.pluginInstallTitle")}</h3>
          <p className="f-field__hint">{t("gateway.security.pluginInstallHint")}</p>
          <div className="f-dialog-actions">
            <StatusBadge tone={deployment.pluginInstallationsEnabled ? "success" : "neutral"}>
              {deployment.pluginInstallationsEnabled
                ? t("gateway.security.pluginInstallEnabledTag")
                : t("gateway.security.pluginInstallDisabledTag")}
            </StatusBadge>
            <Button
              size="small"
              variant="secondary"
              busy={toggleInstallations.isPending}
              onClick={() => toggleInstallations.mutate(!deployment.pluginInstallationsEnabled)}
            >
              {deployment.pluginInstallationsEnabled
                ? t("gateway.security.pluginInstallDisable")
                : t("gateway.security.pluginInstallEnable")}
            </Button>
            <Button size="small" variant="quiet" onClick={() => setStreamOpen(true)}>
              {t("gateway.security.streamProfile")}
            </Button>
          </div>
        </section>
      </div>

      {streamOpen ? (
        <StreamProfileDialog
          deploymentId={deployment.id}
          deploymentName={deployment.name}
          canWrite
          onClose={() => setStreamOpen(false)}
        />
      ) : null}
    </Modal>
  );
}
