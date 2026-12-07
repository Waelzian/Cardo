import { useQuery } from "@tanstack/react-query";
import { Link, useLocation } from "react-router-dom";
import { useRef } from "react";
import { changesetsApi } from "@/panel/api";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { findActiveItem, findModule, itemMatches, itemVisible } from "@/panel/routing";
import { useSlidingIndicator } from "@/shared/hooks/useSlidingIndicator";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import "./SubNav.css";

export function SubNav({ close }: { close?: () => void }) {
  const { t } = useI18n();
  const { pathname } = useLocation();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const module = findModule(pathname);
  const active = findActiveItem(pathname);
  const changes = useQuery({
    queryKey: ["gateway-changeset", scope.depId],
    queryFn: () => changesetsApi.get(scope.depId!),
    enabled: module?.id === "gateway" && Boolean(scope.depId),
    staleTime: 5_000,
  });
  const changeCount = changes.data?.changeCount ?? 0;

  const visibleGroups = (module?.groups ?? [])
    .map((group) => ({
      ...group,
      items: group.items.filter((item) =>
        itemVisible(item, (permission) => hasPermission(user, permission))),
    }))
    .filter((group) => group.items.length > 0);

  const scroll = useRef<HTMLDivElement>(null);
  // 道岔：活动标记跟着当前页面移动；可见分组变化时一并复测。
  const blade = useSlidingIndicator(scroll, 'a[aria-current="page"]', [
    pathname,
    visibleGroups.map((group) => group.items.length).join(","),
  ]);

  if (!module || module.groups.length === 0) {
    return null;
  }

  if (visibleGroups.reduce((count, group) => count + group.items.length, 0) <= 1) {
    return null;
  }

  return (
    <nav className="shell-subnav" aria-label={t(module.labelKey)}>
      <div className="shell-subnav-heading">{t(module.labelKey)}</div>
      <div className="shell-subnav-scroll" ref={scroll}>
        {visibleGroups.map((group, index) => (
          <div className="shell-subnav-group" key={group.labelKey ?? `group-${index}`}>
            {group.labelKey && <div className="shell-subnav-group-label">{t(group.labelKey)}</div>}
            <ul>
              {group.items.map((item) => {
                const selected = active ? itemMatches(item, pathname) && active.to === item.to : itemMatches(item, pathname);

                return (
                  <li key={item.to}>
                    <Link
                      to={item.to}
                      onClick={close}
                      aria-current={selected ? "page" : undefined}
                    >
                      {t(item.labelKey)}
                      {item.to === "/gateway/releases" && changeCount > 0 ? (
                        // key 绑定数量：待发布变更数变化时徽章弹一下。
                        <span
                          className="shell-subnav-badge m-pop-in"
                          key={changeCount}
                          aria-label={t("nav.pendingChanges", { count: changeCount })}
                        >
                          {changeCount}
                        </span>
                      ) : null}
                    </Link>
                  </li>
                );
              })}
            </ul>
          </div>
        ))}
        {blade ? <span className="shell-subnav-blade" aria-hidden="true" style={blade.box} /> : null}
      </div>
    </nav>
  );
}
