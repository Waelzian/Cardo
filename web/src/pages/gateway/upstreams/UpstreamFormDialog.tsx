import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { certificatesApi, clustersApi, errorMessage, fieldError } from "@/api";
import type { UpstreamCluster } from "@/api/types";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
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
    queryKey: ["gateway-certificates", "client-options", deploymentId],
    queryFn: () => certificatesApi.list(deploymentId, { usage: "client", pageSize: 100 }),
    enabled: Boolean(deploymentId),
    staleTime: 30_000,
  });
  const clientCertList = clientCertificates.data?.items ?? [];
  const clientCertInvalid =
    Boolean(state.tlsClientCertId)
    && clientCertificates.isSuccess
    && !clientCertList.some((item) => item.id === state.tlsClientCertId);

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
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => mutation.mutate()}
            disabled={
              mutation.isPending
              || clientCertInvalid
              || isUpstreamFormInvalid(state, cluster?.hasTlsCaCerts)
            }
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <UpstreamCoreFields state={state} patch={patch} nameError={fieldError(error, "name")} />
      <UpstreamHealthFields state={state} patch={patch} />
      <UpstreamTlsFields
        state={state}
        patch={patch}
        clientCertificates={clientCertList}
        hasExistingCa={Boolean(cluster?.hasTlsCaCerts)}
        clientCertInvalid={clientCertInvalid}
      />
    </Modal>
  );
}
