import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { appsApi, errorMessage } from "@/panel/api";
import type { ComposeImportResult } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ComposeImportDialog({ onClose, onSaved }: {
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [content, setContent] = useState("");
  const [slug, setSlug] = useState("");
  const [name, setName] = useState("");
  const [result, setResult] = useState<ComposeImportResult | null>(null);

  const preview = useMutation({
    mutationFn: () => appsApi.packages.importCompose(content, { slug: slug || undefined, name: name || undefined }),
    onSuccess: setResult,
    onError: (err) => notify("error", errorMessage(err)),
  });

  const publish = useMutation({
    mutationFn: () => appsApi.packages.publish(result!.manifest!, null),
    onSuccess: (detail) => {
      notify("success", `${t("apps.publish.title")} · ${detail.summary.name} ${detail.summary.currentVersion}`);
      onSaved();
      onClose();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  return (
    <Modal
      title={t("apps.compose.title")}
      onClose={onClose}
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="quiet"
            busy={preview.isPending}
            disabled={!content.trim()}
            onClick={() => preview.mutate()}
          >
            {t("apps.compose.preview")}
          </Button>
          <Button
            variant="primary"
            busy={publish.isPending}
            disabled={!result?.manifest}
            onClick={() => publish.mutate()}
          >
            {t("apps.compose.publish")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("apps.compose.hint")}</p>
        <FormField id="compose-content" label={t("apps.compose.content")}>
          <Textarea
            id="compose-content"
            rows={12}
            className="mono"
            value={content}
            onChange={(event) => setContent(event.target.value)}
            placeholder={"services:\n  app:\n    image: ..."}
          />
        </FormField>
        <div className="apps-form-grid">
          <FormField id="compose-slug" label={t("apps.compose.slug")}>
            <Input id="compose-slug" value={slug} onChange={(event) => setSlug(event.target.value)} />
          </FormField>
          <FormField id="compose-name" label={t("apps.compose.name")}>
            <Input id="compose-name" value={name} onChange={(event) => setName(event.target.value)} />
          </FormField>
        </div>

        {result && (
          <div className="f-stack">
            {result.errors.length > 0 && (
              <div className="apps-notice apps-notice--error" role="alert">
                <strong>{t("apps.compose.errors")}</strong>
                <ul>{result.errors.map((item) => <li key={item}>{item}</li>)}</ul>
              </div>
            )}
            {result.warnings.length > 0 && (
              <div className="apps-notice">
                <strong>{t("apps.compose.warnings")}</strong>
                <ul>{result.warnings.map((item) => <li key={item}>{item}</li>)}</ul>
              </div>
            )}
            {result.manifest && (
              <FormField id="compose-preview" label={t("apps.compose.preview")}>
                <Textarea id="compose-preview" rows={14} readOnly className="mono" value={result.manifest} />
              </FormField>
            )}
          </div>
        )}
      </div>
    </Modal>
  );
}
