import { useMutation, useQueryClient } from "@tanstack/react-query";
import { errorMessage, serversApi } from "@/panel/api";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function useServerCommand(serverId: string) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (input: {
      action: string;
      target: string;
      reason?: string | null;
      parametersJson?: string | null;
    }) =>
      serversApi.createCommand(
        serverId,
        input.action,
        input.target,
        input.reason ?? null,
        input.parametersJson ?? null,
      ),
    onSuccess: (command) => {
      notify("success", t(
        command.status === "pending_approval"
          ? "servers.inventory.approvalQueued"
          : "servers.inventory.commandQueued",
      ));
      queryClient.invalidateQueries({ queryKey: ["server-commands", serverId] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });
}
