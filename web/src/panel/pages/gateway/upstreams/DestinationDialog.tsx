import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { clustersApi, errorMessage, fieldError } from "@/panel/api";
import type { Destination } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function DestinationDialog({ clusterId, destination, onClose, onSaved }: {
  clusterId: string;
  destination: Destination | null;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [host, setHost] = useState(destination?.host ?? "");
  const [port, setPort] = useState(destination?.port ?? 8080);
  const [weight, setWeight] = useState(destination?.weight ?? 1);
  const [enabled, setEnabled] = useState(destination?.enabled ?? true);
  const [error, setError] = useState<unknown>(null);

  const mutation = useMutation({
    mutationFn: () => {
      const payload = { host: host.trim(), port, weight, enabled };
      return destination
        ? clustersApi.updateDestination(destination.id, { ...payload, version: destination.version ?? "" })
        : clustersApi.createDestination(clusterId, payload);
    },
    onSuccess: () => {
      notify("success", t(destination
        ? "gateway.upstreams.destinationUpdated"
        : "gateway.upstreams.destinationCreated"));
      onSaved();
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(destination ? "gateway.upstreams.destinations.title" : "gateway.upstreams.destinations.add")}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!host.trim()}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField id="gateway-destination-host" label={t("gateway.upstreams.destinations.host")}
          required error={fieldError(error, "host")}>
          <Input value={host} onChange={(event) => setHost(event.target.value)}
            placeholder="10.0.0.10" autoFocus />
        </FormField>

        <FormField id="gateway-destination-port" label={t("gateway.upstreams.destinations.port")}>
          <Input type="number" min={1} max={65535} value={port}
            onChange={(event) => setPort(Number(event.target.value))} />
        </FormField>

        <FormField id="gateway-destination-weight" label={t("gateway.upstreams.destinations.weight")}>
          <Input type="number" min={1} max={1000} value={weight}
            onChange={(event) => setWeight(Number(event.target.value))} />
        </FormField>

        <FormField id="gateway-destination-enabled" label={t("common.enabled")}>
          <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
        </FormField>
      </div>
    </Modal>
  );
}
