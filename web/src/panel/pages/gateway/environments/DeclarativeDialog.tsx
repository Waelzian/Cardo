import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/panel/api";
import type { DeclarativeImportResult, DeclarativeSecretInput } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, Input, Select, Textarea } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 声明式导出/导入：导出下载原生 JSON/YAML；导入先 dry-run 预览，再采纳原生资源。 */
export function DeclarativeDialog({
  deploymentId,
  canWrite,
  onClose,
}: {
  deploymentId: string;
  canWrite: boolean;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [format, setFormat] = useState<"json" | "yaml">("json");
  const [source, setSource] = useState<"target" | "applied">("target");
  const [allowUnconverged, setAllowUnconverged] = useState(false);
  const [document, setDocument] = useState("");
  const [secrets, setSecrets] = useState("");
  const [overwriteNative, setOverwriteNative] = useState(false);
  const [result, setResult] = useState<DeclarativeImportResult | null>(null);

  const exportMutation = useMutation({
    mutationFn: () => deploymentsApi.exportDeclarative(deploymentId, format, source, allowUnconverged),
    onSuccess: (text) => {
      const blob = new Blob([text], {
        type: format === "yaml" ? "application/yaml" : "application/json",
      });
      const url = URL.createObjectURL(blob);
      const anchor = window.document.createElement("a");
      anchor.href = url;
      anchor.download = `cardo-declarative-${deploymentId.slice(0, 8)}.${format}`;
      anchor.click();
      URL.revokeObjectURL(url);
      notify("success", t("gateway.declarative.exported"));
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const importMutation = useMutation({
    mutationFn: (dryRun: boolean) =>
      deploymentsApi.importDeclarative(deploymentId, {
        document,
        dryRun,
        mode: "adopt-native",
        secrets: parseSecrets(secrets),
        allowUnconverged,
        overwriteNative,
      }),
    onSuccess: (response) => {
      setResult(response);

      if (!response.dryRun) {
        notify("success", t("gateway.declarative.imported"));
        queryClient.invalidateQueries({ queryKey: ["gateway-native-resources"] });
        queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
      }
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  async function onFile(file: File | null) {
    if (file) {
      setDocument(await file.text());
      setResult(null);
    }
  }

  return (
    <Modal
      title={t("gateway.declarative.title")}
      description={t("gateway.declarative.hint")}
      onClose={onClose}
      wide
      footer={<Button onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-stack">
        <section className="f-dialog-section">
          <h3>{t("gateway.declarative.export")}</h3>
          <div className="f-dialog-actions">
            <Select
              aria-label={t("gateway.declarative.export")}
              value={format}
              onChange={(event) => setFormat(event.target.value as "json" | "yaml")}
            >
              <option value="json">JSON</option>
              <option value="yaml">YAML</option>
            </Select>
            <Select
              aria-label={t("gateway.declarative.source.target")}
              value={source}
              onChange={(event) => setSource(event.target.value as "target" | "applied")}
            >
              <option value="target">{t("gateway.declarative.source.target")}</option>
              <option value="applied">{t("gateway.declarative.source.applied")}</option>
            </Select>
            <label className="f-check-option">
              <Checkbox
                checked={allowUnconverged}
                onChange={(event) => setAllowUnconverged(event.target.checked)}
              />
              <span>{t("gateway.declarative.allowUnconverged")}</span>
            </label>
            <Button
              size="small"
              variant="secondary"
              busy={exportMutation.isPending}
              onClick={() => exportMutation.mutate()}
            >
              {t("gateway.declarative.download")}
            </Button>
          </div>
        </section>

        {canWrite ? (
          <section className="f-dialog-section">
            <h3>{t("gateway.declarative.import")}</h3>
            <Input
              type="file"
              aria-label={t("gateway.declarative.import")}
              accept=".json,.yaml,.yml,application/json,application/yaml"
              onChange={(event) => void onFile(event.target.files?.[0] ?? null)}
            />
            <Textarea
              className="f-control--code"
              rows={8}
              value={document}
              aria-label={t("gateway.declarative.import")}
              onChange={(event) => setDocument(event.target.value)}
              placeholder={t("gateway.declarative.documentPlaceholder")}
            />
            <Textarea
              className="f-control--code"
              rows={3}
              value={secrets}
              aria-label={t("gateway.declarative.secretsPlaceholder")}
              onChange={(event) => setSecrets(event.target.value)}
              placeholder={t("gateway.declarative.secretsPlaceholder")}
            />
            <label className="f-check-option">
              <Checkbox
                checked={overwriteNative}
                onChange={(event) => setOverwriteNative(event.target.checked)}
              />
              <span>{t("gateway.declarative.overwriteNative")}</span>
            </label>
            <div className="f-dialog-actions">
              <Button
                size="small"
                variant="secondary"
                busy={importMutation.isPending}
                disabled={!document}
                onClick={() => importMutation.mutate(true)}
              >
                {t("gateway.declarative.preview")}
              </Button>
              <Button
                size="small"
                busy={importMutation.isPending}
                disabled={!result?.canApply}
                onClick={() => importMutation.mutate(false)}
              >
                {t("gateway.declarative.apply")}
              </Button>
            </div>

            {result ? (
              <>
                <p className="f-field__hint">
                  {t("gateway.declarative.counts")}: {result.counts.total} ·{" "}
                  {t("gateway.declarative.unchanged")} {result.counts.unchanged} ·{" "}
                  {t("gateway.declarative.adopt")} {result.counts.adopt} ·{" "}
                  {t("gateway.declarative.conflict")} {result.counts.conflict} ·{" "}
                  {t("gateway.declarative.invalid")} {result.counts.invalid}
                </p>
                {result.warnings.length > 0 ? (
                  <ul className="f-notice">
                    {result.warnings.map((warning) => (
                      <li key={warning}>{warning}</li>
                    ))}
                  </ul>
                ) : null}
                <div className="f-resource-scroll">
                  <table className="f-resource-table">
                    <thead>
                      <tr>
                        <th scope="col">{t("gateway.resources.kind")}</th>
                        <th scope="col">{t("gateway.resources.resourceId")}</th>
                        <th scope="col">{t("gateway.declarative.action")}</th>
                        <th scope="col">{t("gateway.declarative.reason")}</th>
                      </tr>
                    </thead>
                    <tbody>
                      {result.items.map((item) => (
                        <tr key={`${item.kind}:${item.id}:${item.action}`}>
                          <td>{item.kind}</td>
                          <td>{item.id}</td>
                          <td>{item.action}</td>
                          <td>{item.reason ?? "—"}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </>
            ) : null}
          </section>
        ) : null}
      </div>
    </Modal>
  );
}

function parseSecrets(text: string): DeclarativeSecretInput[] | undefined {
  if (!text.trim()) {
    return undefined;
  }

  const parsed: unknown = JSON.parse(text);

  if (!Array.isArray(parsed)) {
    throw new Error("secrets must be an array");
  }

  return parsed as DeclarativeSecretInput[];
}
