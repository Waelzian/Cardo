import { ChevronDown, LogOut, Settings, ShieldCheck, User } from "lucide-react";
import { useEffect, useId, useRef, useState } from "react";
import { useLocation } from "react-router-dom";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { initials } from "@/shared/lib/format";
import "./AccountMenu.css";

const accountLinks: { path: string; label: MessageKey; icon: typeof User }[] = [
  { path: "/account/profile", label: "top.profile", icon: User },
  { path: "/account/security", label: "top.security", icon: ShieldCheck },
  { path: "/account/sessions", label: "nav.accountSessions", icon: Settings },
];

export function AccountMenu({
  name,
  issuer,
  onSignOut,
}: {
  name: string;
  issuer: string;
  onSignOut: () => void;
}) {
  const { t } = useI18n();
  const location = useLocation();
  const accountBase = issuer.replace(/\/$/, "");
  const switchUrl = `/auth/login?switch=1&returnUrl=${encodeURIComponent(
    `${location.pathname}${location.search}`,
  )}`;
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLDivElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const id = useId();

  useEffect(() => {
    if (!open) return;

    function onPointerDown(event: PointerEvent) {
      if (!root.current?.contains(event.target as Node)) setOpen(false);
    }

    window.addEventListener("pointerdown", onPointerDown);
    return () => window.removeEventListener("pointerdown", onPointerDown);
  }, [open]);

  return (
    <div className="shell-account" ref={root}
      onBlur={(event) => {
        if (event.relatedTarget && !event.currentTarget.contains(event.relatedTarget)) setOpen(false);
      }}
      onKeyDown={(event) => {
        if (open && event.key === "Escape") {
          event.stopPropagation();
          setOpen(false);
          trigger.current?.focus();
        }
      }}>
      <button ref={trigger} type="button" className="shell-account-trigger"
        aria-controls={id} aria-expanded={open} aria-label={`${t("nav.account")}: ${name}`}
        onClick={(event) => {
          event.currentTarget.focus();
          setOpen((value) => !value);
        }}>
        <span className="shell-account-avatar" aria-hidden="true">{initials(name)}</span>
        <span className="shell-account-name">{name}</span>
        <ChevronDown size={14} strokeWidth={1.5} aria-hidden="true" />
      </button>

      <div className="shell-account-popup" id={id} hidden={!open}>
        <div className="shell-account-heading">
          <span>{t("top.signedInAs")}</span>
          <b>{name}</b>
        </div>
        {accountLinks.map(({ path, label, icon: Icon }) => (
          <a
            key={path}
            href={`${accountBase}${path}`}
            onClick={() => setOpen(false)}
          >
            <Icon size={16} strokeWidth={1.5} aria-hidden="true" />
            {t(label)}
          </a>
        ))}
        <a href={switchUrl} onClick={() => setOpen(false)}>
          <User size={16} strokeWidth={1.5} aria-hidden="true" />
          {t("top.switchAccount")}
        </a>
        <button type="button" onClick={onSignOut}>
          <LogOut size={16} strokeWidth={1.5} aria-hidden="true" />
          {t("top.signOut")}
        </button>
      </div>
    </div>
  );
}
