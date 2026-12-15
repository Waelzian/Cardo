import { useEffect, useMemo, useRef, useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { ApiError, errorMessage, pluginMetadataApi } from "@/panel/api";
import type { PluginMetadataItem } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { JsonTextInput, type JsonFieldError } from "../shared/plugins/JsonTextInput";
import { PluginFieldErrorProvider } from "../shared/plugins/pluginWorkbenchContext";
import { parseSchema } from "../shared/plugins/pluginSchema";
import { SchemaFields } from "../shared/plugins/SchemaFields";

type Mode = "form" | "json";

/**
 * 单个插件的元数据编辑器：表单与 JSON 共用同一份对象，
 * 服务端字段错误按 `插件.字段` 回填到对应控件。
 */
export function PluginMetadataEditor({
  deploymentId,
  item,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  item: PluginMetadataItem;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [values, setValues] = useState<Record<string, unknown>>(
    () => (item.values as Record<string, unknown> | null) ?? {},
  );
  const [mode, setMode] = useState<Mode>("form");
  const [fieldJsonErrors, setFieldJsonErrors] = useState<Record<string, string | null>>({});
  const [serverErrors, setServerErrors] = useState<Record<string, string[]> | null>(null);
  const schema = useMemo(() => parseSchema(item.schema), [item.schema]);
  const prefix = `${item.plugin}.`;
  const formRef = useRef<HTMLDivElement>(null);

  // Land on the first metadata field instead of the form/JSON toggle.
  useEffect(() => {
    formRef.current
      ?.querySelector<HTMLElement>("input, select, textarea, button")
      ?.focus({ preventScroll: true });
  }, []);

  const save = useMutation({
    mutationFn: () =>
      pluginMetadataApi.save(deploymentId, item.plugin, {
        values,
        version: item.version,
      }),
    onSuccess: () => {
      notify("success", t("gateway.pluginMetadata.saved"));
      onSaved();
    },
    onError: (err) => {
      setServerErrors(err instanceof ApiError ? (err.fieldErrors ?? null) : null);
      notify("error", errorMessage(err));
    },
  });

  const inlineErrors = useMemo(() => {
    const map: Record<string, string> = {};

    for (const [key, messages] of Object.entries(serverErrors ?? {})) {
      if (key.startsWith(prefix) && messages.length > 0) {
        map[key] = messages[0];
      }
    }

    return map;
  }, [serverErrors, prefix]);

  const jsonErrors = useMemo<JsonFieldError[]>(
    () =>
      Object.entries(serverErrors ?? {})
        .filter(([key]) => key.startsWith(prefix))
        .map(([key, messages]) => ({
          field: key.slice(prefix.length) || item.plugin,
          message: messages[0] ?? "",
        })),
    [serverErrors, prefix, item.plugin],
  );

  const pluginError = (serverErrors?.[item.plugin] ?? [])[0] ?? null;
  const hasJsonError = Object.values(fieldJsonErrors).some((message) => message !== null);
  const disabled = save.isPending || !schema || hasJsonError;

  return (
    <Modal
      title={`${t("gateway.pluginMetadata.editTitle")} · ${item.displayName}`}
      description={t("gateway.pluginMetadata.publishHint")}
      wide
      onClose={() => {
        if (!save.isPending) {
          onClose();
        }
      }}
      footer={
        <>
          <Button variant="quiet" onClick={onClose} disabled={save.isPending}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            onClick={() => save.mutate()}
            busy={save.isPending}
            disabled={disabled || (mode === "form" && hasJsonError)}
          >
            {save.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-dialog-actions f-dialog-actions--between">
        <code className="f-plugin-code">{item.plugin}</code>
        <div className="f-dialog-actions" role="group" aria-label={t("gateway.pluginMetadata.editTitle")}>
          <Button
            size="small"
            variant={mode === "form" ? "primary" : "quiet"}
            aria-pressed={mode === "form"}
            onClick={() => {
              setFieldJsonErrors({});
              setMode("form");
            }}
          >
            {t("gateway.pluginMetadata.formMode")}
          </Button>
          <Button
            size="small"
            variant={mode === "json" ? "primary" : "quiet"}
            aria-pressed={mode === "json"}
            onClick={() => {
              setFieldJsonErrors({});
              setMode("json");
            }}
          >
            {t("gateway.pluginMetadata.jsonMode")}
          </Button>
        </div>
      </div>

      {pluginError ? (
        <p className="f-notice f-notice--danger" role="alert" style={{ marginBlockEnd: "var(--c-space-4)" }}>
          {pluginError}
        </p>
      ) : null}

      {!schema ? (
        <p className="f-field__hint">{t("gateway.pluginMetadata.schemaMissing")}</p>
      ) : mode === "form" ? (
        <div ref={formRef}>
          <PluginFieldErrorProvider errors={inlineErrors}>
            <SchemaFields
              plugin={item.plugin}
              schema={schema}
              value={values}
              onChange={setValues}
              onJsonError={(field, message) =>
                setFieldJsonErrors((current) => ({ ...current, [field]: message }))
              }
            />
          </PluginFieldErrorProvider>
        </div>
      ) : (
        <JsonTextInput
          id={`plugin-metadata-${item.plugin}`}
          label={t("gateway.pluginMetadata.jsonMode")}
          value={values}
          rows={12}
          errors={jsonErrors}
          onChange={(next) => {
            if (next && typeof next === "object" && !Array.isArray(next)) {
              setValues(next as Record<string, unknown>);
            } else {
              setValues({});
            }
          }}
          onError={(message) => {
            setFieldJsonErrors((current) => ({ ...current, __json: message }));
          }}
        />
      )}
    </Modal>
  );
}
