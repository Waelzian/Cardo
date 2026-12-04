import { useRef, useState, type ReactNode } from "react";
import { ArrowRight } from "lucide-react";
import { BrandLogo } from "@/shared/components/brand/BrandLogo";
import { FocusTask } from "@/shared/components/focus/FocusTask";
import { LanguageToggle } from "@/shared/components/LanguageToggle";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Radio } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { PreviewCopy } from "./copy";

type Task = "login" | "choose" | "consent" | "done";

export function PortalPreview({ copy }: { copy: PreviewCopy }) {
  const [task, setTask] = useState<Task>("choose");
  const { lang } = useI18n();
  const main = useRef<HTMLElement>(null);

  function go(next: Task) {
    setTask(next);
    main.current?.focus();
  }

  function next(label: string, target: Task) {
    return <Button variant="primary" onClick={() => go(target)}>{label}<ArrowRight size={18} aria-hidden="true" /></Button>;
  }

  function back(label: string, target: Task) {
    return <Button variant="quiet" onClick={() => go(target)}>{label}</Button>;
  }

  const taskContents: Record<Task, { title: string; description: string; content?: ReactNode; actions: ReactNode }> = {
    login: {
      title: copy.login, description: copy.portalIntro,
      content: <>
        <FormField id="preview-user" label={copy.username}><Input value="demo.employee" readOnly /></FormField>
        <FormField id="preview-password" label={copy.password} hint={copy.notRealPassword}>
          <Input type="password" value="preview-only" readOnly />
        </FormField>
      </>,
      actions: next(copy.choose, "choose"),
    },
    choose: {
      title: copy.choose, description: copy.portalIntro,
      content: (
        <div className="preview-account">
          <Radio name="preview-account" defaultChecked aria-label={copy.organization} />
          <span className="preview-account-mark" aria-hidden="true">DE</span>
          <span className="preview-account-record"><strong>demo.employee</strong><span>{copy.organization}</span></span>
        </div>
      ),
      actions: <>{next(copy.useAccount, "consent")}{back(copy.otherAccount, "login")}</>,
    },
    consent: {
      title: copy.consent, description: copy.consentDescription,
      content: <dl className="preview-permission"><dt>{copy.profile}</dt><dd>{copy.profileDescription}</dd></dl>,
      actions: <>{next(copy.allow, "done")}{back(copy.decline, "choose")}</>,
    },
    done: { title: copy.done, description: copy.doneDescription, actions: back(copy.choose, "choose") },
  };
  const active = taskContents[task];

  return (
    <div className="preview-portal">
      <header className="preview-portal-top"><BrandLogo lang={lang} height={26} /><LanguageToggle /></header>
      <main ref={main} tabIndex={-1} className="preview-portal-main">
        <FocusTask title={active.title} description={active.description} actions={active.actions}>{active.content}</FocusTask>
      </main>
    </div>
  );
}
