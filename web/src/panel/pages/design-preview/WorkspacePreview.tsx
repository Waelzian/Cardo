import { useId, useState, type FormEvent, type ReactNode } from "react";
import { ArrowRight } from "lucide-react";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { WorkspaceFields, WorkspaceFooter, WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import type { PreviewCopy } from "./copy";

type View = "list" | "edit" | "review";
const livePath = "/orders/*";
const otherPaths = ["/stock/*", "/catalog/*", "/healthz", "/reports/*"];

export function WorkspacePreview({ copy }: { copy: PreviewCopy }) {
  const [view, setView] = useState<View>("edit");
  const [filter, setFilter] = useState("");
  const [name, setName] = useState("");
  const [path, setPath] = useState("/internal/orders/*");
  const [editedName, setEditedName] = useState(false);
  const [validation, setValidation] = useState(false);
  const instanceId = useId();
  const nameId = `${instanceId}-name`;
  const pathId = `${instanceId}-path`;
  const draftName = editedName ? name : copy.routeName;
  const nameError = validation && !draftName.trim() ? copy.nameError : undefined;
  const pathError = validation && !path.startsWith("/") ? copy.routeError : undefined;

  const viewLabels = { list: copy.list, edit: copy.edit, review: copy.review };
  function switchView(next: View, focus: boolean) {
    setView(next);
    if (focus) {
      requestAnimationFrame(() => {
        const target = next === "list"
          ? document.getElementById(`${instanceId}-record`) ?? document.getElementById(`${instanceId}-pane`)
          : document.getElementById(`${instanceId}-pane`);
        target?.focus({ preventScroll: true });
      });
    }
  }

  function review(event?: FormEvent) {
    event?.preventDefault();
    setValidation(true);
    if (!draftName.trim() || !path.startsWith("/")) {
      document.getElementById(!draftName.trim() ? nameId : pathId)?.focus();
      return;
    }
    switchView("review", true);
  }

  const pending = <StatusBadge tone="warning">{copy.pending}</StatusBadge>;
  return (
    <div className="preview-workspace">
      <div className="preview-views" role="group" aria-label={copy.routes}>
        {(["list", "edit", "review"] as const).map((key) => (
          <Button key={key} size="small" variant="quiet" aria-pressed={view === key}
            onClick={() => key === "review" && view === "edit" ? review() : switchView(key, false)}>
            {viewLabels[key]}
          </Button>
        ))}
      </div>
      <div id={`${instanceId}-pane`} tabIndex={-1}>
        {view === "list" ? (
          <RouteList copy={copy} filter={filter} setFilter={setFilter} routeName={draftName || copy.routeName}
            path={path} pending={pending} triggerId={`${instanceId}-record`} onEdit={() => switchView("edit", true)} />
        ) : view === "edit" ? (
          <form noValidate onSubmit={review}>
            <WorkspaceHeading title={draftName || copy.routeName} description={copy.draftHint} status={pending} />
            <WorkspaceSection title={copy.matching} description={copy.matchingDescription}>
              <WorkspaceFields>
                <FormField id={nameId} label={copy.name} required error={nameError}>
                  <Input value={draftName} onChange={(event) => { setName(event.target.value); setEditedName(true); }} />
                </FormField>
                <FormField id={pathId} label={copy.path} required error={pathError}
                  hint={<>{copy.current}：<code>{livePath}</code></>}>
                  <Input className="preview-path" value={path} onChange={(event) => setPath(event.target.value)} />
                </FormField>
              </WorkspaceFields>
            </WorkspaceSection>
            <WorkspaceSection title={copy.access} description={copy.accessDescription}>
              <WorkspaceFields>
                <FormField id={`${instanceId}-auth`} label={copy.authentication}>
                  <Select defaultValue="oidc"><option value="oidc">OIDC</option></Select>
                </FormField>
                <FormField id={`${instanceId}-upstream`} label={copy.target}>
                  <Select defaultValue="orders"><option value="orders">{copy.orders}</option></Select>
                </FormField>
              </WorkspaceFields>
            </WorkspaceSection>
            <WorkspaceFooter actions={<Button type="submit" variant="primary">{copy.review}<ArrowRight size={16} aria-hidden="true" /></Button>}>
              {copy.demoNote}
            </WorkspaceFooter>
          </form>
        ) : (
          <>
            <WorkspaceHeading title={copy.review} description={copy.reviewDescription} status={pending} />
            <WorkspaceSection title={draftName || copy.routeName}>
              <dl className="preview-diff">
                <div><dt>{copy.current}</dt><dd><code>{livePath}</code></dd></div>
                <div><dt>{copy.next}</dt><dd><code>{path}</code></dd></div>
              </dl>
              <p>{copy.noChange}：OIDC · {copy.orders}</p>
            </WorkspaceSection>
            <WorkspaceFooter actions={<>
              <Button variant="quiet" onClick={() => switchView("list", true)}>{copy.backToList}</Button>
              <Button variant="primary" onClick={() => switchView("edit", true)}>{copy.editAgain}</Button>
            </>}>{copy.demoNote}</WorkspaceFooter>
          </>
        )}
      </div>
    </div>
  );
}

type Row = { id: number; name: string; path: string; auth: string };

function RouteList({ copy, filter, setFilter, routeName, path, pending, triggerId, onEdit }: {
  copy: PreviewCopy;
  filter: string;
  setFilter: (value: string) => void;
  routeName: string;
  path: string;
  pending: ReactNode;
  triggerId: string;
  onEdit: () => void;
}) {
  const rows: Row[] = [
    { id: 0, name: routeName, path, auth: "OIDC" },
    ...copy.otherRoutes.split(",").map((name, index) => ({
      id: index + 1, name, path: otherPaths[index], auth: index === 0 ? "API Key" : index === 2 ? "—" : "OIDC",
    })),
  ];
  const query = filter.trim().toLowerCase();
  const filtered = rows.filter((row) => `${row.name} ${row.path}`.toLowerCase().includes(query));
  const columns: ResourceColumn<Row>[] = [
    { key: "name", label: copy.name, rowHeader: true, cell: (row) => row.id === 0
      ? <Button id={triggerId} size="small" variant="quiet" onClick={onEdit}>{row.name}</Button> : row.name },
    { key: "path", label: copy.path, cell: (row) => <code>{row.path}</code> },
    { key: "auth", label: copy.authentication, cell: (row) => row.auth },
    { key: "status", label: copy.status, cell: (row) => row.id === 0
      ? pending : <StatusBadge tone="success">{copy.published}</StatusBadge> },
  ];
  return (
    <>
      <WorkspaceHeading title={copy.routes} description={copy.rows} />
      <div className="preview-filter">
        <Input type="search" value={filter} aria-label={copy.filter} placeholder={copy.filter}
          onChange={(event) => setFilter(event.target.value)} />
      </div>
      {filtered.length > 0
        ? <ResourceTable caption={copy.routes} rows={filtered} columns={columns} rowKey={(row) => row.id} />
        : <EmptyState title={copy.noMatch} description={copy.noMatchHint}
          action={<Button variant="secondary" onClick={() => setFilter("")}>{copy.clearFilter}</Button>} />}
    </>
  );
}
