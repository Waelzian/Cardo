import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { certificateBindingsApi, clustersApi, errorMessage, fieldError } from "@/panel/api";
import type { UpstreamCluster } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { UpstreamCoreFields } from "./form/UpstreamCoreFields";
import { UpstreamHealthFields } from "./form/UpstreamHealthFields";
import { UpstreamTlsFields } from "./form/UpstreamTlsFields";
import {
  buildClusterPayload,
  initialUpstreamForm,
  isUpstreamFormInvalid,
  type UpstreamFormState,
} from "./form/upstreamFormModel";

export function UpstreamFormDialog({
  deploymentId,
  cluster,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  cluster: UpstreamCluster | null;
  onClose: () => void;
  onSaved: (cluster: UpstreamCluster) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [state, setState] = useState<UpstreamFormState>(() => initialUpstreamForm(cluster));
  const [error, setError] = useState<unknown>(null);
  const patch = (value: Partial<UpstreamFormState>) =>
    setState((current) => ({ ...current, ...value }));

  const clientCertificates = useQuery({
    queryKey: ["certificate-bindings", "client-options", deploymentId],
    queryFn: () => certificateBindingsApi.list(deploymentId, { usage: "client", pageSize: 100 }),
    enabled: Boolean(deploymentId),
    staleTime: 30_000,
  });
  const clientCertList = clientCertificates.data?.items ?? [];
  const clientCertInvalid =
    Boolean(state.tlsClientCertBindingId)
    && clientCertificates.isSuccess
    && !clientCertList.some((item) => item.id === state.tlsClientCertBindingId);

  const mutation = useMutation({
    mutationFn: () => {
      const payload = buildClusterPayload(state);
      return cluster
        ? clustersApi.update(cluster.id, { ...payload, version: cluster.version ?? "" })
        : clustersApi.create(deploymentId, payload);
    },
    onSuccess: (saved) => {
      notify("success", t(cluster ? "gateway.upstreams.updated" : "gateway.upstreams.created"));
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(cluster ? "gateway.upstreams.form.edit" : "gateway.upstreams.form.create")}
      wide
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            onClick={() => mutation.mutate()}
            busy={mutation.isPending}
            disabled={clientCertInvalid || isUpstreamFormInvalid(state, cluster?.hasTlsCaCerts)}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <UpstreamCoreFields state={state} patch={patch} nameError={fieldError(error, "name")} />
      <details
        className="f-details"
        open={Boolean(cluster && (state.healthCheckEnabled || state.passiveHealthCheckEnabled))}
      >
        <summary>{t("gateway.upstreams.form.healthSection")}</summary>
        <UpstreamHealthFields state={state} patch={patch} />
      </details>
      <details
        className="f-details"
        open={Boolean(cluster && (state.tlsVerify !== "" || state.tlsClientCertBindingId || cluster.hasTlsCaCerts))}
      >
        <summary>{t("gateway.upstreams.form.tlsSection")}</summary>
        <UpstreamTlsFields
          state={state}
          patch={patch}
          clientCertificates={clientCertList}
          hasExistingCa={Boolean(cluster?.hasTlsCaCerts)}
          clientCertInvalid={clientCertInvalid}
        />
      </details>
    </Modal>
  );
}
