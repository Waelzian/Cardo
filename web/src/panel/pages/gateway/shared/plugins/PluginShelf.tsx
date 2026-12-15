import { useMemo, useState } from "react";
import { Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PLUGIN_CATEGORY_ORDER } from "./copy/types";
import type { PluginItem } from "./pluginItem";
import {
  CATEGORY_KEYS,
  COMMON_PLUGINS,
  sortByTitle,
  type DrawerKey,
  type ShelfScope,
} from "./pluginShelfModel";
import { PluginShelfItem } from "./PluginShelfItem";
import "./PluginWorkbench.css";

/**
 * 插件货架：按类别分抽屉的零件箱。
 * 拖拽是加速手段，点击条目或右侧 + 同样可以添加。
 */
export function PluginShelf({
  items,
  onAdd,
  onDragStart,
  onDragEnd,
  catalog,
  emptyLabel,
}: {
  items: PluginItem[];
  onAdd: (name: string) => void;
  onDragStart: (name: string) => void;
  onDragEnd: () => void;
  catalog?: { loading?: boolean; error?: string | null; probed?: boolean };
  emptyLabel: string;
}) {
  const { t, lang } = useI18n();
  const [search, setSearch] = useState("");
  const [scope, setScope] = useState<ShelfScope>("common");
  const [open, setOpen] = useState<Record<DrawerKey, boolean>>({
    common: true,
    access: false,
    traffic: false,
    transform: false,
    observe: false,
    ai: false,
    other: false,
    blocked: false,
  });

  const query = search.trim().toLowerCase();
  const visible = useMemo(
    () =>
      items.filter((item) => {
        if (!query) {
          return true;
        }

        return `${item.title} ${item.name} ${item.summary} ${item.keywords.join(" ")}`
          .toLowerCase()
          .includes(query);
      }),
    [items, query],
  );

  const available = sortByTitle(visible.filter((item) => !item.blocked), lang);
  const blocked = sortByTitle(visible.filter((item) => item.blocked), lang);
  const availableCount = items.filter((item) => !item.blocked).length;
  const renderItem = (item: PluginItem) => (
    <PluginShelfItem
      key={item.name}
      item={item}
      onAdd={onAdd}
      onDragStart={onDragStart}
      onDragEnd={onDragEnd}
    />
  );

  const drawer = (key: DrawerKey, title: string, list: PluginItem[]) => {
    if (list.length === 0) {
      return null;
    }

    const expanded = query.length > 0 || open[key];

    return (
      <section className="f-plugin-shelf-group" key={key}>
        <button
          type="button"
          className="f-plugin-group-head"
          aria-expanded={expanded}
          onClick={() => setOpen((current) => ({ ...current, [key]: !current[key] }))}
        >
          <span className="f-plugin-caret" aria-hidden="true">
            {expanded ? "−" : "+"}
          </span>
          <span className="f-plugin-group-title">{title}</span>
          <span className="f-plugin-count">{list.length}</span>
        </button>
        {expanded ? <ul className="f-plugin-shelf-list">{list.map(renderItem)}</ul> : null}
      </section>
    );
  };

  return (
    <div className="f-plugin-pane f-plugin-shelf">
      <div className="f-plugin-pane-head">
        <span className="f-plugin-pane-title">{t("gateway.plugins.shelfTitle")}</span>
        <span className="f-plugin-count">
          {query
            ? t("gateway.plugins.shelfMatches", { count: visible.length })
            : t("gateway.plugins.shelfCount", { count: availableCount })}
        </span>
      </div>

      <div className="f-plugin-shelf-search">
        <Input
          id="plugin-shelf-search"
          type="search"
          value={search}
          placeholder={t("gateway.plugins.shelfSearch")}
          aria-label={t("gateway.plugins.shelfSearch")}
          onChange={(event) => setSearch(event.target.value)}
        />
      </div>

      <div className="f-plugin-scope" role="group" aria-label={t("gateway.plugins.shelfScope")}>
        <button
          type="button"
          aria-pressed={scope === "common"}
          onClick={() => setScope("common")}
        >
          {t("gateway.plugins.shelfCommon")}
        </button>
        <button
          type="button"
          aria-pressed={scope === "all"}
          onClick={() => setScope("all")}
        >
          {t("gateway.plugins.shelfAll")}
        </button>
      </div>

      {query.length === 0 ? (
        <p className="f-plugin-hint f-plugin-shelf-note">
          {t(scope === "common" ? "gateway.plugins.shelfCommonHint" : "gateway.plugins.shelfAllHint")}
        </p>
      ) : null}

      <div className="f-plugin-shelf-scroll">
        {query.length === 0 ? (
          scope === "common" ? (
            <>
              {drawer(
                "common",
                t("gateway.plugins.shelfCommon"),
                available.filter((item) => COMMON_PLUGINS.has(item.name)),
              )}
            </>
          ) : (
            <>
              {PLUGIN_CATEGORY_ORDER.map((category) =>
                drawer(
                  category,
                  t(CATEGORY_KEYS[category]),
                  available.filter((item) => item.category === category),
                ),
              )}
              {drawer("blocked", t("gateway.plugins.shelfBlocked"), blocked)}
            </>
          )
        ) : (
          <>
            {available.length > 0 ? (
              <ul className="f-plugin-shelf-list">{available.map(renderItem)}</ul>
            ) : null}
            {blocked.length > 0 ? (
              <>
                <p className="f-plugin-hint">{t("gateway.plugins.shelfBlocked")}</p>
                <ul className="f-plugin-shelf-list">{blocked.map(renderItem)}</ul>
              </>
            ) : null}
            {visible.length === 0 ? (
              <p className="f-plugin-hint">{t("gateway.plugins.shelfEmpty")}</p>
            ) : null}
          </>
        )}

        {items.length === 0 ? (
          <p className="f-plugin-hint">{emptyLabel}</p>
        ) : null}
      </div>

      <div className="f-plugin-shelf-foot">
        {catalog?.loading ? <p className="f-plugin-hint">{t("gateway.plugins.catalogLoading")}</p> : null}
        {catalog?.error ? (
          <p className="f-plugin-hint">{t("gateway.plugins.catalogError", { message: catalog.error })}</p>
        ) : null}
        {!catalog?.loading && !catalog?.error && catalog?.probed === false ? (
          <p className="f-plugin-hint">{t("gateway.plugins.catalogUnprobed")}</p>
        ) : null}
        {!catalog?.loading && !catalog?.error && catalog?.probed ? (
          <p className="f-plugin-hint">{t("gateway.plugins.catalogLoadedOnly")}</p>
        ) : null}
      </div>
    </div>
  );
}
