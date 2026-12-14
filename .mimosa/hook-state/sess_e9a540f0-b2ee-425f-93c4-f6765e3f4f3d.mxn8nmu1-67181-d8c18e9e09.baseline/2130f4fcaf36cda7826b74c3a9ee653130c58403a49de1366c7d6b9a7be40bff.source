import type { ReactNode } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/components/ui/Button";
import { FieldFrame, Input } from "@/shared/components/ui/FormControls";
import "./PluginWorkbench.css";

type Headers = Record<string, string>;

/** 请求头映射编辑器：一行一个键值对，可增删。 */
export function PluginHeadersInput({
  id,
  label,
  labelCode,
  hint,
  value,
  onChange,
  error,
}: {
  id: string;
  label: string;
  labelCode?: string;
  hint?: ReactNode;
  value: unknown;
  onChange: (value: unknown) => void;
  error?: string | null;
}) {
  const { t } = useI18n();
  const headers = (value && typeof value === "object" ? value : {}) as Headers;
  const entries = Object.entries(headers);

  return (
    <FieldFrame
      label={label}
      labelCode={labelCode}
      id={id}
      hint={hint}
      className="f-plugin-field--full"
      error={error}
    >
      <div className="f-plugin-headers">
        {entries.map(([header, headerValue], index) => (
          <div className="f-plugin-headers-row" key={`${header}-${index}`}>
            <Input
              aria-label={`${label} header`}
              value={header}
              onChange={(event) => {
                const next = { ...headers };
                delete next[header];
                next[event.target.value] = headerValue;
                onChange(next);
              }}
            />
            <Input
              aria-label={`${label} value`}
              value={headerValue}
              onChange={(event) => onChange({ ...headers, [header]: event.target.value })}
            />
            <Button
              size="small"
              variant="quiet"
              onClick={() => {
                const next = { ...headers };
                delete next[header];
                onChange(next);
              }}
              aria-label={t("gateway.plugins.removeItem")}
            >
              ×
            </Button>
          </div>
        ))}
        <Button
          size="small"
          variant="secondary"
          className="f-plugin-row-add"
          onClick={() => onChange({ ...headers, "": "" })}
        >
          {t("gateway.plugins.addItem")}
        </Button>
      </div>
    </FieldFrame>
  );
}
