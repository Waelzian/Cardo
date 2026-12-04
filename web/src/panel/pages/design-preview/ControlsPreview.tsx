import { useState } from "react";
import { WorkspaceFields, WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, FormSkeleton, StatusBadge, SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { Checkbox, FormField, Input, Radio, Switch, Textarea } from "@/shared/components/ui/FormControls";
import type { PreviewCopy } from "./copy";

export function ControlsPreview({ copy }: { copy: PreviewCopy }) {
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [confirmed, setConfirmed] = useState(false);
  function open() {
    setConfirmed(false);
    setConfirmOpen(true);
  }

  return (
    <div className="preview-workspace">
      <WorkspaceHeading title={copy.controlsView} description={copy.stateDescription} />
      <WorkspaceSection title={copy.buttons}>
        <div className="preview-control-row">
          <Button variant="primary" onClick={open}>{copy.openConfirmation}</Button>
          <Button variant="danger" onClick={open}>{copy.danger}</Button>
          <Button variant="secondary" disabled>{copy.disabled}</Button>
          <Button busy>{copy.busy}</Button>
        </div>
        {confirmed && <p role="status">{copy.doneDescription}</p>}
      </WorkspaceSection>
      <WorkspaceSection title={copy.form}>
        <WorkspaceFields>
          <FormField id="preview-readonly" label={copy.readOnly}><Input readOnly value="/orders/*" /></FormField>
          <FormField id="preview-invalid" label={copy.path} error={copy.routeError} required>
            <Input defaultValue="orders/*" />
          </FormField>
          <FormField id="preview-note" label={copy.note}><Textarea rows={2} /></FormField>
          <FormField id="preview-switch" label={copy.notifications}><Switch defaultChecked /></FormField>
          <FormField id="preview-check" label={copy.enable}><Checkbox defaultChecked /></FormField>
          <fieldset className="preview-fieldset">
            <legend>{copy.method}</legend>
            <FormField id="preview-optional" label={copy.optional}><Radio name="preview-mode" defaultChecked /></FormField>
            <FormField id="preview-required" label={copy.required}><Radio name="preview-mode" /></FormField>
          </fieldset>
        </WorkspaceFields>
      </WorkspaceSection>
      <WorkspaceSection title={copy.feedback}>
        <div className="preview-control-row">
          <StatusBadge tone="success">{copy.success}</StatusBadge>
          <StatusBadge tone="warning">{copy.warning}</StatusBadge>
          <StatusBadge tone="danger">{copy.danger}</StatusBadge>
          <StatusBadge tone="info">{copy.info}</StatusBadge>
        </div>
        <div className="preview-control-feedback">
          <EmptyState title={copy.empty} description={copy.emptyDescription} />
        </div>
      </WorkspaceSection>
      <WorkspaceSection title={copy.skeletons}>
        <div className="preview-skeleton-grid">
          <div>
            <p className="preview-skeleton-label">{copy.summaryLoading}</p>
            <SummarySkeleton label={copy.summaryLoading} cells={3} />
          </div>
          <div>
            <p className="preview-skeleton-label">{copy.formLoading}</p>
            <FormSkeleton label={copy.formLoading} fields={2} columns={1} />
          </div>
        </div>
        <p className="preview-skeleton-label">{copy.tableLoading}</p>
        <TableSkeleton label={copy.tableLoading} columns={4} rows={3} />
      </WorkspaceSection>
      {confirmOpen && <ConfirmDialog title={copy.confirmation} message={copy.confirmExplanation} confirmLabel={copy.confirm}
        onClose={() => setConfirmOpen(false)} onConfirm={() => { setConfirmOpen(false); setConfirmed(true); }} />}
    </div>
  );
}
