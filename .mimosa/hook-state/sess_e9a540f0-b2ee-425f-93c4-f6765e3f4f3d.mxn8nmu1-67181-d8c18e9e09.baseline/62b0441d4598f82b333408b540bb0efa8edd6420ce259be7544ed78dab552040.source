import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Download, Upload } from "lucide-react";
import { useRef, useState } from "react";
import { errorMessage, pluginPacksApi } from "@/panel/api";
import type { PluginPack } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { formatDateTime } from "@/shared/lib/format";

export function PluginPackVersionsDialog({
  pack,
  canWrite,
  onClose,
}: {
  pack: PluginPack;
  canWrite: boolean;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const fileRef = useRef<HTMLInputElement>(null);
  const [error, setError] = useState<string | null>(null);

  const versions = useQuery({
    queryKey: ["gateway-plugin-pack-versions", pack.id],
    queryFn: () => pluginPacksApi.versions(pack.id),
  });

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-plugin-pack-versions", pack.id] });
    queryClient.invalidateQueries({ queryKey: ["gateway-plugin-packs"] });
  };

  const upload = useMutation({
    mutationFn: (file: File) => pluginPacksApi.upload(file, pack.id),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.versionUploaded"));
      setError(null);
      refresh();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const approve = useMutation({
    mutationFn: (versionId: string) => pluginPacksApi.approveVersion(pack.id, versionId),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.versionApproved"));
      refresh();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const revoke = useMutation({
    mutationFn: (versionId: string) => pluginPacksApi.revokeVersion(pack.id, versionId),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.versionRevoked"));
      refresh();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const items = versions.data?.items ?? [];

  return (
    <Modal
      title={t("gateway.pluginPacks.versionsTitle", { name: pack.name })}
      onClose={onClose}
      wide
      footer={<Button variant="secondary" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("gateway.pluginPacks.versionsHint")}</p>

        {canWrite ? (
          <div className="f-dialog-actions">
            <input
              ref={fileRef}
              type="file"
              accept=".tar.gz,application/gzip"
              hidden
              onChange={(event) => {
                const file = event.target.files?.[0];
                if (file) upload.mutate(file);
                event.target.value = "";
              }}
            />
            <Button
              size="small"
              busy={upload.isPending}
              onClick={() => fileRef.current?.click()}
            >
              <Upload size={14} strokeWidth={1.5} aria-hidden="true" />
              {upload.isPending ? t("common.saving") : t("gateway.pluginPacks.uploadVersion")}
            </Button>
            <span className="f-field__hint">{t("gateway.pluginPacks.uploadHint")}</span>
          </div>
        ) : null}

        {error ? <p className="f-notice f-notice--danger" role="alert">{error}</p> : null}

        {versions.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={4} rows={3} />
        ) : versions.isError ? (
          <p className="f-notice f-notice--danger" role="alert">{errorMessage(versions.error)}</p>
        ) : items.length === 0 ? (
          <p className="f-field__hint">{t("gateway.pluginPacks.noVersions")}</p>
        ) : (
          <div className="f-resource-scroll">
            <table className="f-resource-table">
              <thead>
                <tr>
                  <th scope="col">{t("gateway.pluginPacks.packageVersion")}</th>
                  <th scope="col">{t("gateway.pluginPacks.versionStatus")}</th>
                  <th scope="col">{t("gateway.pluginPacks.signature")}</th>
                  <th scope="col">{t("gateway.pluginPacks.uploadedAt")}</th>
                  <th scope="col"><span className="sr-only">{t("common.actions")}</span></th>
                </tr>
              </thead>
              <tbody>
                {items.map((version) => (
                  <tr key={version.id}>
                    <td>
                      <div className="f-cell-record">
                        <strong>{version.version}</strong>
                        {version.hasArchive ? null : <small>{t("gateway.pluginPacks.manifestOnly")}</small>}
                      </div>
                    </td>
                    <td>{t(`gateway.pluginPacks.version.${version.status}` as MessageKey)}</td>
                    <td>{t(`gateway.pluginPacks.signatureState.${version.signatureStatus}` as MessageKey)}</td>
                    <td>{formatDateTime(version.uploadedAt, lang)}</td>
                    <td>
                      <div className="f-dialog-actions">
                        {version.hasArchive ? (
                          <>
                            <a
                              className="f-button f-button--secondary f-button--small"
                              href={pluginPacksApi.archiveUrl(pack.id, version.id)}
                            >
                              <Download size={13} strokeWidth={1.5} aria-hidden="true" />
                              {t("gateway.pluginPacks.downloadArchive")}
                            </a>
                            {scope.depId ? (
                              <a
                                className="f-button f-button--secondary f-button--small"
                                href={pluginPacksApi.bundleUrl(pack.id, version.id, scope.depId)}
                              >
                                {t("gateway.pluginPacks.downloadBundle")}
                              </a>
                            ) : null}
                          </>
                        ) : null}
                        {canWrite && version.status === "uploaded" ? (
                          <>
                            <Button
                              size="small"
                              busy={approve.isPending}
                              onClick={() => approve.mutate(version.id)}
                            >
                              {t("gateway.pluginPacks.approve")}
                            </Button>
                            <Button
                              size="small"
                              variant="quiet"
                              busy={revoke.isPending}
                              onClick={() => revoke.mutate(version.id)}
                            >
                              {t("common.cancel")}
                            </Button>
                          </>
                        ) : null}
                        {canWrite && version.status === "approved" ? (
                          <Button
                            size="small"
                            variant="quiet"
                            busy={revoke.isPending}
                            onClick={() => revoke.mutate(version.id)}
                          >
                            {t("gateway.pluginPacks.revoke")}
                          </Button>
                        ) : null}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        {items.some((item) => item.warnings.length > 0) ? (
          <div className="f-notice">
            {items.flatMap((item, index) =>
              item.warnings.map((warning, warningIndex) => (
                <div key={`${item.id}-${index}-${warningIndex}`}>{warning}</div>
              )))}
          </div>
        ) : null}
      </div>
    </Modal>
  );
}
