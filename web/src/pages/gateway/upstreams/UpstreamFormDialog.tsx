import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { clustersApi, errorMessage, fieldError } from "@/api";
import type { UpstreamCluster } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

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
  const [name, setName] = useState(cluster?.name ?? "");
  const [description, setDescription] = useState(cluster?.description ?? "");
  const [scheme, setScheme] = useState(cluster?.scheme ?? "http");
  const [lbType, setLbType] = useState(cluster?.lbType ?? "roundrobin");
  const [passHost, setPassHost] = useState(cluster?.passHost ?? "node");
  const [upstreamHost, setUpstreamHost] = useState(cluster?.upstreamHost ?? "");
  const [connectTimeout, setConnectTimeout] = useState(cluster?.connectTimeout ?? 6);
  const [sendTimeout, setSendTimeout] = useState(cluster?.sendTimeout ?? 60);
  const [readTimeout, setReadTimeout] = useState(cluster?.readTimeout ?? 60);
  const [retries, setRetries] = useState(cluster?.retries ?? 1);
  const [healthEnabled, setHealthEnabled] = useState(cluster?.healthCheckEnabled ?? false);
  const [healthPath, setHealthPath] = useState(cluster?.healthCheckPath ?? "/");
  const [healthInterval, setHealthInterval] = useState(cluster?.healthCheckInterval ?? 5);
  const [healthTimeout, setHealthTimeout] = useState(cluster?.healthCheckTimeout ?? 3);
  const [healthHealthy, setHealthHealthy] = useState(cluster?.healthCheckHealthy ?? 2);
  const [healthUnhealthy, setHealthUnhealthy] = useState(cluster?.healthCheckUnhealthy ?? 3);
  const [error, setError] = useState<unknown>(null);

  const mutation = useMutation({
    mutationFn: () => {
      const payload = {
        name: name.trim(),
        description: description.trim() || null,
        scheme,
        lbType,
        passHost,
        upstreamHost: upstreamHost.trim() || null,
        connectTimeout,
        sendTimeout,
        readTimeout,
        retries,
        healthCheckEnabled: healthEnabled,
        healthCheckPath: healthPath.trim(),
        healthCheckInterval: healthInterval,
        healthCheckTimeout: healthTimeout,
        healthCheckHealthy: healthHealthy,
        healthCheckUnhealthy: healthUnhealthy,
      };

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
            disabled={mutation.isPending || !name.trim()}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field
          label={t("common.name")}
          htmlFor="gateway-cluster-name"
          error={fieldError(error, "name")}
        >
          <div className="field">
            <input
              id="gateway-cluster-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              autoFocus
            />
          </div>
        </Field>

        <Field label={t("common.description")} htmlFor="gateway-cluster-description">
          <div className="field">
            <input
              id="gateway-cluster-description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>
        </Field>

        <Field label={t("gateway.upstreams.form.scheme")} htmlFor="gateway-cluster-scheme">
          <div className="field">
            <select value={scheme} onChange={(event) => setScheme(event.target.value)}>
              <option value="http">http</option>
              <option value="https">https</option>
            </select>
          </div>
        </Field>

        <Field label={t("gateway.upstreams.form.lbType")} htmlFor="gateway-cluster-lb">
          <div className="field">
            <select value={lbType} onChange={(event) => setLbType(event.target.value)}>
              <option value="roundrobin">roundrobin</option>
              <option value="least_conn">least_conn</option>
            </select>
          </div>
        </Field>

        <Field label={t("gateway.upstreams.form.passHost")} htmlFor="gateway-cluster-pass-host">
          <div className="field">
            <select value={passHost} onChange={(event) => setPassHost(event.target.value)}>
              <option value="node">node</option>
              <option value="rewrite">rewrite</option>
            </select>
          </div>
        </Field>

        {passHost === "rewrite" ? (
          <Field
            label={t("gateway.upstreams.form.upstreamHost")}
            htmlFor="gateway-cluster-upstream-host"
            error={fieldError(error, "upstreamHost")}
          >
            <div className="field">
              <input
                id="gateway-cluster-upstream-host"
                value={upstreamHost}
                onChange={(event) => setUpstreamHost(event.target.value)}
              />
            </div>
          </Field>
        ) : null}

        <Field label={t("gateway.upstreams.form.timeouts")} htmlFor="gateway-cluster-connect">
          <div className="form-inline">
            <div className="field">
              <input
                id="gateway-cluster-connect"
                type="number"
                step="0.001"
                value={connectTimeout}
                onChange={(event) => setConnectTimeout(Number(event.target.value))}
                aria-label={t("gateway.upstreams.form.connect")}
              />
            </div>
            <div className="field">
              <input
                type="number"
                step="0.001"
                value={sendTimeout}
                onChange={(event) => setSendTimeout(Number(event.target.value))}
                aria-label={t("gateway.upstreams.form.send")}
              />
            </div>
            <div className="field">
              <input
                type="number"
                step="0.001"
                value={readTimeout}
                onChange={(event) => setReadTimeout(Number(event.target.value))}
                aria-label={t("gateway.upstreams.form.read")}
              />
            </div>
          </div>
        </Field>

        <Field label={t("gateway.upstreams.form.retries")} htmlFor="gateway-cluster-retries">
          <div className="field">
            <input
              id="gateway-cluster-retries"
              type="number"
              min={0}
              max={5}
              value={retries}
              onChange={(event) => setRetries(Number(event.target.value))}
            />
          </div>
        </Field>

        <label className="check span-2">
          <input
            type="checkbox"
            checked={healthEnabled}
            onChange={(event) => setHealthEnabled(event.target.checked)}
          />
          <span>{t("gateway.upstreams.form.healthEnabled")}</span>
        </label>

        {healthEnabled ? (
          <>
            <Field label={t("gateway.upstreams.form.healthPath")} htmlFor="gateway-cluster-health-path">
              <div className="field">
                <input
                  id="gateway-cluster-health-path"
                  value={healthPath}
                  onChange={(event) => setHealthPath(event.target.value)}
                />
              </div>
            </Field>
            <Field label={t("gateway.upstreams.form.healthInterval")} htmlFor="gateway-cluster-health-interval">
              <div className="field">
                <input
                  id="gateway-cluster-health-interval"
                  type="number"
                  min={1}
                  value={healthInterval}
                  onChange={(event) => setHealthInterval(Number(event.target.value))}
                />
              </div>
            </Field>
            <Field label={t("gateway.upstreams.form.healthTimeout")} htmlFor="gateway-cluster-health-timeout">
              <div className="field">
                <input
                  id="gateway-cluster-health-timeout"
                  type="number"
                  min={1}
                  value={healthTimeout}
                  onChange={(event) => setHealthTimeout(Number(event.target.value))}
                />
              </div>
            </Field>
            <Field label={t("gateway.upstreams.form.healthHealthy")} htmlFor="gateway-cluster-health-healthy">
              <div className="field">
                <input
                  id="gateway-cluster-health-healthy"
                  type="number"
                  min={1}
                  value={healthHealthy}
                  onChange={(event) => setHealthHealthy(Number(event.target.value))}
                />
              </div>
            </Field>
            <Field label={t("gateway.upstreams.form.healthUnhealthy")} htmlFor="gateway-cluster-health-unhealthy">
              <div className="field">
                <input
                  id="gateway-cluster-health-unhealthy"
                  type="number"
                  min={1}
                  value={healthUnhealthy}
                  onChange={(event) => setHealthUnhealthy(Number(event.target.value))}
                />
              </div>
            </Field>
          </>
        ) : null}
      </div>
    </Modal>
  );
}
