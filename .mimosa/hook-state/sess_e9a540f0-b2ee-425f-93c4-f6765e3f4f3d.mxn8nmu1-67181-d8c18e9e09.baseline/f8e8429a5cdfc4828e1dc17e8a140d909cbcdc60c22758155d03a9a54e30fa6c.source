import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, usersApi } from "@/panel/api";
import type { InvitationInfo } from "@/shared/api/types";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export type InvitationNotice = {
  userName: string;
  info: InvitationInfo;
};

export function useUserActions() {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [invitation, setInvitation] = useState<InvitationNotice | null>(null);

  function invalidate(userId?: string) {
    queryClient.invalidateQueries({ queryKey: ["users"] });
    queryClient.invalidateQueries({ queryKey: ["user-counts"] });
    queryClient.invalidateQueries({ queryKey: ["overview"] });
    if (userId) {
      queryClient.invalidateQueries({ queryKey: ["user", userId] });
    }
  }

  const setStatus = useMutation({
    mutationFn: ({ userId, status }: { userId: string; status: "active" | "disabled" }) =>
      usersApi.setStatus(userId, status),
    onSuccess: (_, variables) => {
      notify("success", t("users.statusChanged"));
      invalidate(variables.userId);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const resetMfa = useMutation({
    mutationFn: (userId: string) => usersApi.resetMfa(userId),
    onSuccess: (_, userId) => {
      notify("success", t("users.mfaReset"));
      invalidate(userId);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const remove = useMutation({
    mutationFn: (userId: string) => usersApi.remove(userId),
    onSuccess: (_, userId) => {
      notify("success", t("users.deleted"));
      invalidate(userId);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const resend = useMutation({
    mutationFn: ({ userId }: { userId: string; userName: string }) =>
      usersApi.resendInvitation(userId),
    onSuccess: (info, variables) => {
      notify("success", t("users.invitationSent"));
      setInvitation({ userName: variables.userName, info });
      invalidate(variables.userId);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  return {
    setStatus,
    resetMfa,
    remove,
    resend,
    invitation,
    showInvitation: (notice: InvitationNotice) => setInvitation(notice),
    clearInvitation: () => setInvitation(null),
  };
}
