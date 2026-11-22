import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { clustersApi, errorMessage, fieldError } from "@/api";
import type { Destination } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

export function DestinationDialog({
  clusterId,
  destination,
  onClose,
  onSaved,
}: {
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
        ? clustersApi.updateDestination(destination.id, {
            ...payload,
            version: destination.version ?? "",
          })
        : clustersApi.createDestination(clusterId, payload);
    },
    onSuccess: () => {
      notify(
        "success",
        t(
          destination
            ? "gateway.upstreams.destinationUpdated"
            : "gateway.upstreams.destinationCreated",
        ),
      );
      onSaved();
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(
        destination
          ? "gateway.upstreams.destinations.title"
          : "gateway.upstreams.destinations.add",
      )}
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
            disabled={mutation.isPending || !host.trim()}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field
          label={t("gateway.upstreams.destinations.host")}
          htmlFor="gateway-destination-host"
          error={fieldError(error, "host")}
        >
          <div className="field">
            <input
              id="gateway-destination-host"
              value={host}
              onChange={(event) => setHost(event.target.value)}
              placeholder="10.0.0.10"
              autoFocus
            />
          </div>
        </Field>

        <Field label={t("gateway.upstreams.destinations.port")} htmlFor="gateway-destination-port">
          <div className="field">
            <input
              id="gateway-destination-port"
              type="number"
              min={1}
              max={65535}
              value={port}
              onChange={(event) => setPort(Number(event.target.value))}
            />
          </div>
        </Field>

        <Field label={t("gateway.upstreams.destinations.weight")} htmlFor="gateway-destination-weight">
          <div className="field">
            <input
              id="gateway-destination-weight"
              type="number"
              min={1}
              max={1000}
              value={weight}
              onChange={(event) => setWeight(Number(event.target.value))}
            />
          </div>
        </Field>

        <label className="check">
          <input
            type="checkbox"
            checked={enabled}
            onChange={(event) => setEnabled(event.target.checked)}
          />
          <span>{t("common.enabled")}</span>
        </label>
      </div>
    </Modal>
  );
}
