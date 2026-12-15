import { useQuery } from "@tanstack/react-query";
import { instancesApi } from "@/panel/api";
import type { MessageKey } from "@/shared/i18n/messages";
import { actionReasonText } from "../shared/capabilityReason";

type Translate = (key: MessageKey, params?: Record<string, string | number>) => string;

/** 取部署内首个启用实例的能力决策，用于禁用四层监听应用/回滚并显示原因。 */
export function useStreamCapabilityReason(deploymentId: string, t: Translate): string | null {
  const instances = useQuery({
    queryKey: ["gateway-instances", deploymentId],
    queryFn: () => instancesApi.list(deploymentId),
    staleTime: 10_000,
  });
  const primary = instances.data?.items.find((item) => item.enabled) ?? instances.data?.items[0];
  const capabilities = useQuery({
    queryKey: ["gateway-instance-capabilities", primary?.id],
    queryFn: () => instancesApi.capabilities(primary!.id),
    enabled: Boolean(primary),
    staleTime: 10_000,
  });
  const action = capabilities.data?.actions.find((item) => item.operation === "stream_apply");
  return actionReasonText(t, action);
}
