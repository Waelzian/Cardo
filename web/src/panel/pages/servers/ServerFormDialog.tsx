import { useMutation, useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, fieldError, serversApi } from "@/panel/api";
import type { Server, ServerStatus } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import {
  Checkbox,
  CheckboxGroup,
  FormField,
  Input,
  Select,
  Switch,
} from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  SERVER_ACTIONS,
  actionKey,
  splitCommas,
} from "./serverFormat";
import { initialServerFormState, type ServerFormState as FormState } from "./serverFormModel";
import { extractNetworkFacts } from "./serverCapabilities";
import { SuggestedIpChip } from "./ServerNetworkPanel";

export function ServerFormDialog({ server, onClose, onSaved }: {
  server: Server | null;
  onClose: () => void;
  onSaved: (server: Server) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [state, setState] = useState<FormState>(() => initialServerFormState(server));
  const [error, setError] = useState<unknown>(null);
  const defaults = useQuery({
    queryKey: ["server-defaults"],
    queryFn: serversApi.defaults,
    enabled: !server,
    staleTime: 60_000,
    retry: false,
  });

  useEffect(() => {
    if (!server && defaults.data) {
      setState((current) => ({
        ...current,
        readOnly: defaults.data.readOnly,
        maintenanceMode: defaults.data.maintenanceMode,
        filesEnabled: defaults.data.filesEnabled,
        terminalEnabled: defaults.data.terminalEnabled,
        approvals: defaults.data.approvalActions,
      }));
    }
  }, [defaults.data, server]);

  const patch = (value: Partial<FormState>) => setState((current) => ({ ...current, ...value }));
  const networkFacts = extractNetworkFacts(server);

  const mutation = useMutation({
    mutationFn: () => {
      const payload = {
        name: state.name.trim(),
        hostname: state.hostname.trim() || null,
        displayAddress: state.address.trim() || null,
        privateIp: state.privateIp.trim() || null,
        tunnelIp: state.tunnelIp.trim() || null,
        publicIp: state.publicIp.trim() || null,
        tags: splitCommas(state.tags),
        readOnly: state.readOnly,
        maintenanceMode: state.maintenanceMode,
        filesEnabled: state.filesEnabled,
        terminalEnabled: state.terminalEnabled,
        approvalActions: state.approvals,
      };

      return server
        ? serversApi.update(server.id, { ...payload, status: state.status })
        : serversApi.create(payload);
    },
    onSuccess: (saved) => {
      notify("success", t(server ? "servers.updated" : "servers.created"));
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  const nameError = fieldError(error, "name")
    ?? (error && !state.name.trim() ? t("common.requiredField") : null);

  return (
    <Modal
      title={t(server ? "servers.form.edit" : "servers.form.create")}
      wide
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={mutation.isPending}
            disabled={!state.name.trim() || (!server && defaults.isLoading)}
            onClick={() => mutation.mutate()}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        {!server && defaults.isError ? (
          <p className="f-form-error f-span-2" role="alert">{t("common.loadFailed")}</p>
        ) : null}
        <FormField id="server-name" label={t("servers.form.name")} required error={nameError}>
          <Input value={state.name} autoFocus onChange={(event) => patch({ name: event.target.value })} />
        </FormField>

        <FormField id="server-hostname" label={t("servers.form.hostname")}>
          <Input value={state.hostname} onChange={(event) => patch({ hostname: event.target.value })} />
        </FormField>

        <FormField id="server-address" label={t("servers.form.address")} className="f-span-2">
          <Input value={state.address} onChange={(event) => patch({ address: event.target.value })} />
        </FormField>

        <FormField
          id="server-private-ip"
          label={t("servers.form.privateIp")}
          hint={<>{t("servers.form.privateIpHint")} <SuggestedIpChip ip={networkFacts?.suggestedPrivateIp} current={state.privateIp} onApply={(ip) => patch({ privateIp: ip })} /></>}
          className="f-span-2"
        >
          <Input value={state.privateIp} placeholder="10.0.0.12"
            onChange={(event) => patch({ privateIp: event.target.value })} />
        </FormField>

        <FormField
          id="server-tunnel-ip"
          label={t("servers.form.tunnelIp")}
          hint={<>{t("servers.form.tunnelIpHint")} <SuggestedIpChip ip={networkFacts?.suggestedTunnelIp} current={state.tunnelIp} onApply={(ip) => patch({ tunnelIp: ip })} /></>}
          className="f-span-2"
        >
          <Input value={state.tunnelIp} placeholder="100.64.0.12"
            onChange={(event) => patch({ tunnelIp: event.target.value })} />
        </FormField>

        <FormField
          id="server-public-ip"
          label={t("servers.form.publicIp")}
          hint={<>{t("servers.form.publicIpHint")} <SuggestedIpChip ip={networkFacts?.suggestedPublicIp} current={state.publicIp} onApply={(ip) => patch({ publicIp: ip })} /></>}
          className="f-span-2"
        >
          <Input value={state.publicIp} placeholder="203.0.113.12"
            onChange={(event) => patch({ publicIp: event.target.value })} />
        </FormField>

        <FormField
          id="server-tags"
          label={t("servers.form.tags")}
          hint={t("servers.form.tagsHint")}
          className={server ? undefined : "f-span-2"}
        >
          <Input value={state.tags} onChange={(event) => patch({ tags: event.target.value })} />
        </FormField>

        {server ? (
          <FormField id="server-status" label={t("servers.form.status")}>
            <Select
              value={state.status}
              onChange={(event) => patch({ status: event.target.value as ServerStatus })}
            >
              <option value="active">{t("servers.status.active")}</option>
              <option value="disabled">{t("servers.status.disabled")}</option>
            </Select>
          </FormField>
        ) : null}

        <FormField id="server-read-only" label={t("servers.form.readOnly")} hint={t("servers.form.readOnlyHint")}>
          <Switch
            checked={state.readOnly}
            onChange={(event) => patch({ readOnly: event.target.checked })}
          />
        </FormField>

        <FormField id="server-maintenance" label={t("servers.form.maintenance")} hint={t("servers.form.maintenanceHint")}>
          <Switch
            checked={state.maintenanceMode}
            onChange={(event) => patch({ maintenanceMode: event.target.checked })}
          />
        </FormField>

        <FormField
          id="server-files-enabled"
          label={t("servers.form.filesEnabled")}
          hint={t("servers.form.filesEnabledHint")}
        >
          <Switch
            checked={state.filesEnabled}
            onChange={(event) => patch({ filesEnabled: event.target.checked })}
          />
        </FormField>

        <FormField
          id="server-terminal-enabled"
          label={t("servers.form.terminalEnabled")}
          hint={t("servers.form.terminalEnabledHint")}
        >
          <Switch
            checked={state.terminalEnabled}
            onChange={(event) => patch({ terminalEnabled: event.target.checked })}
          />
        </FormField>

        <CheckboxGroup
          legend={t("servers.form.approvals")}
          hint={`${t("servers.form.approvalsHint")} ${t("servers.form.approvalsRecommend")}`}
          className="f-span-2"
        >
          <div className="servers-check-grid">
            {SERVER_ACTIONS.map((action) => (
              <label className="f-check-option" key={action}>
                <Checkbox
                  checked={state.approvals.includes(action)}
                  onChange={(event) => patch({
                    approvals: event.target.checked
                      ? [...state.approvals, action]
                      : state.approvals.filter((item) => item !== action),
                  })}
                />
                {t(actionKey(action))}
              </label>
            ))}
          </div>
        </CheckboxGroup>
      </div>
    </Modal>
  );
}
