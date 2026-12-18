import { useQuery } from "@tanstack/react-query";
import { appsApi } from "@/panel/api";
import type { AppPackageVersionSummary } from "@/shared/api/types";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { useDeployWizard } from "./useDeployWizard";

type Wizard = ReturnType<typeof useDeployWizard>;

export function VersionPanel({ wizard }: { wizard: Wizard }) {
  const { t } = useI18n();
  return (
    <div className="f-stack">
      {wizard.summary.system && <p className="apps-notice">{t("apps.wizard.systemNote")}</p>}
      <FormField id="deploy-version" label={t("apps.wizard.step.version")} required>
        <Select
          id="deploy-version"
          value={wizard.versionId}
          onChange={(event) => wizard.setVersionId(event.target.value)}
        >
          {wizard.versions.map((version) => (
            <option key={version.id} value={version.id}>
              {version.version} · {version.publishedAt.slice(0, 10)}
            </option>
          ))}
        </Select>
      </FormField>
      <dl className="apps-meta">
        <div><dt>{t("apps.wizard.reviewPackage")}</dt><dd>{wizard.summary.name}</dd></div>
        <div><dt>slug</dt><dd className="mono">{wizard.summary.slug}</dd></div>
        <div><dt>{t("apps.table.source")}</dt><dd>{t(`apps.source.${wizard.summary.source}`)}</dd></div>
        <div><dt>{t("apps.wizard.reviewNode")}</dt><dd>{wizard.manifest.spec.constraints.os} / {wizard.manifest.spec.constraints.arch.join(", ")}</dd></div>
      </dl>
      <VersionNotes version={wizard.versions.find((item) => item.id === wizard.versionId)} />
    </div>
  );
}

function VersionNotes({ version }: { version?: AppPackageVersionSummary }) {
  const { t } = useI18n();
  if (!version?.releaseNotes) {
    return null;
  }
  return (
    <FormField id="deploy-notes" label={t("apps.publish.releaseNotes")}>
      <p className="f-field__hint">{version.releaseNotes}</p>
    </FormField>
  );
}

export function ConfigPanel({ wizard }: { wizard: Wizard }) {
  const { t } = useI18n();
  if (wizard.parameters.length === 0) {
    return <p className="f-field__hint">{t("apps.wizard.noParameters")}</p>;
  }

  return (
    <div className="apps-form-grid">
      {wizard.parameters.map((parameter) => {
        const isSecret = parameter.type === "secret";
        const value = isSecret ? wizard.secrets[parameter.key] ?? "" : wizard.config[parameter.key] ?? "";
        const id = `deploy-param-${parameter.key}`;
        return (
          <FormField
            key={parameter.key}
            id={id}
            label={parameter.label}
            hint={isSecret ? t("apps.wizard.secretHint") : parameter.description ?? undefined}
            required={parameter.required}
          >
            <Input
              id={id}
              type={isSecret ? "password" : parameter.type === "int" ? "number" : "text"}
              value={value}
              autoComplete={isSecret ? "new-password" : "off"}
              onChange={(event) => {
                const next = event.target.value;
                if (isSecret) {
                  wizard.setSecrets((current) => ({ ...current, [parameter.key]: next }));
                } else {
                  wizard.setConfig((current) => ({ ...current, [parameter.key]: next }));
                }
              }}
            />
          </FormField>
        );
      })}
    </div>
  );
}

export function PlacementPanel({ wizard }: { wizard: Wizard }) {
  const { t } = useI18n();
  const constraintTags = wizard.manifest.spec.constraints?.tags ?? [];
  const constraintArch = wizard.manifest.spec.constraints?.arch ?? [];
  const tagList = Array.from(new Set([
    ...constraintTags,
    ...wizard.tags.split(",").map((item) => item.trim()).filter(Boolean),
  ]));
  const nodes = useQuery({
    queryKey: ["app-placement", wizard.runtime, constraintArch.join(","), tagList.join(",")],
    queryFn: () => appsApi.placement({
      tags: tagList.join(",") || undefined,
      arch: constraintArch.join(",") || undefined,
      runtime: wizard.runtime,
    }),
    staleTime: 15_000,
  });

  return (
    <div className="f-stack">
      <FormField id="deploy-name" label={t("apps.wizard.name")} hint={t("apps.wizard.nameHint")} required>
        <Input id="deploy-name" value={wizard.name} onChange={(event) => wizard.setName(event.target.value)} />
      </FormField>

      <FormField id="deploy-mode" label={t("apps.wizard.reviewNode")}>
        <Select
          id="deploy-mode"
          value={wizard.mode}
          onChange={(event) => wizard.setMode(event.target.value as "node" | "labels")}
        >
          <option value="node">{t("apps.wizard.mode.node")}</option>
          <option value="labels">{t("apps.wizard.mode.labels")}</option>
        </Select>
      </FormField>

      {wizard.mode === "node" ? (
        <FormField id="deploy-node" label={t("apps.wizard.node")} required>
          <Select id="deploy-node" value={wizard.nodeId} onChange={(event) => wizard.setNodeId(event.target.value)}>
            <option value="">—</option>
            {(nodes.data?.items ?? []).map((node) => (
              <option key={node.id} value={node.id} disabled={!node.eligible}>
                {node.name} · {node.os ?? "?"}/{node.arch ?? "?"} · {node.deploymentCount} {t("apps.table.deployments")}
                {node.eligible ? "" : ` · ${t("apps.wizard.nodeIneligible")}`}
              </option>
            ))}
          </Select>
        </FormField>
      ) : (
        <FormField id="deploy-tags" label={t("apps.wizard.tags")} hint={t("apps.wizard.tagsHint")}>
          <Input id="deploy-tags" value={wizard.tags} onChange={(event) => wizard.setTags(event.target.value)} />
        </FormField>
      )}

      {wizard.mode === "node" && wizard.nodeId && (() => {
        const node = nodes.data?.items.find((item) => item.id === wizard.nodeId);
        if (!node || node.eligible) return null;
        return (
          <p className="apps-notice apps-notice--error" role="alert">
            {t("apps.wizard.nodeReasons", { reasons: node.reasons.join(" · ") })}
          </p>
        );
      })()}

      {wizard.portEntries.length > 0 && (
        <fieldset className="apps-ports">
          <legend>{t("apps.wizard.ports")}</legend>
          <p className="f-field__hint">{t("apps.wizard.portHint")}</p>
          {wizard.portEntries.map((entry) => (
            <FormField
              key={entry.key}
              id={`port-${entry.key}`}
              label={t("apps.wizard.port", { container: entry.containerName, port: entry.portName })}
              hint={`${entry.containerPort}/${entry.protocol}`}
            >
              <Input
                id={`port-${entry.key}`}
                type="number"
                min={1}
                max={65535}
                value={wizard.ports[entry.key] ?? ""}
                onChange={(event) => {
                  const value = Number(event.target.value);
                  wizard.setPorts((current) => ({ ...current, [entry.key]: value }));
                }}
              />
            </FormField>
          ))}
        </fieldset>
      )}
    </div>
  );
}

export function ReviewPanel({ wizard }: { wizard: Wizard }) {
  const { t } = useI18n();
  const constraintTags = wizard.manifest.spec.constraints?.tags ?? [];
  const constraintArch = wizard.manifest.spec.constraints?.arch ?? [];
  const placementTags = Array.from(new Set([
    ...constraintTags,
    ...wizard.tags.split(",").map((item) => item.trim()).filter(Boolean),
  ]));
  const nodes = useQuery({
    queryKey: ["app-placement", wizard.runtime, constraintArch.join(","), placementTags.join(",")],
    queryFn: () => appsApi.placement({
      tags: placementTags.join(",") || undefined,
      arch: constraintArch.join(",") || undefined,
      runtime: wizard.runtime,
    }),
    staleTime: 15_000,
  });
  const node = wizard.mode === "node"
    ? (nodes.data?.items.find((item) => item.id === wizard.nodeId)?.name ?? wizard.nodeId)
    : wizard.tags || "—";
  return (
    <div className="f-stack">
      <dl className="apps-meta">
        <div><dt>{t("apps.wizard.reviewPackage")}</dt><dd>{wizard.summary.name} · {wizard.versions.find((item) => item.id === wizard.versionId)?.version}</dd></div>
        <div><dt>{t("apps.wizard.name")}</dt><dd>{wizard.name}</dd></div>
        <div><dt>{t("apps.wizard.reviewNode")}</dt><dd className="mono">{node}</dd></div>
        <div><dt>{t("apps.wizard.reviewPorts")}</dt><dd className="mono">{wizard.portEntries.map((entry) => `${entry.containerPort}→${wizard.ports[entry.key] ?? "?"}`).join(" · ") || "—"}</dd></div>
      </dl>
      {wizard.parameters.length > 0 && (
        <dl className="apps-meta">
          {wizard.parameters.map((parameter) => (
            <div key={parameter.key}>
              <dt>{parameter.label}</dt>
              <dd className="mono">
                {parameter.type === "secret"
                  ? (wizard.secrets[parameter.key] ? "••••••" : "—")
                  : (wizard.config[parameter.key] || "—")}
              </dd>
            </div>
          ))}
        </dl>
      )}
      {wizard.summary.system && <p className="apps-notice">{t("apps.wizard.systemNote")}</p>}
    </div>
  );
}
