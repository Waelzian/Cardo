import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { appsApi, errorMessage } from "@/panel/api";
import type { AppPackageDetail } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 把部署当前版本的 manifest 另存为商店包；自由部署由此转正。 */
export function SaveAsPackageDialog({ deploymentId, defaultName, onClose }: {
  deploymentId: string;
  defaultName: string;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(defaultName);
  const [slug, setSlug] = useState("");
  const [version, setVersion] = useState("");
  const [result, setResult] = useState<AppPackageDetail | null>(null);

  const mutation = useMutation({
    mutationFn: () => appsApi.deployments.saveAsPackage(deploymentId, {
      slug: slug.trim() || null,
      name: name.trim() || null,
      version: version.trim() || null,
      description: null,
      releaseNotes: t("savePackage.releaseNotes"),
    }),
    onSuccess: (value) => {
      setResult(value);
      notify("success", t("savePackage.done"));
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  return (
    <Modal
      title={t("savePackage.title")}
      description={t("savePackage.subtitle")}
      onClose={onClose}
      footer={result ? (
        <Button variant="primary" onClick={onClose}>{t("common.close")}</Button>
      ) : (
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={mutation.isPending} onClick={() => mutation.mutate()}>
            {t("savePackage.submit")}
          </Button>
        </>
      )}
    >
      {result ? (
        <p className="f-notice" role="status">
          {t("savePackage.created", { slug: result.summary.slug, version: result.summary.currentVersion ?? "" })}
        </p>
      ) : (
        <div className="f-stack">
          <FormField id="save-package-name" label={t("savePackage.name")}>
            <Input value={name} onChange={(event) => setName(event.target.value)} />
          </FormField>
          <FormField id="save-package-slug" label={t("savePackage.slug")} hint={t("savePackage.slugHint")}>
            <Input value={slug} placeholder="my-app" onChange={(event) => setSlug(event.target.value)} />
          </FormField>
          <FormField id="save-package-version" label={t("savePackage.version")} hint={t("savePackage.versionHint")}>
            <Input value={version} placeholder="1.0.0" onChange={(event) => setVersion(event.target.value)} />
          </FormField>
        </div>
      )}
    </Modal>
  );
}
