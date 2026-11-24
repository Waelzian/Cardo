import { useEffect, useMemo, useState } from "react";
import type { PluginDefinition, SchemaPlugin } from "@/api/types";
import { useI18n } from "@/i18n/I18nProvider";
import { PluginCard } from "./PluginCard";
import { PluginEditorToolbar, type PluginFilter } from "./PluginEditorToolbar";
import { PluginSectionList, PluginUnavailableNotice, type PluginSectionKey } from "./PluginSections";
import { PluginTypedForm } from "./PluginTypedForm";
import { SchemaFields } from "./SchemaFields";
import {
  availabilityOf,
  schemaDefaults,
  supportsConsumerKey,
  typedDefaults,
  type AvailabilityReason,
  type PluginContext,
  type PluginValues,
} from "./pluginModel";
import { getPath, stripSecretMarkers, type PluginObject } from "./pluginPaths";
import type { PluginJsonSchema } from "./pluginSchema";
import { usePluginReasonText } from "./pluginReason";

export { toPluginPayload } from "./pluginModel";

type Candidate =
  | { kind: "typed"; definition: PluginDefinition }
  | { kind: "schema"; definition: SchemaPlugin };

export function PluginEditor({
  typed,
  schemaPlugins,
  schemas,
  value,
  onChange,
  onJsonErrorChange,
  context,
  unavailable,
  catalog,
  emptyLabel,
}: {
  typed: PluginDefinition[];
  schemaPlugins: SchemaPlugin[];
  schemas: Record<string, PluginJsonSchema | null>;
  value: PluginValues;
  onChange: (value: PluginValues) => void;
  onJsonErrorChange?: (hasErrors: boolean) => void;
  context: PluginContext;
  unavailable?: Record<string, AvailabilityReason>;
  catalog?: { loading?: boolean; error?: string | null; probed?: boolean };
  emptyLabel?: string;
}) {
  const { t } = useI18n();
  const reasonText = usePluginReasonText();
  const [search, setSearch] = useState("");
  const [filter, setFilter] = useState<PluginFilter>("all");
  const [collapsed, setCollapsed] = useState<Record<PluginSectionKey, boolean>>({
    enabled: false,
    typed: false,
    schema: false,
    blocked: true,
  });
  const [jsonErrors, setJsonErrors] = useState<Record<string, string | null>>({});

  const candidates = useMemo<Candidate[]>(
    () => [
      ...typed.map((definition) => ({ kind: "typed" as const, definition })),
      ...schemaPlugins.map((definition) => ({ kind: "schema" as const, definition })),
    ],
    [typed, schemaPlugins],
  );

  const query = search.trim().toLowerCase();
  const matches = (candidate: Candidate) => {
    if (!query) {
      return true;
    }

    const extra = candidate.kind === "typed" ? candidate.definition.displayName : "";
    return `${candidate.definition.name} ${extra}`.toLowerCase().includes(query);
  };

  const consumerIssues = useMemo(
    () => Object.entries(value)
      .filter(([name, plugin]) =>
        supportsConsumerKey(name)
        && getPath(plugin, "key") === "consumer_name"
        && (!context.apiKey
          || (getPath(plugin, "key_type") !== undefined && getPath(plugin, "key_type") !== "var")))
      .map(([name]) => name),
    [value, context.apiKey],
  );

  const hasErrors = useMemo(
    () => consumerIssues.length > 0 || Object.values(jsonErrors).some(Boolean),
    [consumerIssues, jsonErrors],
  );

  useEffect(() => {
    onJsonErrorChange?.(hasErrors);
  }, [hasErrors, onJsonErrorChange]);

  const report = (key: string, message: string | null) => {
    setJsonErrors((current) => {
      if ((current[key] ?? null) === message) {
        return current;
      }

      return { ...current, [key]: message };
    });
  };

  const clear = (pluginName: string) => {
    setJsonErrors((current) =>
      Object.fromEntries(
        Object.entries(current).filter(([key]) => !key.startsWith(`${pluginName}::`)),
      ),
    );
  };

  const toggle = (candidate: Candidate, enabled: boolean) => {
    const name = candidate.definition.name;
    const next = { ...value };

    if (!enabled) {
      delete next[name];
      clear(name);
      onChange(next);
      return;
    }

    next[name] = candidate.kind === "typed"
      ? typedDefaults(candidate.definition.fields)
      : schemaDefaults(schemas[name] ?? null);
    onChange(next);
  };

  const setPlugin = (name: string, plugin: PluginObject) => onChange({ ...value, [name]: plugin });

  const setJson = (name: string, next: unknown) => {
    if (next && typeof next === "object" && !Array.isArray(next)) {
      setPlugin(name, next as PluginObject);
      report(`${name}::__json`, null);
      return;
    }

    setPlugin(name, {});
    report(`${name}::__json`, t("gateway.plugins.invalidObject"));
  };

  const renderCard = (candidate: Candidate) => {
    const name = candidate.definition.name;
    const enabled = name in value;
    const current = value[name] ?? {};
    const availability = availabilityOf(candidate.definition, context);
    const blocked = !enabled && !availability.ok;
    const note = blocked
      ? reasonText((availability as { ok: false; reason: AvailabilityReason }).reason)
      : consumerIssues.includes(name)
        ? t("gateway.plugins.consumerKeyInvalid")
        : null;
    const secretFields = candidate.definition.secretFields;
    const schema = schemas[name] ?? null;

    return (
      <PluginCard
        key={`${candidate.kind}-${name}`}
        name={name}
        title={candidate.kind === "typed" ? candidate.definition.displayName : name}
        description={candidate.kind === "typed"
          ? candidate.definition.description
          : schema?.description ?? t("gateway.plugins.schemaHint")}
        enabled={enabled}
        blocked={blocked}
        note={note}
        hasMetadataSchema={candidate.definition.hasMetadataSchema}
        secretFields={secretFields}
        jsonValue={stripSecretMarkers(current, secretFields)}
        onToggle={(next) => toggle(candidate, next)}
        onJsonChange={(next) => setJson(name, next)}
        onJsonError={(message) => report(`${name}::__json`, message)}
        renderForm={() => candidate.kind === "typed" ? (
          <PluginTypedForm
            plugin={candidate.definition}
            value={current}
            schema={schema}
            apiKey={context.apiKey}
            onChange={(next) => setPlugin(name, next)}
            onFieldError={(fieldName, message) => report(`${name}::${fieldName}`, message)}
          />
        ) : (
          <SchemaFields
            plugin={name}
            schema={schema}
            value={current}
            secretFields={secretFields}
            onChange={(next) => setPlugin(name, next)}
            onJsonError={(fieldName, message) => report(`${name}::${fieldName}`, message)}
          />
        )}
      />
    );
  };

  const enabledCards = candidates.filter((candidate) => candidate.definition.name in value && matches(candidate));
  const availableCards = (kind: Candidate["kind"]) => candidates.filter((candidate) => {
    if (candidate.kind !== kind || candidate.definition.name in value || !matches(candidate)) {
      return false;
    }

    return availabilityOf(candidate.definition, context).ok;
  });
  const blockedCards = candidates.filter((candidate) => {
    if (candidate.definition.name in value || !matches(candidate)) {
      return false;
    }

    return !availabilityOf(candidate.definition, context).ok;
  });
  const typedAll = candidates.filter((candidate) => candidate.kind === "typed" && matches(candidate));
  const schemaAll = candidates.filter((candidate) => candidate.kind === "schema" && matches(candidate));

  const sections: { key: PluginSectionKey; title: string; cards: Candidate[] }[] = [];

  if (filter === "all" || filter === "enabled") {
    sections.push({ key: "enabled", title: t("gateway.plugins.sectionEnabled"), cards: enabledCards });
  }

  if (filter === "all") {
    sections.push({ key: "typed", title: t("gateway.plugins.sectionTyped"), cards: availableCards("typed") });
    sections.push({ key: "schema", title: t("gateway.plugins.sectionSchema"), cards: availableCards("schema") });
    sections.push({ key: "blocked", title: t("gateway.plugins.sectionBlocked"), cards: blockedCards });
  } else if (filter === "typed") {
    sections.push({ key: "typed", title: t("gateway.plugins.sectionTyped"), cards: typedAll });
  } else if (filter === "schema") {
    sections.push({ key: "schema", title: t("gateway.plugins.sectionSchema"), cards: schemaAll });
  }

  const visible = sections.reduce((sum, section) => sum + section.cards.length, 0);
  const unavailableEntries = Object.entries(unavailable ?? {});

  return (
    <div className="plugin-editor">
      <PluginEditorToolbar
        search={search}
        onSearch={setSearch}
        filter={filter}
        onFilter={setFilter}
        count={visible}
      />

      <PluginUnavailableNotice
        entries={unavailableEntries}
        onRemove={() =>
          onChange(Object.fromEntries(
            Object.entries(value).filter(([name]) => !(name in (unavailable ?? {}))),
          ))}
      />

      {catalog?.loading ? <p className="hint">{t("gateway.plugins.catalogLoading")}</p> : null}
      {catalog?.error ? (
        <p className="hint">{t("gateway.plugins.catalogError", { message: catalog.error })}</p>
      ) : null}
      {!catalog?.loading && !catalog?.error && catalog?.probed === false ? (
        <p className="hint">{t("gateway.plugins.catalogUnprobed")}</p>
      ) : null}

      <PluginSectionList
        sections={sections}
        collapsed={collapsed}
        onToggle={(key) => setCollapsed((current) => ({ ...current, [key]: !current[key] }))}
        renderCard={renderCard}
      />

      {visible === 0 && !catalog?.loading ? (
        <p className="hint">{emptyLabel ?? t("gateway.plugins.empty")}</p>
      ) : null}
    </div>
  );
}
