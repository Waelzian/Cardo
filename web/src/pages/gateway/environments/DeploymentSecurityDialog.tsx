import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import {
  deploymentsApi,
  errorMessage,
  nativeResourcesApi,
  pluginInstallationsApi,
  unsafePluginsApi,
} from "@/api";
import type { DeploymentSummary } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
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
      footer={
        <button type="button" className="btn" onClick={onClose}>
          {t("common.close")}
        </button>
      }
    >
      <h3>{t("gateway.security.identityMode")}</h3>
      <p className="hint">{t("gateway.security.identityModeHint")}</p>
      <div className="form-grid form-grid--single">
        <Field label={t("gateway.security.mode")} htmlFor="gateway-identity-mode">
          <div className="field">
            <select
              id="gateway-identity-mode"
              value={mode}
              onChange={(event) => setMode(event.target.value as DeploymentSummary["identityMode"])}
            >
              <option value="cardo">{t("gateway.security.modeCardo")}</option>
              <option value="native">{t("gateway.security.modeNative")}</option>
              <option value="hybrid">{t("gateway.security.modeHybrid")}</option>
            </select>
          </div>
        </Field>
      </div>
      {error ? <p className="notice notice--error">{error}</p> : null}
      <div className="form-actions">
        <button
          type="button"
          className="btn btn-primary"
          disabled={changeMode.isPending || mode === deployment.identityMode}
          onClick={() => {
            setError(null);
            changeMode.mutate();
          }}
        >
          {changeMode.isPending ? t("common.saving") : t("gateway.security.saveMode")}
        </button>
      </div>

      <h3 style={{ marginTop: 24 }}>{t("gateway.security.unsafeTitle")}</h3>
      <p className="hint">{t("gateway.security.unsafeHint")}</p>

      {unsafe.isLoading ? (
        <p className="hint">{t("common.loading")}</p>
      ) : unsafe.data?.enabled ? (
        <div className="form-actions">
          <span className="tag">{t("gateway.security.unsafeEnabledTag")}</span>
          <button
            type="button"
            className="btn btn-small"
            disabled={disableUnsafe.isPending}
            onClick={() => disableUnsafe.mutate()}
          >
            {t("gateway.security.unsafeDisable")}
          </button>
        </div>
      ) : pending ? (
        <div className="stack">
          <p className="hint">
            {t("gateway.security.unsafePending", { name: pending.requestedByName })}
          </p>
          <p className="hint tnum">
            {new Date(pending.requestedAt).toLocaleString(lang === "zh" ? "zh-CN" : "en-US")}
          </p>
          {canApprove ? (
            <button
              type="button"
              className="btn btn-primary"
              disabled={approveUnsafe.isPending}
              onClick={() => approveUnsafe.mutate(pending.id)}
            >
              {t("gateway.security.unsafeApprove")}
            </button>
          ) : (
            <p className="hint">{t("gateway.security.unsafeWaitOther")}</p>
          )}
        </div>
      ) : (
        <div className="form-grid form-grid--single">
          <Field label={t("gateway.security.unsafeNote")} htmlFor="gateway-unsafe-note">
            <div className="field">
              <input
                id="gateway-unsafe-note"
                value={note}
                onChange={(event) => setNote(event.target.value)}
                placeholder={t("gateway.security.unsafeNotePlaceholder")}
              />
            </div>
          </Field>
          <button
            type="button"
            className="btn"
            disabled={requestUnsafe.isPending}
            onClick={() => requestUnsafe.mutate()}
          >
            {requestUnsafe.isPending ? t("common.saving") : t("gateway.security.unsafeRequest")}
          </button>
        </div>
      )}

      <h3 style={{ marginTop: 24 }}>{t("gateway.security.nativeTitle")}</h3>
      <p className="hint">{t("gateway.security.nativeHint")}</p>

      {native.isLoading ? (
        <p className="hint">{t("common.loading")}</p>
      ) : (
        <div className="form-actions">
          <span className="tag">
            {native.data?.enabled
              ? t("gateway.security.nativeEnabledTag")
              : t("gateway.nativeResources.status.disabled")}
          </span>
          <span className="hint tnum">
            {t("gateway.security.nativeCounts", {
              resources: native.data?.items.length ?? 0,
              patches: native.data?.patchCount ?? 0,
            })}
          </span>
          <button
            type="button"
            className="btn btn-small"
            disabled={toggleNative.isPending || native.isError}
            onClick={() => toggleNative.mutate(!native.data?.enabled)}
          >
            {toggleNative.isPending
              ? t("common.saving")
              : native.data?.enabled
                ? t("gateway.security.nativeDisable")
                : t("gateway.security.nativeEnable")}
          </button>
        </div>
      )}

      <h3 style={{ marginTop: 24 }}>{t("gateway.security.pluginInstallTitle")}</h3>
      <p className="hint">{t("gateway.security.pluginInstallHint")}</p>
      <div className="form-actions">
        <span className="tag">
          {deployment.pluginInstallationsEnabled
            ? t("gateway.security.pluginInstallEnabledTag")
            : t("gateway.security.pluginInstallDisabledTag")}
        </span>
        <button
          type="button"
          className="btn btn-small"
          disabled={toggleInstallations.isPending}
          onClick={() => toggleInstallations.mutate(!deployment.pluginInstallationsEnabled)}
        >
          {toggleInstallations.isPending
            ? t("common.saving")
            : deployment.pluginInstallationsEnabled
              ? t("gateway.security.pluginInstallDisable")
              : t("gateway.security.pluginInstallEnable")}
        </button>
        <button type="button" className="btn btn-small" onClick={() => setStreamOpen(true)}>
          {t("gateway.security.streamProfile")}
        </button>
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
