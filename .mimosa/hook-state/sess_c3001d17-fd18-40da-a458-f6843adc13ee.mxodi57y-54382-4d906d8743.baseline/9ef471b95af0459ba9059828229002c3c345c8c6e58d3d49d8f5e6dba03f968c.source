import type { AppManifestView } from "@/shared/api/types";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ContainerCard, ProcessCard } from "./BlueprintComponents";

export function AppBlueprint({ manifest }: { manifest: AppManifestView }) {
  const { t } = useI18n();
  // 契约字段可能被老包或导入包省略；逐层兜底，避免异常数据导致整页白屏。
  const spec = manifest?.spec;
  const isProcess = spec?.runtime === "process";
  const containers = spec?.containers ?? [];
  const processes = spec?.processes ?? [];
  const components = isProcess ? processes.length : containers.length;

  const ports = [
    ...containers.flatMap((container) =>
      (container?.ports ?? []).map((port) => ({ ...port, component: container.name }))),
    ...processes.flatMap((process) =>
      (process?.ports ?? []).map((port) => ({ ...port, component: process.name }))),
  ];
  const volumes = containers.flatMap((container) =>
    (container?.volumes ?? []).map((volume) => ({ ...volume, component: container.name })));
  const files = [
    ...containers.flatMap((container) =>
      (container?.files ?? []).map((file) => ({ ...file, component: container.name }))),
    ...processes.flatMap((process) =>
      (process?.files ?? []).map((file) => ({ ...file, component: process.name }))),
  ];
  const parameters = spec?.parameters ?? [];
  const dependsOn = spec?.dependsOn ?? [];
  const constraints = spec?.constraints;
  const constraintArch = constraints?.arch ?? [];
  const constraintTags = constraints?.tags ?? [];

  return (
    <div className="app-blueprint">
      <dl className="app-blueprint__stats">
        <div>
          <dt>{t(isProcess ? "apps.blueprint.summary.processes" : "apps.blueprint.summary.containers")}</dt>
          <dd className="mono">{components}</dd>
        </div>
        <div>
          <dt>{t("apps.blueprint.summary.ports")}</dt>
          <dd className="mono">{ports.length}</dd>
        </div>
        <div>
          <dt>{t("apps.blueprint.summary.storage")}</dt>
          <dd className="mono">{volumes.length + files.length}</dd>
        </div>
        <div>
          <dt>{t("apps.blueprint.summary.parameters")}</dt>
          <dd className="mono">{parameters.length}</dd>
        </div>
      </dl>

      <section className="app-blueprint__section" aria-labelledby="blueprint-composition">
        <h2 id="blueprint-composition">{t("apps.blueprint.composition")}</h2>
        <div className="blueprint-containers">
          {isProcess
            ? processes.map((process) => <ProcessCard key={process.name} process={process} />)
            : containers.map((container) => <ContainerCard key={container.name} container={container} />)}
        </div>
      </section>

      {ports.length > 0 ? (
        <section className="app-blueprint__section" aria-labelledby="blueprint-ports">
          <h2 id="blueprint-ports">{t("apps.blueprint.ports")}</h2>
          <div className="f-resource-scroll">
            <table className="f-resource-table">
              <caption className="sr-only">{t("apps.blueprint.ports")}</caption>
              <thead>
                <tr>
                  <th scope="col">{t("apps.blueprint.port.name")}</th>
                  <th scope="col">{t(isProcess ? "apps.blueprint.process" : "apps.blueprint.container")}</th>
                  <th scope="col">{t(isProcess ? "apps.blueprint.port.listen" : "apps.blueprint.port.container")}</th>
                  <th scope="col">{t("apps.blueprint.port.protocol")}</th>
                  <th scope="col">{t("apps.blueprint.port.host")}</th>
                </tr>
              </thead>
              <tbody>
                {ports.map((port) => (
                  <tr key={`${port.component}/${port.name}`}>
                    <th scope="row">{port.name}</th>
                    <td className="mono">{port.component}</td>
                    <td className="mono">{port.containerPort}</td>
                    <td className="mono">{port.protocol}</td>
                    <td className="mono">{port.defaultHostPort ?? "—"}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      ) : null}

      {volumes.length > 0 || files.length > 0 ? (
        <section className="app-blueprint__section" aria-labelledby="blueprint-storage">
          <h2 id="blueprint-storage">{t("apps.blueprint.storage")}</h2>
          {volumes.length > 0 ? (
            <div className="f-resource-scroll">
              <table className="f-resource-table">
                <caption className="sr-only">{t("apps.blueprint.storage")}</caption>
                <thead>
                  <tr>
                    <th scope="col">{t("apps.blueprint.volume.name")}</th>
                    <th scope="col">{t("apps.blueprint.container")}</th>
                    <th scope="col">{t("apps.blueprint.volume.path")}</th>
                    <th scope="col">{t("apps.blueprint.volume.mode")}</th>
                  </tr>
                </thead>
                <tbody>
                  {volumes.map((volume) => (
                    <tr key={`${volume.component}/${volume.name}`}>
                      <th scope="row" className="mono">{volume.name}</th>
                      <td className="mono">{volume.component}</td>
                      <td className="mono">{volume.containerPath}</td>
                      <td>
                        {volume.readOnly
                          ? <StatusBadge tone="neutral">{t("apps.blueprint.readonly")}</StatusBadge>
                          : <StatusBadge tone="info">{t("apps.blueprint.writable")}</StatusBadge>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          ) : null}

          {files.map((file) => (
            <details className="blueprint-file" key={`${file.component}${file.path}`}>
              <summary>
                <code className="mono">{file.path}</code>
                <span className="blueprint-file__meta">
                  {file.component} · {t("apps.blueprint.file.mode", { mode: file.mode?.toString(8) ?? "—" })}
                </span>
              </summary>
              <pre className="blueprint-file__content mono">{file.content}</pre>
            </details>
          ))}
        </section>
      ) : null}

      {parameters.length > 0 ? (
        <section className="app-blueprint__section" aria-labelledby="blueprint-parameters">
          <h2 id="blueprint-parameters">{t("apps.blueprint.parameters")}</h2>
          <div className="f-resource-scroll">
            <table className="f-resource-table">
              <caption className="sr-only">{t("apps.blueprint.parameters")}</caption>
              <thead>
                <tr>
                  <th scope="col">{t("apps.blueprint.parameter.key")}</th>
                  <th scope="col">{t("apps.blueprint.parameter.label")}</th>
                  <th scope="col">{t("apps.blueprint.parameter.type")}</th>
                  <th scope="col">{t("apps.blueprint.parameter.default")}</th>
                </tr>
              </thead>
              <tbody>
                {parameters.map((parameter) => (
                  <tr key={parameter.key}>
                    <th scope="row" className="mono">{parameter.key}</th>
                    <td>
                      {parameter.label ?? "—"}
                      {parameter.required
                        ? <> <StatusBadge tone="warning">{t("apps.blueprint.required")}</StatusBadge></>
                        : null}
                    </td>
                    <td className="mono">{parameter.type ?? "—"}</td>
                    <td className="mono">{parameter.default ?? "—"}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      ) : null}

      {dependsOn.length > 0 || Boolean(constraints?.os) || constraintArch.length > 0 || constraintTags.length > 0 ? (
        <section className="app-blueprint__section" aria-labelledby="blueprint-constraints">
          <h2 id="blueprint-constraints">{t("apps.blueprint.constraints")}</h2>
          <div className="blueprint-tags">
            {constraints?.os ? <span className="blueprint-tag mono">{constraints.os}</span> : null}
            {constraintArch.map((arch) => <span className="blueprint-tag mono" key={arch}>{arch}</span>)}
            {constraintTags.map((tag) => <span className="blueprint-tag" key={tag}>{tag}</span>)}
            {dependsOn.map((slug) => (
              <span className="blueprint-tag blueprint-tag--dep" key={slug}>
                {t("apps.blueprint.depends")} · {slug}
              </span>
            ))}
          </div>
        </section>
      ) : null}
    </div>
  );
}
