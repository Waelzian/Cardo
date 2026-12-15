import { Check, GripVertical, Plus } from "lucide-react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PluginBadges } from "./PluginBadges";
import type { PluginItem } from "./pluginItem";
import "./PluginWorkbench.css";

/** 单个货架条目：整卡可拖拽/点击添加，右侧按钮提供显式添加动作。 */
export function PluginShelfItem({
  item,
  onAdd,
  onDragStart,
  onDragEnd,
}: {
  item: PluginItem;
  onAdd: (name: string) => void;
  onDragStart: (name: string) => void;
  onDragEnd: () => void;
}) {
  const { t } = useI18n();

  return (
    <li className={`f-plugin-shelf-item${item.enabled ? " is-enabled" : ""}`}>
      <button
        type="button"
        className="f-plugin-shelf-main"
        draggable={!item.enabled && !item.blocked}
        aria-disabled={item.enabled || item.blocked}
        onClick={() => {
          if (!item.enabled && !item.blocked) {
            onAdd(item.name);
          }
        }}
        onDragStart={(event) => {
          event.dataTransfer.setData("text/plain", item.name);
          event.dataTransfer.effectAllowed = "copy";
          onDragStart(item.name);
        }}
        onDragEnd={onDragEnd}
        title={`${item.title} · ${item.name}
${item.summary}`}
      >
        {item.enabled || item.blocked ? (
          <span className="f-plugin-grip" aria-hidden />
        ) : (
          <GripVertical className="f-plugin-grip" size={11} strokeWidth={1.5} aria-hidden />
        )}
        <span className="f-plugin-shelf-text">
          <span className="f-plugin-shelf-title">{item.title}</span>
          <span className="f-plugin-shelf-code">{item.name}</span>
          <PluginBadges name={item.name} max={1} />
          {item.note ? <span className="f-plugin-shelf-summary">{item.note}</span> : null}
        </span>
      </button>
      <button
        type="button"
        className="f-plugin-add"
        onClick={() => onAdd(item.name)}
        disabled={item.enabled || item.blocked}
        aria-label={t("gateway.plugins.addNamed", { name: item.title })}
        title={t("gateway.plugins.addNamed", { name: item.title })}
      >
        {item.enabled ? (
          <Check size={12} strokeWidth={1.75} aria-hidden="true" />
        ) : (
          <Plus size={12} strokeWidth={1.5} aria-hidden="true" />
        )}
      </button>
    </li>
  );
}
