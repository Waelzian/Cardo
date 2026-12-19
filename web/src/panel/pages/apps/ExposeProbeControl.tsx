import { useMutation } from "@tanstack/react-query";
import { useEffect } from "react";
import { deploymentsApi, errorMessage } from "@/panel/api";
import type { NetworkProbeResult } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ExposeProbeControl({
  gatewayId,
  host,
  port,
}: {
  gatewayId: string;
  host: string | null;
  port: number | null;
}) {
  const { t } = useI18n();
  const mutation = useMutation<NetworkProbeResult, unknown, { id: string; host: string; port: number }>({
    mutationFn: ({ id, host: targetHost, port: targetPort }) =>
      deploymentsApi.probeTarget(id, { host: targetHost, port: targetPort }),
  });

  useEffect(() => {
    mutation.reset();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [gatewayId, host, port]);

  const canProbe = Boolean(gatewayId && host && port && port >= 1 && port <= 65535);
  const data = mutation.data;
  const viaLabel = data?.via === "agent"
    ? t("expose.probeViaAgent")
    : t("expose.probeViaControlPlane");

  return (
    <div className="f-stack">
      <div className="f-dialog-actions">
        <Button
          type="button"
          size="small"
          variant="secondary"
          busy={mutation.isPending}
          disabled={!canProbe}
          onClick={() => {
            if (!canProbe) return;
            mutation.mutate({ id: gatewayId, host: host!, port: port! });
          }}
        >
          {t("expose.probe")}
        </Button>
        {data?.reachable ? (
          <StatusBadge tone="success">
            {t("expose.probeOk", { ms: data.latencyMs, via: viaLabel })}
          </StatusBadge>
        ) : null}
      </div>
      {data && !data.reachable ? (
        <p className="f-form-error" role="alert">
          {t("expose.probeFailed", { via: viaLabel, reason: data.error ?? "error" })}
        </p>
      ) : null}
      {mutation.isError ? (
        <p className="f-form-error" role="alert">{errorMessage(mutation.error)}</p>
      ) : null}
    </div>
  );
}
