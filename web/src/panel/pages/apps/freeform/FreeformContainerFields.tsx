import { Plus, Trash2 } from "lucide-react";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { FreeformState } from "./freeformModel";
import { Area, Section, SelectField, Text, Toggle } from "./fields";

export function FreeformContainerFields({ state, set }: {
  state: FreeformState;
  set: (next: FreeformState) => void;
}) {
  const { t } = useI18n();
  const patch = (values: Partial<FreeformState>) => set({ ...state, ...values });

  return (
    <>
      <Section title={t("freeform.section.image")}>
        <Text id="ff-image" label={t("freeform.image")} required mono
          value={state.image} onChange={(value) => patch({ image: value })} placeholder="nginx:1.27-alpine" />
      </Section>

      <Section title={t("freeform.section.ports")} description={t("freeform.portsHint")}>
        {state.ports.map((row, index) => (
          <div key={index} className="freeform-row">
            <Text id={`ff-port-name-${index}`} label={t("freeform.portName")} value={row.portName}
              onChange={(value) => patch({ ports: replace(state.ports, index, { ...row, portName: value }) })} />
            <Text id={`ff-port-container-${index}`} label={t("freeform.containerPort")} mono value={row.containerPort}
              onChange={(value) => patch({ ports: replace(state.ports, index, { ...row, containerPort: value }) })} />
            <Text id={`ff-port-host-${index}`} label={t("freeform.hostPort")} mono value={row.hostPort}
              onChange={(value) => patch({ ports: replace(state.ports, index, { ...row, hostPort: value }) })} />
            <FormField id={`ff-port-protocol-${index}`} label={t("freeform.protocol")}>
              <Select value={row.protocol}
                onChange={(event) => patch({
                  ports: replace(state.ports, index, { ...row, protocol: event.target.value as "tcp" | "udp" }),
                })}>
                <option value="tcp">TCP</option>
                <option value="udp">UDP</option>
              </Select>
            </FormField>
            <Button size="small" variant="quiet" onClick={() => patch({ ports: remove(state.ports, index) })}>
              <Trash2 size={14} aria-hidden="true" />
            </Button>
          </div>
        ))}
        <Button size="small" variant="secondary" onClick={() => patch({
          ports: [...state.ports, { portName: "", containerPort: "", hostPort: "", protocol: "tcp" }],
        })}>
          <Plus size={14} aria-hidden="true" />{t("freeform.addPort")}
        </Button>
      </Section>

      <Section title={t("freeform.section.storage")}>
        {state.volumes.map((row, index) => (
          <div key={`volume-${index}`} className="freeform-row">
            <Text id={`ff-volume-${index}`} label={t("freeform.volumeName")} mono value={row.name}
              onChange={(value) => patch({ volumes: replace(state.volumes, index, { ...row, name: value }) })} />
            <Text id={`ff-volume-path-${index}`} label={t("freeform.containerPath")} mono value={row.containerPath}
              onChange={(value) => patch({ volumes: replace(state.volumes, index, { ...row, containerPath: value }) })} />
            <Toggle id={`ff-volume-ro-${index}`} label={t("freeform.readOnly")} checked={row.readOnly}
              onChange={(value) => patch({ volumes: replace(state.volumes, index, { ...row, readOnly: value }) })} />
            <Button size="small" variant="quiet" onClick={() => patch({ volumes: remove(state.volumes, index) })}>
              <Trash2 size={14} aria-hidden="true" />
            </Button>
          </div>
        ))}
        <Button size="small" variant="secondary" onClick={() => patch({
          volumes: [...state.volumes, { name: "", containerPath: "", readOnly: false }],
        })}>
          <Plus size={14} aria-hidden="true" />{t("freeform.addVolume")}
        </Button>

        {state.binds.map((row, index) => (
          <div key={`bind-${index}`} className="freeform-row">
            <Text id={`ff-bind-${index}`} label={t("freeform.bindSource")} mono value={row.source}
              hint={t("freeform.bindHint")}
              onChange={(value) => patch({ binds: replace(state.binds, index, { ...row, source: value }) })} />
            <Text id={`ff-bind-path-${index}`} label={t("freeform.containerPath")} mono value={row.containerPath}
              onChange={(value) => patch({ binds: replace(state.binds, index, { ...row, containerPath: value }) })} />
            <Toggle id={`ff-bind-ro-${index}`} label={t("freeform.readOnly")} checked={row.readOnly}
              onChange={(value) => patch({ binds: replace(state.binds, index, { ...row, readOnly: value }) })} />
            <Button size="small" variant="quiet" onClick={() => patch({ binds: remove(state.binds, index) })}>
              <Trash2 size={14} aria-hidden="true" />
            </Button>
          </div>
        ))}
        <Button size="small" variant="secondary" onClick={() => patch({
          binds: [...state.binds, { source: "", containerPath: "", readOnly: false }],
        })}>
          <Plus size={14} aria-hidden="true" />{t("freeform.addBind")}
        </Button>

        <Area id="ff-files" label={t("freeform.files")} rows={3} value={state.filesText}
          hint={t("freeform.filesHint")}
          onChange={(value) => patch({ filesText: value })} />
      </Section>

      <Section title={t("freeform.section.resources")}>
        <Text id="ff-cpus" label={t("freeform.cpus")} mono value={state.cpus}
          onChange={(value) => patch({ cpus: value })} placeholder="0.5" />
        <Text id="ff-memory" label={t("freeform.memoryMb")} mono value={state.memoryMb}
          onChange={(value) => patch({ memoryMb: value })} placeholder="512" />
        <SelectField id="ff-restart" label={t("freeform.restartPolicy")} value={state.restartPolicy}
          onChange={(value) => patch({ restartPolicy: value })}>
          <option value="unless-stopped">{t("freeform.restart.unlessStopped")}</option>
          <option value="always">{t("freeform.restart.always")}</option>
          <option value="on-failure">{t("freeform.restart.onFailure")}</option>
          <option value="no">{t("freeform.restart.no")}</option>
        </SelectField>
      </Section>

      <details className="freeform-advanced">
        <summary>{t("freeform.advanced")}</summary>
        <div className="freeform-advanced__body">
          <Section title={t("freeform.section.registry")}>
            <Text id="ff-registry" label={t("containers.images.registry")}
              value={state.registryServer} onChange={(value) => patch({ registryServer: value })} />
            <Text id="ff-registry-user" label={t("containers.images.username")}
              value={state.registryUsername} onChange={(value) => patch({ registryUsername: value })} />
            <Text id="ff-network" label={t("freeform.networkMode")} value={state.networkMode}
              onChange={(value) => patch({ networkMode: value })} placeholder="bridge" />
            <Toggle id="ff-ro-root" label={t("freeform.readOnlyRootfs")} checked={state.readOnlyRootfs}
              onChange={(value) => patch({ readOnlyRootfs: value })} />
          </Section>

          <Section title={t("freeform.section.hooks")} description={t("freeform.hooksHint")}>
            <Area id="ff-post" label={t("freeform.postStart")} rows={2} value={state.postStart}
              onChange={(value) => patch({ postStart: value })} placeholder="wget -qO- http://127.0.0.1:8080/ready" />
            <Area id="ff-pre" label={t("freeform.preStop")} rows={2} value={state.preStop}
              onChange={(value) => patch({ preStop: value })} placeholder="nginx -s quit" />
          </Section>
        </div>
      </details>
    </>
  );
}

function replace<T>(items: T[], index: number, value: T): T[] {
  return items.map((item, current) => (current === index ? value : item));
}

function remove<T>(items: T[], index: number): T[] {
  return items.filter((_, current) => current !== index);
}
