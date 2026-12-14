import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { commandTemplatesApi } from "@/panel/api";
import type { ServerCommandTemplate } from "@/shared/api/types";
import { FormField, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 模板下拉：选中即回填动作与默认目标，不自动提交。 */
export function TemplatePicker({ disabled, onApply }: {
  disabled?: boolean;
  onApply: (template: ServerCommandTemplate) => void;
}) {
  const { t } = useI18n();
  const [selected, setSelected] = useState("");
  const templates = useQuery({
    queryKey: ["command-templates"],
    queryFn: () => commandTemplatesApi.list(),
    staleTime: 60_000,
  });

  const items = templates.data ?? [];

  return (
    <FormField id="command-template" label={t("servers.templates.pick")}>
      <Select
        value={selected}
        disabled={disabled || items.length === 0}
        onChange={(event) => {
          const id = event.target.value;
          setSelected(id);
          const template = items.find((item) => item.id === id);
          if (template) {
            onApply(template);
            setSelected("");
          }
        }}
      >
        <option value="">
          {items.length === 0 ? t("servers.templates.empty") : t("servers.templates.pickPlaceholder")}
        </option>
        {items.map((item) => (
          <option key={item.id} value={item.id}>
            {item.category} · {item.name}
          </option>
        ))}
      </Select>
    </FormField>
  );
}
