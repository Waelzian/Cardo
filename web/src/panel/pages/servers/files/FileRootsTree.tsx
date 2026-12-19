import type { CSSProperties } from "react";
import { useQuery } from "@tanstack/react-query";
import { ChevronDown, ChevronRight, Folder, FolderOpen } from "lucide-react";
import { useState } from "react";
import { serversApi } from "@/panel/api";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { normalizePath } from "./pathUtils";

function DirectoryNode({
  serverId,
  path,
  label,
  depth,
  activePath,
  onNavigate,
  defaultOpen,
}: {
  serverId: string;
  path: string;
  label: string;
  depth: number;
  activePath: string;
  onNavigate: (path: string) => void;
  defaultOpen: boolean;
}) {
  const { t } = useI18n();
  const [expanded, setExpanded] = useState(defaultOpen);
  const active = normalizePath(activePath) === normalizePath(path);
  const children = useQuery({
    queryKey: ["server-files-tree", serverId, path],
    queryFn: () => serversApi.files.list(serverId, path),
    enabled: expanded,
    staleTime: 10_000,
  });
  const directories = (children.data?.entries ?? [])
    .filter((entry) => entry.isDirectory)
    .sort((left, right) => left.name.localeCompare(right.name));

  return (
    <li>
      <div className="files-tree__row" data-active={active ? "true" : undefined} style={{ "--depth": depth } as CSSProperties}>
        <button
          type="button"
          className="files-tree__toggle"
          aria-expanded={expanded}
          aria-label={expanded ? t("servers.files.treeCollapse") : t("servers.files.treeExpand")}
          onClick={() => setExpanded((value) => !value)}
        >
          {expanded ? <ChevronDown size={13} aria-hidden="true" /> : <ChevronRight size={13} aria-hidden="true" />}
        </button>
        <button type="button" className="files-tree__label" title={path} onClick={() => onNavigate(path)}>
          {expanded ? <FolderOpen size={14} aria-hidden="true" /> : <Folder size={14} aria-hidden="true" />}
          <span>{label}</span>
        </button>
      </div>
      {expanded ? (
        <ul className="files-tree__children">
          {children.isLoading ? (
            <li className="files-tree__hint">{t("common.loading")}</li>
          ) : children.isError ? (
            <li className="files-tree__hint files-tree__hint--error">{t("servers.files.treeLoadFailed")}</li>
          ) : directories.length === 0 ? (
            <li className="files-tree__hint">{t("servers.files.treeEmpty")}</li>
          ) : directories.map((entry) => (
            <DirectoryNode
              key={entry.path}
              serverId={serverId}
              path={entry.path}
              label={entry.name}
              depth={depth + 1}
              activePath={activePath}
              onNavigate={onNavigate}
              defaultOpen={false}
            />
          ))}
        </ul>
      ) : null}
    </li>
  );
}

export function FileRootsTree({
  serverId,
  roots,
  activePath,
  onNavigate,
}: {
  serverId: string;
  roots: string[];
  activePath: string;
  onNavigate: (path: string) => void;
}) {
  const { t } = useI18n();

  return (
    <nav className="files-tree" aria-label={t("servers.files.roots")}>
      <div className="files-sidebar__heading">
        <strong>{t("servers.files.roots")}</strong>
        <small>{t("servers.files.rootsHint")}</small>
      </div>
      {roots.length === 0 ? (
        <p className="f-field__hint">{t("servers.files.rootsEmpty")}</p>
      ) : (
        <ul className="files-tree__list">
          {roots.map((root) => (
            <DirectoryNode
              key={root}
              serverId={serverId}
              path={root}
              label={root === "/" ? t("servers.files.root") : root}
              depth={0}
              activePath={activePath}
              onNavigate={onNavigate}
              defaultOpen={roots.length === 1}
            />
          ))}
        </ul>
      )}
    </nav>
  );
}
