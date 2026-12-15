import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage, fieldError, serversApi } from "@/panel/api";
import type { DeploymentSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  DeploymentWizardBasicStep,
  DeploymentWizardInstanceStep,
} from "./DeploymentWizardSteps";
import {
  buildInitialInstance,
  coordinatesValid,
  initialWizardState,
  normalizeKindChange,
  parseStreamRange,
  wizardStepValid,
  type DeploymentWizardState,
} from "./deploymentWizardModel";

/** 新建网关部署：先基本信息，再实例与端点；也可留待代理入网后登记。 */
export function DeploymentWizardDialog({
  onClose,
  onSaved,
}: {
  onClose: () => void;
  onSaved: (deployment: DeploymentSummary) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [step, setStep] = useState<1 | 2>(1);
  const [state, setState] = useState<DeploymentWizardState>(() => initialWizardState());
  const [error, setError] = useState<unknown>(null);

  const servers = useQuery({
    queryKey: ["servers", "gateway-host-options"],
    queryFn: () => serversApi.list({ limit: 100 }),
    staleTime: 60_000,
    retry: false,
  });

  const patch = (value: Partial<DeploymentWizardState>) => {
    setState((current) => {
      const next = { ...current, ...value };
      return "kind" in value
        ? normalizeKindChange(next, value.kind as "managed" | "external")
        : next;
    });
  };

  const mutation = useMutation({
    mutationFn: () => {
      const lon = state.longitude.trim() ? Number(state.longitude) : null;
      const lat = state.latitude.trim() ? Number(state.latitude) : null;
      const initialInstance = buildInitialInstance(state);
      return deploymentsApi.create({
        name: state.name.trim(),
        adminUrl: state.adminUrl.trim(),
        dataPlaneUrl: state.dataPlaneUrl.trim() || null,
        regionLabel: state.regionLabel.trim() || null,
        longitude: lon,
        latitude: lat,
        adminKey: state.adminKey.trim(),
        viewerKey: state.viewerKey.trim(),
        sortOrder: state.sortOrder,
        kind: state.kind,
        identityMode: state.identityMode,
        certificatePushEnabled: state.certificatePush,
        cardoAuthVersion: state.cardoAuthVersion.trim() || null,
        hostNodeId: state.hostNodeId || null,
        initialInstance,
      });
    },
    onSuccess: (saved) => {
      notify("success", t("gateway.environments.deploymentCreated"));
      onSaved(saved);
    },
    onError: (err) => setError(err),
  });

  const stepOneValid = wizardStepValid(state, 1);
  const stepTwoValid = wizardStepValid(state, 2);
  const range = parseStreamRange(state.streamPortRangeStart, state.streamPortRangeEnd);
  const errors = (field: string) => {
    const direct = fieldError(error, field);
    if (direct) return direct;
    if (field === "streamPortRange" && !range.valid) {
      return "四层端口段必须是合法的起止端口（1-65535，起始不大于结束）。";
    }
    if (field === "latitude" && !coordinatesValid(state.longitude, state.latitude)) {
      return t("gateway.environments.coordinatesInvalid");
    }
    return null;
  };

  return (
    <Modal
      title={t("gateway.environments.createDeploymentTitle")}
      onClose={onClose}
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          {step === 2 ? (
            <Button variant="secondary" onClick={() => setStep(1)}>{t("common.back")}</Button>
          ) : null}
          {step === 1 ? (
            <Button variant="primary" disabled={!stepOneValid} onClick={() => setStep(2)}>
              {t("common.next")}
            </Button>
          ) : (
            <Button
              variant="primary"
              busy={mutation.isPending}
              disabled={!stepTwoValid}
              onClick={() => mutation.mutate()}
            >
              {mutation.isPending ? t("common.saving") : t("common.save")}
            </Button>
          )}
        </>
      }
    >
      <div className="f-stack">
        <p className="f-field__hint">
          {step === 1
            ? t("gateway.deploymentWizard.stepBasic")
            : t("gateway.deploymentWizard.stepInstance")}
        </p>
        {error && !errors("name") && !errors("adminUrl") && !errors("adminKey") && !errors("viewerKey") ? (
          <p className="f-form-error" role="alert">{errorMessage(error)}</p>
        ) : null}
        {step === 1 ? (
          <DeploymentWizardBasicStep
            state={state}
            errors={errors}
            servers={servers.data?.items ?? []}
            onChange={patch}
          />
        ) : (
          <DeploymentWizardInstanceStep state={state} errors={errors} onChange={patch} />
        )}
      </div>
    </Modal>
  );
}
