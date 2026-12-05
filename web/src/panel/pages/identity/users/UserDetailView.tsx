import { ArrowLeft } from "lucide-react";
import type { UserDetail } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { UserStatusBadge } from "../shared/IdentityStatus";

export function UserDetailView({
  user,
  sessionCount,
  canWrite,
  canSessions,
  onBack,
  onEdit,
  onToggleStatus,
  onResendInvitation,
  onResetMfa,
  onOpenSessions,
  onDelete,
}: {
  user: UserDetail;
  sessionCount?: number;
  canWrite: boolean;
  canSessions: boolean;
  onBack: () => void;
  onEdit: () => void;
  onToggleStatus: () => void;
  onResendInvitation: () => void;
  onResetMfa: () => void;
  onOpenSessions: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const mfa = [
    user.hasTotp ? "TOTP" : null,
    user.passkeyCount > 0 ? `${user.passkeyCount} Passkey` : null,
  ].filter(Boolean);

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("users.backToList")}
      </Button>
      <WorkspaceHeading
        title={user.displayName}
        description={[user.userName, user.email].filter(Boolean).join(" · ")}
        status={<UserStatusBadge status={user.status} />}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <Button variant="secondary" onClick={onToggleStatus}>
              {user.status === "active" ? t("users.deactivate") : t("users.activate")}
            </Button>
          </>
        )}
      />

      {canWrite || canSessions ? (
        <div className="workspace-detail-actions">
          {canWrite && user.status === "pending" ? (
            <Button size="small" variant="quiet" onClick={onResendInvitation}>{t("users.resendInvitation")}</Button>
          ) : null}
          {canWrite ? (
            <Button size="small" variant="quiet" onClick={onResetMfa}>{t("users.resetMfa")}</Button>
          ) : null}
          {canSessions ? (
            <Button size="small" variant="quiet" onClick={onOpenSessions}>{t("users.sessions")}</Button>
          ) : null}
          {canWrite ? (
            <Button size="small" variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          ) : null}
        </div>
      ) : null}

      <dl className="f-meta">
        <div>
          <dt>{t("users.roles")}</dt>
          <dd>{user.roles.map((role) => role.name).join(", ") || t("users.noRoles")}</dd>
        </div>
        <div>
          <dt>{t("users.groups")}</dt>
          <dd>{user.groups.map((group) => group.name).join(", ") || t("users.noGroups")}</dd>
        </div>
        <div>
          <dt>MFA</dt>
          <dd>{mfa.join(" · ") || "—"}</dd>
        </div>
        <div>
          <dt>{t("users.lastLogin")}</dt>
          <dd>{formatDateTime(user.lastLoginAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd>{formatDateTime(user.createdAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("common.updated")}</dt>
          <dd>{formatDateTime(user.updatedAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("auth.email")}</dt>
          <dd>{user.emailVerifiedAt ? t("users.emailVerified") : t("users.emailUnverified")}</dd>
        </div>
        {user.invitationExpiresAt ? (
          <div>
            <dt>{t("users.invitationExpires")}</dt>
            <dd>{formatDateTime(user.invitationExpiresAt, lang)}</dd>
          </div>
        ) : null}
        {user.isLocked ? (
          <div>
            <dt>{t("common.status")}</dt>
            <dd>{t("users.locked")}</dd>
          </div>
        ) : null}
        <div>
          <dt>{t("common.id")}</dt>
          <dd className="mono">{user.id}</dd>
        </div>
      </dl>

      <section className="workspace-subsection" aria-labelledby="user-refs">
        <h2 id="user-refs">{t("users.seeAlso")}</h2>
        <ul className="workspace-list">
          <li><span>{t("users.roles")}</span><b>{user.roles.length}</b></li>
          <li><span>{t("users.groups")}</span><b>{user.groups.length}</b></li>
          <li><span>{t("account.passkeys")}</span><b>{user.passkeyCount}</b></li>
          <li><span>{t("users.sessions")}</span><b>{sessionCount ?? "—"}</b></li>
        </ul>
      </section>
    </article>
  );
}
