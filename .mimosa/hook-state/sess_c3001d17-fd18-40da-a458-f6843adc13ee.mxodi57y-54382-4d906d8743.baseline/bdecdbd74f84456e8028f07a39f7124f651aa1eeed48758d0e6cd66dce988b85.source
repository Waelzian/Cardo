import { useMutation } from "@tanstack/react-query";
import { useEffect } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import type { Server, ServerEnrollmentToken } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { CopyButton } from "@/shared/components/ui/CopyButton";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

function shellQuote(value: string): string {
  return `'${value.replace(/'/g, "'\\''")}'`;
}

function enrollCommand(server: Server, token: ServerEnrollmentToken): string {
  const name = server.hostname || server.name;
  const parts = [
    `CARDO_ENROLL_TOKEN=${shellQuote(token.token)}`,
    "cardo-agent enroll",
    "--role server",
    `--panel ${shellQuote(token.panelUrl)}`,
    `--name ${shellQuote(name)}`,
  ];

  if (token.serverCertificateSha256) {
    parts.push(`--server-cert-sha256 ${shellQuote(token.serverCertificateSha256)}`);
  }

  return parts.join(" ");
}

export function ServerEnrollDialog({ server, onClose }: {
  server: Server;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const mutation = useMutation({
    mutationFn: () => serversApi.createEnrollmentToken(server.id),
    onError: (err) => notify("error", `${t("servers.enroll.failed")} ${errorMessage(err)}`),
  });

  useEffect(() => {
    mutation.mutate();
    // 打开即签发一次；重复打开会得到新的 token。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [server.id]);

  const token = mutation.data;

  return (
    <Modal
      title={t("servers.enroll.title")}
      description={t("servers.enroll.description")}
      wide
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      {mutation.isPending || (!token && !mutation.isError) ? (
        <FormSkeleton label={t("servers.enroll.generating")} fields={3} columns={1} />
      ) : mutation.isError || !token ? (
        <div className="f-load-error" role="alert">
          <h2>{t("servers.enroll.failed")}</h2>
          <p>{errorMessage(mutation.error)}</p>
          <Button size="small" onClick={() => mutation.mutate()}>{t("common.retry")}</Button>
        </div>
      ) : (
        <div className="f-form-grid">
          <div className="f-field">
            <div className="f-field__label-row">
              <span className="f-field__label">{t("servers.enroll.token")}</span>
            </div>
            <div className="workspace-tags">
              <code className="servers-mono">{token.token}</code>
              <CopyButton value={token.token} />
            </div>
          </div>

          <div className="f-field">
            <span className="f-field__label">{t("servers.enroll.expires")}</span>
            <p className="servers-mono">{formatDateTime(token.expiresAt, lang)}</p>
          </div>

          <div className="f-field">
            <span className="f-field__label">{t("servers.enroll.panel")}</span>
            <p className="servers-mono">{token.panelUrl}</p>
          </div>

          <div className="f-field">
            <div className="f-field__label-row">
              <span className="f-field__label">{t("servers.enroll.command")}</span>
              <CopyButton value={enrollCommand(server, token)} />
            </div>
            <pre className="servers-log-pre">{enrollCommand(server, token)}</pre>
            <p className="f-field__hint">{t("servers.enroll.hint")}</p>
          </div>
        </div>
      )}
    </Modal>
  );
}
