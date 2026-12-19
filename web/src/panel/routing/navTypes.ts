import type { LucideIcon } from "lucide-react";
import type { MessageKey } from "@/shared/i18n/messages";

export type NavItem = {
  to: string;
  labelKey: MessageKey;
  /** Any one of these permissions makes the item visible (takes precedence). */
  permissions?: string[];
  /** All of these permissions are required; combined with permission/permissions as AND. */
  allPermissions?: string[];
  permission?: string;
  match?: (pathname: string) => boolean;
};

export type NavGroup = {
  labelKey?: MessageKey;
  items: NavItem[];
};

export type NavModule = {
  id: "overview" | "observe" | "nodes" | "apps" | "gateway" | "certificates" | "identity" | "audit";
  to: string;
  labelKey: MessageKey;
  shortLabelKey?: MessageKey;
  icon: LucideIcon;
  /** Any one of these permissions makes the module visible. */
  permissions: string[];
  groups: NavGroup[];
  match: (pathname: string) => boolean;
};
