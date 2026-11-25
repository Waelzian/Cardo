import { useRef, useState, type ReactNode } from "react";
import { useI18n } from "@/i18n/I18nProvider";
import { PluginBlock } from "./PluginBlock";
import type { PluginItem } from "./pluginItem";
import type { SummaryPart } from "./pluginSummary";

/**
 * 当前配置的积木堆叠：只放已启用的插件，一次展开一块。
 * 堆叠顺序按类别归置，不表示 APISIX 的执行顺序。
 */
export function PluginStack({
  title,
  items,
  openName,
  attention,
  errorOf,
  summaryOf,
  onToggle,
  onRemove,
  onDrop,
  dragging,
  renderForm,
  renderJson,
  emptyHint,
}: {
  title: string;
  items: PluginItem[];
  openName: string | null;
  attention: Set<string>;
  errorOf: (item: PluginItem) => string | null;
  summaryOf: (item: PluginItem) => SummaryPart[];
  onToggle: (name: string) => void;
  onRemove: (name: string) => void;
  onDrop: (name: string) => void;
  dragging: string | null;
  renderForm: (item: PluginItem) => ReactNode;
  renderJson: (item: PluginItem) => ReactNode;
  emptyHint: string;
}) {
  const { t } = useI18n();
  const [dragOver, setDragOver] = useState(false);
  const depth = useRef(0);

  return (
    <div
      className={`plugin-stack${dragOver ? " is-drop-target" : ""}`}
      onDragEnter={(event) => {
        if (!dragging) {
          return;
        }

        event.preventDefault();
        depth.current += 1;
        setDragOver(true);
      }}
      onDragOver={(event) => {
        if (!dragging) {
          return;
        }

        event.preventDefault();
        event.dataTransfer.dropEffect = "copy";
      }}
      onDragLeave={() => {
        depth.current = Math.max(0, depth.current - 1);

        if (depth.current === 0) {
          setDragOver(false);
        }
      }}
      onDrop={(event) => {
        event.preventDefault();
        depth.current = 0;
        setDragOver(false);

        const name = event.dataTransfer.getData("text/plain");

        if (name) {
          onDrop(name);
        }
      }}
    >
      <div className="plugin-stack-head">
        <span className="plugin-pane-title">{title}</span>
        <span className="toolbar-count tnum">
          {t("gateway.plugins.stackCount", { count: items.length })}
        </span>
      </div>

      <div className="plugin-stack-scroll">
        {items.length === 0 ? (
          <div className="plugin-stack-empty">
            <p className="plugin-stack-empty-title">{t("gateway.plugins.stackEmptyTitle")}</p>
            <p className="hint">{emptyHint}</p>
          </div>
        ) : (
          <div className="plugin-stack-blocks">
            {items.map((item) => (
              <PluginBlock
                key={item.name}
                item={item}
                open={openName === item.name}
                attention={attention.has(item.name)}
                error={errorOf(item)}
                summary={summaryOf(item)}
                onToggle={() => onToggle(item.name)}
                onRemove={() => onRemove(item.name)}
                renderForm={() => renderForm(item)}
                renderJson={() => renderJson(item)}
              />
            ))}
          </div>
        )}

        {dragOver ? (
          <div className="plugin-drop-indicator" aria-hidden="true">
            {t("gateway.plugins.dropHere")}
          </div>
        ) : null}
      </div>

      <div className="plugin-stack-foot">
        <p className="hint">{t("gateway.plugins.orderNote")}</p>
      </div>
    </div>
  );
}
