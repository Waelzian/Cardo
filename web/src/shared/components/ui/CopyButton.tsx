import { Check, Copy } from "lucide-react";
import { useState } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "./Button";

export function CopyButton({ value, label }: { value: string; label?: string }) {
  const { t } = useI18n();
  const [copied, setCopied] = useState(false);

  async function copy() {
    try {
      await navigator.clipboard.writeText(value);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1600);
    } catch {
      setCopied(false);
    }
  }

  return (
    <Button size="small" variant="quiet" onClick={copy}>
      {copied
        ? <Check size={16} strokeWidth={1.8} aria-hidden="true" />
        : <Copy size={16} strokeWidth={1.5} aria-hidden="true" />}
      {copied ? t("common.copied") : (label ?? t("common.copy"))}
    </Button>
  );
}
