import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, fieldError, usersApi } from "@/api";
import type { CreateUserResponse, Group, Role, UserDetail } from "@/api/types";
import { Button } from "@/components/ui/Button";
import { Checkbox, CheckboxGroup, FormField, Input, Select } from "@/components/ui/FormControls";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

type Props = {
  user: UserDetail | null;
  groups: Group[];
  roles: Role[];
  onClose: () => void;
  onSaved: (user: UserDetail, invitation?: CreateUserResponse["invitation"]) => void;
};

export function UserFormDialog({ user, groups, roles, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const editing = user !== null;

  const [userName, setUserName] = useState(user?.userName ?? "");
  const [displayName, setDisplayName] = useState(user?.displayName ?? "");
  const [email, setEmail] = useState(user?.email ?? "");
  const [roleIds, setRoleIds] = useState<string[]>(user?.roles.map((role) => role.id) ?? []);
  const [groupIds, setGroupIds] = useState<string[]>(user?.groups.map((group) => group.id) ?? []);
  const [mfaRequired, setMfaRequired] = useState(
    user?.mfaRequired === null || user?.mfaRequired === undefined ? "inherit" : String(user.mfaRequired),
  );
  const [sendInvitation, setSendInvitation] = useState(true);
  const [error, setError] = useState<unknown>(null);

  const mutation = useMutation({
    mutationFn: async () => {
      const payload = {
        displayName: displayName.trim(),
        email: email.trim() || null,
        roleIds,
        mfaRequired: mfaRequired === "inherit" ? null : mfaRequired === "true",
        groupIds,
      };

      if (editing) {
        return { user: await usersApi.update(user.id, payload) };
      }

      return usersApi.create({
        ...payload,
        userName: userName.trim(),
        sendInvitation,
      });
    },
    onSuccess: (result) => {
      notify("success", editing ? t("users.updated") : t("users.created"));
      onSaved(result.user, "invitation" in result ? result.invitation : undefined);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  function toggle(list: string[], id: string): string[] {
    return list.includes(id) ? list.filter((item) => item !== id) : [...list, id];
  }

  return (
    <Modal
      title={editing ? t("users.editTitle") : t("users.createTitle")}
      description={editing ? user.userName : undefined}
      wide
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            onClick={() => mutation.mutate()}
            busy={mutation.isPending}
            disabled={(!editing && !userName.trim()) || !displayName.trim()}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        {!editing ? (
          <FormField id="user-name" label={t("users.userName")} required error={fieldError(error, "userName")}>
            <Input value={userName} onChange={(event) => setUserName(event.target.value)} autoComplete="off" autoFocus />
          </FormField>
        ) : null}

        <FormField id="user-display-name" label={t("common.displayName")} required
          error={fieldError(error, "displayName")}>
          <Input value={displayName} onChange={(event) => setDisplayName(event.target.value)} />
        </FormField>

        <FormField id="user-email" label={t("auth.email")} error={fieldError(error, "email")}>
          <Input type="email" value={email} onChange={(event) => setEmail(event.target.value)} autoComplete="off" />
        </FormField>

        <FormField id="user-mfa" label={t("users.mfaRequired")}>
          <Select value={mfaRequired} onChange={(event) => setMfaRequired(event.target.value)}>
            <option value="inherit">{t("users.mfaInherit")}</option>
            <option value="true">{t("users.mfaYes")}</option>
            <option value="false">{t("users.mfaNo")}</option>
          </Select>
        </FormField>

        <CheckboxGroup className="f-span-2" legend={t("users.roles")}>
          {roles.map((role) => (
            <label className="f-check-option" key={role.id}>
              <Checkbox
                checked={roleIds.includes(role.id)}
                onChange={() => setRoleIds((current) => toggle(current, role.id))}
              />
              <span>{role.name}{role.isBuiltin ? <span className="f-muted"> · {t("roles.builtin")}</span> : null}</span>
            </label>
          ))}
        </CheckboxGroup>

        <CheckboxGroup
          className="f-span-2"
          legend={t("users.groups")}
          hint={groups.length === 0 ? t("users.groupsEmpty") : undefined}
        >
          {groups.map((group) => (
            <label className="f-check-option" key={group.id}>
              <Checkbox
                checked={groupIds.includes(group.id)}
                onChange={() => setGroupIds((current) => toggle(current, group.id))}
              />
              <span>{group.name}</span>
            </label>
          ))}
        </CheckboxGroup>

        {!editing ? (
          <FormField id="user-invite" className="f-span-2" label={t("users.sendInvitation")}>
            <Checkbox
              checked={sendInvitation}
              onChange={(event) => setSendInvitation(event.target.checked)}
            />
          </FormField>
        ) : null}
      </div>

      {error && !hasFieldErrors(error) ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </Modal>
  );
}

function hasFieldErrors(error: unknown): boolean {
  return Boolean(
    fieldError(error, "userName")
      || fieldError(error, "displayName")
      || fieldError(error, "email"),
  );
}
