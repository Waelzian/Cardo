import { PluginFieldErrorProvider, PluginSecretClearProvider } from "./pluginWorkbenchContext";
import { PluginFormFields, PluginJsonFields } from "./PluginEditorFields";
import { PluginShelf } from "./PluginShelf";
import { PluginStack } from "./PluginStack";
import { PluginUnavailableAlert } from "./PluginUnavailableAlert";
import type { PluginItem } from "./pluginItem";
import {
  usePluginEditorController,
  type PluginEditorProps,
} from "./usePluginEditorController";
import "./PluginWorkbench.css";

export { toPluginPayload } from "./pluginModel";

/**
 * 插件工作台：左侧货架按类别归置，右侧是当前配置的积木堆叠。
 * 拖拽或点击添加，一次只展开一块；文案统一走 usePluginCopy。
 */
export function PluginEditor(props: PluginEditorProps) {
  const {
    t,
    byName,
    jsonErrors,
    items,
    enabledItems,
    openName,
    setOpenName,
    attention,
    dragging,
    setDragging,
    announcement,
    serverFieldErrors,
    secretClear,
    unavailableEntries,
    stackTitle,
    shelfEmptyLabel,
    errorOf,
    summaryOf,
    add,
    remove,
    report,
    setPlugin,
    removeUnavailable,
    handleDrop,
  } = usePluginEditorController(props);

  const renderForm = (item: PluginItem) => {
    const candidate = byName.get(item.name);

    if (!candidate) {
      return null;
    }

    return (
      <PluginFormFields
        candidate={candidate}
        current={props.value[item.name] ?? {}}
        schema={props.schemas[item.name] ?? null}
        apiKey={props.context.apiKey}
        onChange={(next) => setPlugin(item.name, next)}
        onFieldError={(field, message) => report(`${item.name}::${field}`, message)}
      />
    );
  };

  const renderJson = (item: PluginItem) => {
    const candidate = byName.get(item.name);
    const clientError = jsonErrors[`${item.name}::__json`] ?? null;
    const fieldErrors = Object.entries(serverFieldErrors)
      .filter(([key]) => key.startsWith(`${item.name}.`))
      .map(([key, message]) => ({
        field: key.slice(item.name.length + 1),
        message,
      }));

    return (
      <PluginJsonFields
        itemName={item.name}
        candidate={candidate}
        current={props.value[item.name] ?? {}}
        clientError={clientError}
        fieldErrors={fieldErrors}
        onChange={(next) => setPlugin(item.name, next)}
        onReport={(key, message) => report(key, message)}
      />
    );
  };

  return (
    <PluginSecretClearProvider value={secretClear}>
      <PluginFieldErrorProvider errors={serverFieldErrors}>
        <div className="f-plugin-workbench">
          <PluginUnavailableAlert
            entries={unavailableEntries}
            onRemove={removeUnavailable}
          />

          <div className="f-plugin-panes">
            <PluginShelf
              items={items}
              onAdd={add}
              onDragStart={setDragging}
              onDragEnd={() => setDragging(null)}
              catalog={props.catalog}
              emptyLabel={shelfEmptyLabel}
            />

            <PluginStack
              title={stackTitle}
              items={enabledItems}
              openName={openName}
              attention={attention}
              errorOf={errorOf}
              summaryOf={summaryOf}
              onToggle={(name) => setOpenName((current) => (current === name ? null : name))}
              onRemove={remove}
              onDrop={handleDrop}
              dragging={dragging}
              renderForm={renderForm}
              renderJson={renderJson}
              emptyHint={t("gateway.plugins.stackEmptyHint")}
            />
          </div>

          <p className="sr-only" role="status" aria-live="polite">
            {announcement}
          </p>
        </div>
      </PluginFieldErrorProvider>
    </PluginSecretClearProvider>
  );
}
