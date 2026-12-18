import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import type { Server } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { FormField, Switch } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { ServerEnrollDialog } from "../ServerEnrollDialog";

export function ServerSecurityTab({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "servers.write");
  const [enroll, setEnroll] = useState(false);
  const [revoking, setRevoking] = useState(false);

  const certificate = useQuery({
    queryKey: ["server-certificate", server.id],
    queryFn: () => serversApi.certificate(server.id),
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["server", server.id] });
    queryClient.invalidateQueries({ queryKey: ["server-certificate", server.id] });
    queryClient.invalidateQueries({ queryKey: ["servers-list"] });
  };

  const toggle = useMutation({
    mutationFn: (readOnly: boolean) => serversApi.update(server.id, {
      name: server.name,
      hostname: server.hostname,
      displayAddress: server.displayAddress,
      privateIp: server.privateIp,
      tunnelIp: server.tunnelIp,
      publicIp: server.publicIp,
      tags: server.tags,
      readOnly,
      maintenanceMode: server.maintenanceMode,
      filesEnabled: server.filesEnabled,
      terminalEnabled: server.terminalEnabled,
      approvalActions: server.approvalActions,
      status: server.status,
    }),
    onSuccess: (updated) => {
      queryClient.setQueryData(["server", server.id], updated);
      notify("success", t("servers.updated"));
      invalidate();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const revoke = useMutation({
    mutationFn: () => serversApi.revokeAgent(server.id),
    onSuccess: () => {
      notify("success", t("servers.security.revoked"));
      setRevoking(false);
      invalidate();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const cert = certificate.data;

  return (
    <>
      <WorkspaceSection title={t("servers.security.readOnly")} description={t("servers.security.readOnlyHint")}>
        <FormField id="server-security-readonly" label={t("servers.security.toggleReadOnly")}>
          <Switch
            checked={server.readOnly}
            disabled={!canWrite || toggle.isPending}
            onChange={(event) => toggle.mutate(event.target.checked)}
          />
        </FormField>
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.security.certificate")}>
        {certificate.isLoading ? (
          <p className="servers-note">{t("common.loading")}</p>
        ) : certificate.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("common.loadFailed")}</h2>
            <p>{errorMessage(certificate.error)}</p>
            <Button size="small" onClick={() => { void certificate.refetch(); }}>
              {t("common.retry")}
            </Button>
          </div>
        ) : !cert ? (
          <p className="servers-note" role="status">{t("servers.security.notEnrolled")}</p>
        ) : cert.revokedAt ? (
          <div role="status">
            <p className="servers-note">{t("servers.security.revokedState")}</p>
            <dl className="servers-spec-grid">
              <div><dt>{t("servers.security.serial")}</dt><dd className="servers-mono">{cert.serial}</dd></div>
              <div>
                <dt>{t("servers.security.revokedAt")}</dt>
                <dd>{formatDateTime(cert.revokedAt, lang)}</dd>
              </div>
            </dl>
            <p className="servers-note">{t("servers.security.revokedHint")}</p>
          </div>
        ) : (
          <dl className="servers-spec-grid">
            <div><dt>{t("servers.security.serial")}</dt><dd className="servers-mono">{cert.serial}</dd></div>
            <div><dt>{t("servers.security.issuedAt")}</dt><dd>{formatDateTime(cert.issuedAt, lang)}</dd></div>
            <div><dt>{t("servers.security.expiresAt")}</dt><dd>{formatDateTime(cert.expiresAt, lang)}</dd></div>
            {cert.previousSerial ? (
              <div>
                <dt>{t("servers.security.previousSerial")}</dt>
                <dd className="servers-mono">{cert.previousSerial}</dd>
              </div>
            ) : null}
          </dl>
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.security.title")} description={t("servers.security.reissueHint")}>
        <div className="workspace-inline-actions">
          <Button variant="secondary" disabled={!canWrite} onClick={() => setEnroll(true)}>
            {t("servers.security.reissue")}
          </Button>
          <Button
            variant="danger"
            disabled={!canWrite || !cert || cert.revokedAt !== null}
            onClick={() => setRevoking(true)}
          >
            {t("servers.security.revoke")}
          </Button>
        </div>
      </WorkspaceSection>

      {enroll ? <ServerEnrollDialog server={server} onClose={() => setEnroll(false)} /> : null}

      {revoking ? (
        <ConfirmDialog
          title={t("servers.security.revoke")}
          message={t("servers.security.revokeConfirm")}
          busy={revoke.isPending}
          onConfirm={() => revoke.mutate()}
          onClose={() => setRevoking(false)}
        />
      ) : null}
    </>
  );
}
