import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Download, Upload } from "lucide-react";
import { useRef, useState } from "react";
import { errorMessage, pluginPacksApi } from "@/api";
import type { PluginPack } from "@/api/types";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import { formatDateTime } from "@/lib/format";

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
      footer={
        <button type="button" className="btn" onClick={onClose}>
          {t("common.close")}
        </button>
      }
    >
      <p className="hint">{t("gateway.pluginPacks.versionsHint")}</p>

      {canWrite ? (
        <div className="form-actions" style={{ marginBottom: 12 }}>
          <input
            ref={fileRef}
            type="file"
            accept=".tar.gz,application/gzip"
            style={{ display: "none" }}
            onChange={(event) => {
              const file = event.target.files?.[0];
              if (file) upload.mutate(file);
              event.target.value = "";
            }}
          />
          <button
            type="button"
            className="btn btn-primary"
            disabled={upload.isPending}
            onClick={() => fileRef.current?.click()}
          >
            <Upload size={14} strokeWidth={1.5} aria-hidden="true" />
            {upload.isPending ? t("common.saving") : t("gateway.pluginPacks.uploadVersion")}
          </button>
          <span className="hint">{t("gateway.pluginPacks.uploadHint")}</span>
        </div>
      ) : null}

      {error ? <div className="notice notice--error">{error}</div> : null}

      {versions.isLoading ? (
        <div className="loading-block"><span className="spinner" aria-hidden="true" />{t("common.loading")}</div>
      ) : items.length === 0 ? (
        <p className="hint">{t("gateway.pluginPacks.noVersions")}</p>
      ) : (
        <div className="table-scroll">
          <table className="data-table">
            <thead>
              <tr>
                <th>{t("gateway.pluginPacks.packageVersion")}</th>
                <th>{t("gateway.pluginPacks.versionStatus")}</th>
                <th>{t("gateway.pluginPacks.signature")}</th>
                <th>{t("gateway.pluginPacks.uploadedAt")}</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {items.map((version) => (
                <tr key={version.id}>
                  <td className="tnum">
                    <div className="cell-primary">
                      <b>{version.version}</b>
                      {version.hasArchive ? null : <span>{t("gateway.pluginPacks.manifestOnly")}</span>}
                    </div>
                  </td>
                  <td>{t(`gateway.pluginPacks.version.${version.status}` as MessageKey)}</td>
                  <td>{t(`gateway.pluginPacks.signatureState.${version.signatureStatus}` as MessageKey)}</td>
                  <td className="tnum">{formatDateTime(version.uploadedAt, lang)}</td>
                  <td className="cell-action">
                    {version.hasArchive ? (
                      <>
                        <a className="btn btn-small" href={pluginPacksApi.archiveUrl(pack.id, version.id)}>
                          <Download size={13} strokeWidth={1.5} aria-hidden="true" />
                          {t("gateway.pluginPacks.downloadArchive")}
                        </a>
                        {scope.depId ? (
                          <a
                            className="btn btn-small"
                            href={pluginPacksApi.bundleUrl(pack.id, version.id, scope.depId)}
                          >
                            {t("gateway.pluginPacks.downloadBundle")}
                          </a>
                        ) : null}
                      </>
                    ) : null}
                    {canWrite && version.status === "uploaded" ? (
                      <>
                        <button
                          type="button"
                          className="btn btn-small btn-primary"
                          disabled={approve.isPending}
                          onClick={() => approve.mutate(version.id)}
                        >
                          {t("gateway.pluginPacks.approve")}
                        </button>
                        <button
                          type="button"
                          className="btn btn-small btn-quiet"
                          disabled={revoke.isPending}
                          onClick={() => revoke.mutate(version.id)}
                        >
                          {t("common.cancel")}
                        </button>
                      </>
                    ) : null}
                    {canWrite && version.status === "approved" ? (
                      <button
                        type="button"
                        className="btn btn-small btn-quiet"
                        disabled={revoke.isPending}
                        onClick={() => revoke.mutate(version.id)}
                      >
                        {t("gateway.pluginPacks.revoke")}
                      </button>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {items.some((item) => item.warnings.length > 0) ? (
        <div className="notice" style={{ marginTop: 12 }}>
          {items.flatMap((item, index) =>
            item.warnings.map((warning, warningIndex) => (
              <div key={`${item.id}-${index}-${warningIndex}`}>{warning}</div>
            )))}
        </div>
      ) : null}
    </Modal>
  );
}
