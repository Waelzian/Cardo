import { ArrowUpRight } from "lucide-react";
import { Link } from "react-router-dom";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import type { MessageKey } from "@/shared/i18n/messages";
import "./ProtocolSettingsPanel.css";

type Entry = {
  to: string;
  titleKey: MessageKey;
  hintKey: MessageKey;
  permission: string;
};

const entries: Entry[] = [
  {
    to: "/identity/scopes",
    titleKey: "settings.advancedScopesTitle",
    hintKey: "settings.advancedScopesHint",
    permission: "resources.read",
  },
  {
    to: "/identity/resources",
    titleKey: "settings.advancedResourcesTitle",
    hintKey: "settings.advancedResourcesHint",
    permission: "resources.read",
  },
  {
    to: "/identity/signing-keys",
    titleKey: "settings.advancedKeysTitle",
    hintKey: "settings.advancedKeysHint",
    permission: "signing_keys.read",
  },
];

/**
 * 协议与高级配置：OIDC 接入才会用到的授权范围、受保护资源与签名密钥。
 * 入口从一级菜单收进身份设置，日常管理不受影响，权限仍按原样校验。
 */
export function ProtocolSettingsPanel() {
  const { t } = useI18n();
  const { user } = useSession();
  const visible = entries.filter((entry) => hasPermission(user, entry.permission));

  return (
    <WorkspaceSection
      title={t("settings.advancedTitle")}
      description={t("settings.advancedSubtitle")}
    >
      {visible.length === 0 ? (
        <p className="f-advanced-empty">{t("settings.advancedEmpty")}</p>
      ) : (
        <ul className="f-advanced-links">
          {visible.map((entry) => (
            <li key={entry.to}>
              <Link className="f-advanced-link" to={entry.to}>
                <span className="f-advanced-link-text">
                  <strong>{t(entry.titleKey)}</strong>
                  <span>{t(entry.hintKey)}</span>
                </span>
                <span className="f-advanced-link-action">
                  {t("settings.advancedOpen")}
                  <ArrowUpRight size={16} aria-hidden="true" />
                </span>
              </Link>
            </li>
          ))}
        </ul>
      )}
    </WorkspaceSection>
  );
}
