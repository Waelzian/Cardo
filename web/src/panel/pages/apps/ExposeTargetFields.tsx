import { FormField, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ExposeTargetFields({
  gateways,
  gatewayId,
  onGatewayId,
  ports,
  portIndex,
  onPortChange,
  protocol,
  onProtocol,
}: {
  gateways: readonly { id: string; name: string; hostNodeName?: string | null }[];
  gatewayId: string;
  onGatewayId: (value: string) => void;
  ports: readonly { hostPort: number; containerPort: number; protocol: string; label?: string }[];
  portIndex: number;
  onPortChange: (index: number) => void;
  protocol: "http" | "tcp" | "udp";
  onProtocol: (value: "http" | "tcp" | "udp") => void;
}) {
  const { t } = useI18n();

  return (
    <>
      <FormField id="expose-gateway" label={t("expose.gateway")} required>
        <Select value={gatewayId} onChange={(event) => onGatewayId(event.target.value)}>
          <option value="">{t("expose.gatewayNone")}</option>
          {gateways.map((item) => (
            <option key={item.id} value={item.id}>
              {item.name}{item.hostNodeName ? ` · ${item.hostNodeName}` : ""}
            </option>
          ))}
        </Select>
      </FormField>

      <div className="expose-pair">
        <FormField id="expose-port" label={t("expose.port")} required
          hint={ports.length === 0 ? t("expose.noPorts") : undefined}>
          <Select value={String(portIndex)} disabled={ports.length === 0}
            onChange={(event) => onPortChange(Number(event.target.value))}>
            {ports.map((item, index) => (
              <option key={`${item.hostPort}-${item.containerPort}-${index}`} value={index}>
                {item.label ? `${item.label} · ` : ""}{item.hostPort}→{item.containerPort}/{item.protocol}
              </option>
            ))}
          </Select>
        </FormField>

        <FormField id="expose-protocol" label={t("expose.protocol")} required>
          <Select value={protocol} onChange={(event) => onProtocol(event.target.value as typeof protocol)}>
            <option value="http">HTTP</option>
            <option value="tcp">TCP</option>
            <option value="udp">UDP</option>
          </Select>
        </FormField>
      </div>
    </>
  );
}
