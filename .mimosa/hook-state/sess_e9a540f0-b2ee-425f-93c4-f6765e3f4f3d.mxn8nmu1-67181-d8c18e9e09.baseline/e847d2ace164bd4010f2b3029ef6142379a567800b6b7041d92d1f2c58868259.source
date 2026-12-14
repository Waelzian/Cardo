import { useRef, useState, type ReactNode } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PluginBlock } from "./PluginBlock";
import type { PluginItem } from "./pluginItem";
import type { SummaryPart } from "./pluginSummary";
import "./PluginWorkbench.css";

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
      className={`f-plugin-pane f-plugin-stack${dragOver ? " is-drop-target" : ""}`}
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
      <div className="f-plugin-pane-head">
        <span className="f-plugin-pane-title">{title}</span>
        <span className="f-plugin-count">
          {t("gateway.plugins.stackCount", { count: items.length })}
        </span>
      </div>

      <div className="f-plugin-stack-scroll">
        {items.length === 0 ? (
          <div className="f-plugin-stack-empty">
            <p className="f-plugin-stack-empty-title">{t("gateway.plugins.stackEmptyTitle")}</p>
            <p className="f-plugin-hint">{emptyHint}</p>
          </div>
        ) : (
          <div className="f-plugin-blocks">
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
      </div>

      <div className="f-plugin-stack-foot">
        <p className="f-plugin-hint">{t("gateway.plugins.orderNote")}</p>
      </div>
    </div>
  );
}
