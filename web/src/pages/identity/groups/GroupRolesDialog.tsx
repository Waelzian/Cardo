import { useMutation, useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, groupsApi, rolesApi } from "@/api";
import type { Group } from "@/api/types";
import { LoadingBlock } from "@/components/layout/Field";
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
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => mutation.mutate()}
            disabled={mutation.isPending || loading}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      {loading ? (
        <LoadingBlock label={t("common.loading")} />
      ) : (
        <div className="check-group">
          {(roles.data ?? []).map((role) => (
            <label className="check" key={role.id}>
              <input
                type="checkbox"
                checked={roleIds.includes(role.id)}
                onChange={() =>
                  setRoleIds((current) =>
                    current.includes(role.id)
                      ? current.filter((id) => id !== role.id)
                      : [...current, role.id],
                  )
                }
              />
              <span>
                {role.name}
                {role.isBuiltin ? <span className="muted"> · {t("roles.builtin")}</span> : null}
              </span>
            </label>
          ))}
        </div>
      )}
      {error ? (
        <div className="notice notice--error" role="alert" style={{ marginTop: 14 }}>
          {error}
        </div>
      ) : null}
    </Modal>
  );
}
