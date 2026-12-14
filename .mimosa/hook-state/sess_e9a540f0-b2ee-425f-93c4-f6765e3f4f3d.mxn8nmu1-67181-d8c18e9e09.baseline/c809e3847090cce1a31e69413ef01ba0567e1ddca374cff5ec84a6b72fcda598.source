import { useMutation } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { errorMessage, fieldError, rolesApi } from "@/panel/api";
import type { PermissionInfo, Role } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox } from "@/shared/components/ui/FormControls";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { permissionGroupKey, permissionKey } from "@/shared/lib/permissionLabels";

type Props = {
  role: Role | null;
  permissions: PermissionInfo[];
  onClose: () => void;
  onSaved: (role: Role) => void;
};

export function RoleFormDialog({ role, permissions, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(role?.name ?? "");
  const [description, setDescription] = useState(role?.description ?? "");
  const [selected, setSelected] = useState<string[]>(role?.permissions ?? []);
  const [error, setError] = useState<unknown>(null);

  const grouped = useMemo(() => {
    const map = new Map<string, PermissionInfo[]>();
    for (const item of permissions) {
      map.set(item.group, [...(map.get(item.group) ?? []), item]);
    }
    return [...map.entries()];
  }, [permissions]);

  const mutation = useMutation({
    mutationFn: () =>
      role
        ? rolesApi.update(role.id, name.trim(), description.trim() || null, selected)
        : rolesApi.create(name.trim(), description.trim() || null, selected),
    onSuccess: (saved) => {
      notify("success", role ? t("roles.updated") : t("roles.created"));
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={role ? t("roles.editTitle") : t("roles.createTitle")}
      onClose={onClose}
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!name.trim()}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField id="role-name" label={t("roles.name")} required error={fieldError(error, "name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} autoFocus />
        </FormField>
        <FormField id="role-description" label={t("common.description")}>
          <Input value={description} onChange={(event) => setDescription(event.target.value)} />
        </FormField>
      </div>

      <h3 className="f-permission-title">{t("roles.selectPermissions")}</h3>
      <div className="f-permission-groups">
        {grouped.map(([group, items]) => {
          const groupKey = permissionGroupKey(group);
          return (
            <section key={group}>
              <h4>{groupKey ? t(groupKey) : group}</h4>
              <div className="f-check-options f-check-options--column">
                {items.map((item) => {
                  const key = permissionKey(item.value);
                  return (
                    <label className="f-check-option" key={item.value}>
                      <Checkbox
                        checked={selected.includes(item.value)}
                        onChange={() => setSelected((current) => current.includes(item.value)
                          ? current.filter((value) => value !== item.value)
                          : [...current, item.value])}
                      />
                      <span>{key ? t(key) : item.displayName}<span className="f-muted"> · {item.value}</span></span>
                    </label>
                  );
                })}
              </div>
            </section>
          );
        })}
      </div>

      {error && !fieldError(error, "name") ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </Modal>
  );
}
