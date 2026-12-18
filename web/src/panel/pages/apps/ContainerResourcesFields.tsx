import type { AppContainerResourceOverride, AppManifestView } from "@/shared/api/types";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import type { useI18n } from "@/shared/i18n/I18nProvider";

type Translate = ReturnType<typeof useI18n>["t"];

export type ResourceDraft = {
  cpus: string;
  memoryMib: string;
};

export function buildInitialResourceDrafts(
  manifest: AppManifestView,
  existing?: AppContainerResourceOverride[] | null,
): Record<string, ResourceDraft> {
  const existingMap = new Map((existing ?? []).map((item) => [item.containerName, item]));
  const result: Record<string, ResourceDraft> = {};
  for (const container of manifest.spec.containers ?? []) {
    const current = existingMap.get(container.name);
    const cpus = current?.cpus ?? container.resources?.cpus ?? null;
    const memoryBytes = current?.memoryBytes ?? container.resources?.memoryBytes ?? null;
    result[container.name] = {
      cpus: cpus !== null && cpus !== undefined ? String(cpus) : "",
      memoryMib: memoryBytes !== null && memoryBytes !== undefined
        ? String(Math.round(memoryBytes / (1024 * 1024)))
        : "",
    };
  }
  return result;
}

export function validateResourceDrafts(
  manifest: AppManifestView,
  drafts: Record<string, ResourceDraft>,
  t: Translate,
): string | null {
  for (const container of manifest.spec.containers ?? []) {
    const draft = drafts[container.name];
    if (!draft) continue;
    const cpusText = draft.cpus.trim();
    if (cpusText.length > 0) {
      const cpus = Number(cpusText);
      if (!Number.isFinite(cpus) || cpus <= 0 || cpus > 128) {
        return t("apps.wizard.resourceInvalid", { container: container.name });
      }
    }
    const memText = draft.memoryMib.trim();
    if (memText.length > 0) {
      const mib = Number(memText);
      if (!Number.isFinite(mib) || mib < 32 || mib > 65536) {
        return t("apps.wizard.resourceInvalid", { container: container.name });
      }
    }
  }
  return null;
}

export function buildResourceOverridesPayload(
  manifest: AppManifestView,
  drafts: Record<string, ResourceDraft>,
): AppContainerResourceOverride[] {
  const items: AppContainerResourceOverride[] = [];
  for (const container of manifest.spec.containers ?? []) {
    const draft = drafts[container.name];
    if (!draft) continue;
    const cpus = draft.cpus.trim() ? Number(draft.cpus.trim()) : null;
    const memoryMib = draft.memoryMib.trim() ? Number(draft.memoryMib.trim()) : null;
    if (cpus !== null || memoryMib !== null) {
      items.push({
        containerName: container.name,
        cpus,
        memoryBytes: memoryMib !== null ? Math.round(memoryMib * 1024 * 1024) : null,
      });
    }
  }
  return items;
}

export function ContainerResourcesFields({
  manifest,
  values,
  onChange,
  t,
  idPrefix = "res",
}: {
  manifest: AppManifestView;
  values: Record<string, ResourceDraft>;
  onChange: (updater: (current: Record<string, ResourceDraft>) => Record<string, ResourceDraft>) => void;
  t: Translate;
  idPrefix?: string;
}) {
  const containers = manifest.spec.containers ?? [];
  if (containers.length === 0) return null;

  return (
    <details className="apps-resources-details">
      <summary>{t("apps.wizard.resources")}</summary>
      <p className="f-field__hint">{t("apps.wizard.resourcesHint")}</p>
      <div className="apps-resources-grid">
        {containers.map((container) => {
          const draft = values[container.name] ?? { cpus: "", memoryMib: "" };
          return (
            <div key={container.name} className="apps-form-grid">
              <FormField
                id={`${idPrefix}-${container.name}-cpus`}
                label={`${container.name} · ${t("apps.wizard.cpus")}`}
              >
                <Input
                  id={`${idPrefix}-${container.name}-cpus`}
                  type="number"
                  step="0.1"
                  min={0.1}
                  max={128}
                  value={draft.cpus}
                  onChange={(event) => {
                    const cpus = event.target.value;
                    onChange((current) => ({
                      ...current,
                      [container.name]: { ...(current[container.name] ?? { cpus: "", memoryMib: "" }), cpus },
                    }));
                  }}
                />
              </FormField>
              <FormField
                id={`${idPrefix}-${container.name}-mem`}
                label={`${container.name} · ${t("apps.wizard.memoryMib")}`}
              >
                <Input
                  id={`${idPrefix}-${container.name}-mem`}
                  type="number"
                  step="32"
                  min={32}
                  max={65536}
                  value={draft.memoryMib}
                  onChange={(event) => {
                    const memoryMib = event.target.value;
                    onChange((current) => ({
                      ...current,
                      [container.name]: { ...(current[container.name] ?? { cpus: "", memoryMib: "" }), memoryMib },
                    }));
                  }}
                />
              </FormField>
            </div>
          );
        })}
      </div>
    </details>
  );
}
