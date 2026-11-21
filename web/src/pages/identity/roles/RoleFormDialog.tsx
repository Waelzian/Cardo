import { useMutation } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { errorMessage, fieldError, rolesApi } from "@/api";
import type { PermissionInfo, Role } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { permissionGroupKey, permissionKey } from "@/lib/permissionLabels";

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
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => mutation.mutate()}
            disabled={mutation.isPending || !name.trim()}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field label={t("roles.name")} htmlFor="role-name" error={fieldError(error, "name")}>
          <div className="field">
            <input
              id="role-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              autoFocus
            />
          </div>
        </Field>
        <Field label={t("common.description")} htmlFor="role-description">
          <div className="field">
            <input
              id="role-description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>
        </Field>
      </div>

      <h3 className="permission-title">{t("roles.selectPermissions")}</h3>
      <div className="permission-groups">
        {grouped.map(([group, items]) => {
          const groupKey = permissionGroupKey(group);
          return (
            <section key={group} className="permission-group">
              <h4>{groupKey ? t(groupKey) : group}</h4>
              <div className="check-group check-group--single">
                {items.map((item) => {
                  const key = permissionKey(item.value);
                  return (
                    <label className="check" key={item.value}>
                      <input
                        type="checkbox"
                        checked={selected.includes(item.value)}
                        onChange={() =>
                          setSelected((current) =>
                            current.includes(item.value)
                              ? current.filter((value) => value !== item.value)
                              : [...current, item.value],
                          )
                        }
                      />
                      <span>
                        {key ? t(key) : item.displayName}
                        <span className="muted"> · {item.value}</span>
                      </span>
                    </label>
                  );
                })}
              </div>
            </section>
          );
        })}
      </div>
    </Modal>
  );
}
