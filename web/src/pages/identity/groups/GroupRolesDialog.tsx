import { useMutation, useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, groupsApi, rolesApi } from "@/api";
import type { Group } from "@/api/types";
import { Button } from "@/components/ui/Button";
import { TableSkeleton } from "@/components/ui/Feedback";
import { Checkbox, CheckboxGroup } from "@/components/ui/FormControls";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

type Props = {
  group: Group;
  onClose: () => void;
};

export function GroupRolesDialog({ group, onClose }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [roleIds, setRoleIds] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);

  const roles = useQuery({ queryKey: ["roles"], queryFn: rolesApi.list });
  const assigned = useQuery({
    queryKey: ["group-roles", group.id],
    queryFn: () => groupsApi.roles(group.id),
  });

  useEffect(() => {
    if (assigned.data) {
      setRoleIds(assigned.data.map((role) => role.id));
    }
  }, [assigned.data]);

  const mutation = useMutation({
    mutationFn: () => groupsApi.setRoles(group.id, roleIds),
    onSuccess: () => {
      notify("success", t("groups.rolesSaved"));
      onClose();
    },
    onError: (err) => {
      setError(errorMessage(err));
      notify("error", errorMessage(err));
    },
  });

  const loading = roles.isLoading || assigned.isLoading;

  return (
    <Modal
      title={t("groups.assignRoles")}
      description={group.name}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={loading}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      {loading ? (
        <TableSkeleton label={t("common.loading")} columns={3} rows={4} />
      ) : (
        <CheckboxGroup legend={t("users.roles")}>
          {(roles.data ?? []).map((role) => (
            <label className="f-check-option" key={role.id}>
              <Checkbox
                checked={roleIds.includes(role.id)}
                onChange={() => setRoleIds((current) => current.includes(role.id)
                  ? current.filter((id) => id !== role.id)
                  : [...current, role.id])}
              />
              <span>{role.name}{role.isBuiltin ? <span className="f-muted"> · {t("roles.builtin")}</span> : null}</span>
            </label>
          ))}
        </CheckboxGroup>
      )}
      {error ? <p className="f-form-error" role="alert">{error}</p> : null}
    </Modal>
  );
}
