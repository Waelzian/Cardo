import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useRef } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import { createIdempotencyKey } from "@/panel/api/servers/shared";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

interface CommandInput {
  action: string;
  target: string;
  reason?: string | null;
  parametersJson?: string | null;
}

export function useServerCommand(serverId: string) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const pending = useRef<{ signature: string; key: string } | null>(null);

  return useMutation({
    mutationFn: (input: CommandInput) => {
      const signature = JSON.stringify([
        input.action,
        input.target,
        input.reason ?? null,
        input.parametersJson ?? null,
      ]);
      if (!pending.current || pending.current.signature !== signature) {
        pending.current = { signature, key: createIdempotencyKey() };
      }
      return serversApi.createCommand(
        serverId,
        input.action,
        input.target,
        input.reason ?? null,
        input.parametersJson ?? null,
        pending.current.key,
      );
    },
    onSuccess: (command) => {
      pending.current = null;
      notify("success", t(
        command.status === "pending_approval"
          ? "servers.inventory.approvalQueued"
          : "servers.inventory.commandQueued",
      ));
      queryClient.invalidateQueries({ queryKey: ["server-commands", serverId] });
      queryClient.invalidateQueries({ queryKey: ["servers-summary"] });
      queryClient.invalidateQueries({ queryKey: ["overview"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });
}
