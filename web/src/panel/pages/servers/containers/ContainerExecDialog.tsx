import { useMutation } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { errorMessage, serversApi, webSocketUrl } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { closeOrphanTicket } from "../terminalTicket";
import { TerminalView } from "../TerminalView";
import "../../apps/ExposeToGatewayDialog.css";

type Active = { url: string; ticket: string };

/** 容器内交互终端：复用服务器终端通道，TerminalOpen 携带容器 ID。 */
export function ContainerExecDialog({ serverId, containerId, onClose }: {
  serverId: string;
  containerId: string;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [shell, setShell] = useState("sh");
  const [user, setUser] = useState("");
  const [active, setActive] = useState<Active | null>(null);
  const [ended, setEnded] = useState(false);
  const aliveRef = useRef(true);
  const operationRef = useRef(0);

  useEffect(() => {
    aliveRef.current = true;
    return () => {
      aliveRef.current = false;
      operationRef.current += 1;
    };
  }, []);

  const closeDialog = () => {
    operationRef.current += 1;
    onClose();
  };

  const start = useMutation({
    mutationFn: async () => {
      const generation = operationRef.current;
      const ticket = await serversApi.createTerminalSession(serverId, 120, 32, {
        containerId,
        shell,
        user: user.trim() || undefined,
      });
      return { ticket, generation };
    },
    onSuccess: ({ ticket, generation }) => {
      if (!aliveRef.current || generation !== operationRef.current) {
        closeOrphanTicket(ticket);
        return;
      }
      setActive({ url: webSocketUrl(ticket.webSocketUrl), ticket: ticket.ticket });
      setEnded(false);
    },
    onError: (error) => {
      if (aliveRef.current) {
        notify("error", errorMessage(error));
      }
    },
  });

  return (
    <Modal
      title={t("containers.exec.title")}
      description={t("containers.exec.subtitle", { id: containerId.slice(0, 12) })}
      wide
      onClose={closeDialog}
      footer={<Button variant="quiet" onClick={closeDialog}>{t("common.close")}</Button>}
    >
      {active ? (
        <div className="containers-exec">
          <TerminalView
            url={active.url}
            ticket={active.ticket}
            onClose={() => { setEnded(true); setActive(null); notify("info", t("servers.terminal.ended")); }}
          />
          {ended ? <p className="f-field__hint">{t("servers.terminal.ended")}</p> : null}
        </div>
      ) : (
        <div className="f-stack">
          <div className="expose-pair">
            <FormField id="exec-shell" label={t("containers.exec.shell")}>
              <Select value={shell} onChange={(event) => setShell(event.target.value)}>
                <option value="sh">/bin/sh</option>
                <option value="bash">/bin/bash</option>
                <option value="zsh">/bin/zsh</option>
              </Select>
            </FormField>
            <FormField id="exec-user" label={t("containers.exec.user")} hint={t("containers.exec.userHint")}>
              <Input value={user} placeholder="root" onChange={(event) => setUser(event.target.value)} />
            </FormField>
          </div>
          {start.isError ? <p className="f-form-error" role="alert">{errorMessage(start.error)}</p> : null}
          {ended ? <EmptyState title={t("servers.terminal.ended")} /> : null}
          <div>
            <Button variant="primary" busy={start.isPending} onClick={() => start.mutate()}>
              {t("containers.exec.open")}
            </Button>
          </div>
        </div>
      )}
    </Modal>
  );
}
