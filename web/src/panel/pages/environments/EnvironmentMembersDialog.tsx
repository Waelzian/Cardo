import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import {
  errorMessage,
  usersApi,
  workspacesApi,
  type EnvironmentMemberSummary,
  type EnvironmentRole,
  type EnvironmentSummary,
} from "@/panel/api";
import { useSession } from "@/panel/hooks/panelSession";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";

type Props = {
  environment: EnvironmentSummary;
  onClose: () => void;
};

const ROLES: EnvironmentRole[] = ["admin", "operator", "viewer"];

export function EnvironmentMembersDialog({ environment, onClose }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const queryClient = useQueryClient();
  const canReadUsers = hasPermission(user, "users.read");
  const [userId, setUserId] = useState("");
  const [role, setRole] = useState<EnvironmentRole>("operator");

  const members = useQuery({
    queryKey: ["environment-members", environment.id],
    queryFn: () => workspacesApi.listMembers(environment.id),
  });

  const users = useQuery({
    queryKey: ["identity", "users", "workspace-picker"],
    queryFn: () => usersApi.list({ page: 1, pageSize: 100 }),
    enabled: canReadUsers,
  });

  const invalidate = () => {
    void queryClient.invalidateQueries({ queryKey: ["environment-members", environment.id] });
    void queryClient.invalidateQueries({ queryKey: ["environments", "accessible"] });
  };

  const upsert = useMutation({
    mutationFn: () => workspacesApi.upsertMember(environment.id, { userId: userId.trim(), role }),
    onSuccess: () => {
      notify("success", t("workspaces.memberSaved"));
      setUserId("");
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const remove = useMutation({
    mutationFn: (targetUserId: string) => workspacesApi.removeMember(environment.id, targetUserId),
    onSuccess: () => {
      notify("success", t("workspaces.memberRemoved"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const userNameMap = new Map(
    (users.data?.items ?? []).map((u) => [u.id, u.displayName ? `${u.displayName} (${u.userName})` : u.userName]),
  );

  const columns: ResourceColumn<EnvironmentMemberSummary>[] = [
    {
      key: "user",
      label: t("workspaces.memberUser"),
      rowHeader: true,
      cell: (row) => (
        <div>
          <div><strong>{userNameMap.get(row.userId) ?? row.userId}</strong></div>
          {userNameMap.has(row.userId) ? <div className="f-field__hint"><code>{row.userId}</code></div> : null}
        </div>
      ),
    },
    {
      key: "role",
      label: t("workspaces.memberRole"),
      cell: (row) => (
        <StatusBadge tone={row.role === "admin" ? "info" : row.role === "operator" ? "success" : "neutral"}>
          {t(`workspaces.role.${row.role}`)}
        </StatusBadge>
      ),
    },
    {
      key: "actions",
      label: t("common.actions"),
      cell: (row) => (
        <Button
          size="small"
          variant="danger"
          disabled={remove.isPending}
          onClick={() => remove.mutate(row.userId)}
        >
          {t("common.delete")}
        </Button>
      ),
    },
  ];

  return (
    <Modal
      title={t("workspaces.membersTitle", { name: `${environment.projectName} / ${environment.name}` })}
      description={t("workspaces.membersSubtitle")}
      wide
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-form-grid" style={{ marginBlockEnd: "var(--c-space-4)" }}>
        <FormField id="member-user" label={t("workspaces.memberUser")}>
          {canReadUsers ? (
            <Select value={userId} onChange={(event) => setUserId(event.target.value)}>
              <option value="">—</option>
              {(users.data?.items ?? []).map((item) => (
                <option key={item.id} value={item.id}>
                  {item.displayName ? `${item.displayName} (${item.userName})` : item.userName}
                </option>
              ))}
            </Select>
          ) : (
            <Input
              value={userId}
              placeholder={t("workspaces.memberUserPlaceholder")}
              onChange={(event) => setUserId(event.target.value)}
            />
          )}
        </FormField>

        <FormField id="member-role" label={t("workspaces.memberRole")}>
          <Select value={role} onChange={(event) => setRole(event.target.value as EnvironmentRole)}>
            {ROLES.map((item) => (
              <option key={item} value={item}>{t(`workspaces.role.${item}`)}</option>
            ))}
          </Select>
        </FormField>

        <div style={{ display: "flex", alignItems: "flex-end" }}>
          <Button
            variant="primary"
            busy={upsert.isPending}
            disabled={!userId.trim() || upsert.isPending}
            onClick={() => upsert.mutate()}
          >
            {t("workspaces.saveMember")}
          </Button>
        </div>
      </div>

      {members.isLoading ? (
        <TableSkeleton label={t("common.loading")} rows={3} />
      ) : (members.data ?? []).length === 0 ? (
        <EmptyState title={t("workspaces.members")} description={t("workspaces.noMembers")} />
      ) : (
        <ResourceTable
          caption={t("workspaces.members")}
          rows={members.data ?? []}
          rowKey={(row) => row.id}
          columns={columns}
        />
      )}
    </Modal>
  );
}
