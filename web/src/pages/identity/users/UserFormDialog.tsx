import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, fieldError, usersApi } from "@/api";
import type { CreateUserResponse, Group, Role, UserDetail } from "@/api/types";
import { Field } from "@/components/layout/Field";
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
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => mutation.mutate()}
            disabled={mutation.isPending || (!editing && !userName.trim()) || !displayName.trim()}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        {!editing ? (
          <Field label={t("users.userName")} htmlFor="user-name" error={fieldError(error, "userName")}>
            <div className={`field${fieldError(error, "userName") ? " field--invalid" : ""}`}>
              <input
                id="user-name"
                value={userName}
                onChange={(event) => setUserName(event.target.value)}
                autoComplete="off"
                autoFocus
              />
            </div>
          </Field>
        ) : null}

        <Field
          label={t("common.displayName")}
          htmlFor="user-display-name"
          error={fieldError(error, "displayName")}
        >
          <div className="field">
            <input
              id="user-display-name"
              value={displayName}
              onChange={(event) => setDisplayName(event.target.value)}
            />
          </div>
        </Field>

        <Field label={t("auth.email")} htmlFor="user-email" error={fieldError(error, "email")}>
          <div className="field">
            <input
              id="user-email"
              type="email"
              value={email}
              onChange={(event) => setEmail(event.target.value)}
              autoComplete="off"
            />
          </div>
        </Field>

        <Field label={t("users.mfaRequired")} htmlFor="user-mfa">
          <div className="field">
            <select
              id="user-mfa"
              value={mfaRequired}
              onChange={(event) => setMfaRequired(event.target.value)}
            >
              <option value="inherit">{t("users.mfaInherit")}</option>
              <option value="true">{t("users.mfaYes")}</option>
              <option value="false">{t("users.mfaNo")}</option>
            </select>
          </div>
        </Field>

        <div className="field-group span-2">
          <span className="field-label">{t("users.roles")}</span>
          <div className="check-group">
            {roles.map((role) => (
              <label className="check" key={role.id}>
                <input
                  type="checkbox"
                  checked={roleIds.includes(role.id)}
                  onChange={() => setRoleIds((current) => toggle(current, role.id))}
                />
                <span>
                  {role.name}
                  {role.isBuiltin ? <span className="muted"> · {t("roles.builtin")}</span> : null}
                </span>
              </label>
            ))}
          </div>
        </div>

        <div className="field-group span-2">
          <span className="field-label">{t("users.groups")}</span>
          <div className="check-group">
            {groups.map((group) => (
              <label className="check" key={group.id}>
                <input
                  type="checkbox"
                  checked={groupIds.includes(group.id)}
                  onChange={() => setGroupIds((current) => toggle(current, group.id))}
                />
                <span>{group.name}</span>
              </label>
            ))}
          </div>
        </div>

        {!editing ? (
          <label className="check span-2">
            <input
              type="checkbox"
              checked={sendInvitation}
              onChange={(event) => setSendInvitation(event.target.checked)}
            />
            <span>{t("users.sendInvitation")}</span>
          </label>
        ) : null}
      </div>

      {error && !hasFieldErrors(error) ? (
        <div className="notice notice--error" role="alert" style={{ marginTop: 14 }}>
          {errorMessage(error)}
        </div>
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
