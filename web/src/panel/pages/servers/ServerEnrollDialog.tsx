import { useMutation } from "@tanstack/react-query";
import { useEffect, useRef } from "react";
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

function powerShellQuote(value: string): string {
  return `'${value.replace(/'/g, "''")}'`;
}

function enrollArguments(server: Server, token: ServerEnrollmentToken, quote: (value: string) => string): string[] {
  const name = server.hostname || server.name;
  const args = [
    "cardo-agent enroll",
    "--role server",
    `--panel ${quote(token.panelUrl)}`,
    `--name ${quote(name)}`,
  ];
  if (token.serverCertificateSha256) {
    args.push(`--server-cert-sha256 ${quote(token.serverCertificateSha256)}`);
  }
  return args;
}

function enrollCommand(server: Server, token: ServerEnrollmentToken): string {
  return [
    `CARDO_ENROLL_TOKEN=${shellQuote(token.token)}`,
    ...enrollArguments(server, token, shellQuote),
  ].join(" ");
}

function enrollCommandPowerShell(server: Server, token: ServerEnrollmentToken): string {
  return [
    `$env:CARDO_ENROLL_TOKEN=${powerShellQuote(token.token)};`,
    ...enrollArguments(server, token, powerShellQuote),
  ].join(" ");
}

export function ServerEnrollDialog({ server, onClose }: {
  server: Server;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const requestedRef = useRef<string | null>(null);
  const mutation = useMutation({
    mutationFn: () => serversApi.createEnrollmentToken(server.id),
    onError: (err) => notify("error", `${t("servers.enroll.failed")} ${errorMessage(err)}`),
  });

  useEffect(() => {
    if (requestedRef.current === server.id) {
      return;
    }
    requestedRef.current = server.id;
    mutation.mutate();
    // 打开即签发一次；重复打开会得到新的 token。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [server.id]);

  const token = mutation.data;
  const close = () => {
    if (!mutation.isPending) {
      onClose();
    }
  };

  return (
    <Modal
      title={t("servers.enroll.title")}
      description={t("servers.enroll.description")}
      wide
      onClose={close}
      footer={<Button variant="quiet" onClick={close} disabled={mutation.isPending}>{t("common.close")}</Button>}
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

          <div className="f-field f-span-2">
            <div className="f-field__label-row">
              <span className="f-field__label">{t("servers.enroll.panel")}</span>
            </div>
            <p className="servers-mono">{token.panelUrl}</p>
          </div>

          <div className="f-field f-span-2">
            <div className="f-field__label-row">
              <span className="f-field__label">{t("servers.enroll.command")} · Bash</span>
              <CopyButton value={enrollCommand(server, token)} />
            </div>
            <pre className="servers-log-pre">{enrollCommand(server, token)}</pre>
          </div>

          <div className="f-field f-span-2">
            <div className="f-field__label-row">
              <span className="f-field__label">{t("servers.enroll.command")} · PowerShell</span>
              <CopyButton value={enrollCommandPowerShell(server, token)} />
            </div>
            <pre className="servers-log-pre">{enrollCommandPowerShell(server, token)}</pre>
            <p className="f-field__hint">{t("servers.enroll.hint")}</p>
          </div>
        </div>
      )}
    </Modal>
  );
}
