import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { ApiError, errorMessage, serversApi } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { languageForPath } from "@/shared/lib/codeMirrorLanguage";
import type { Extension } from "@codemirror/state";
import { FileEditorBody } from "./FileEditorBody";
import { encodeFileContent } from "./fileEditorModel";

type Props = {
  serverId: string;
  path: string;
  canWrite: boolean;
  onClose: () => void;
  onSaved: () => void;
};

/** 在线文本编辑：UTF-8 ≤2MB；保存以读取时的 SHA-256 作为乐观锁。 */
export function FileEditorDialog({ serverId, path, canWrite, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const content = useQuery({
    queryKey: ["server-file-content", serverId, path],
    queryFn: () => serversApi.files.readContent(serverId, path),
  });

  const [text, setText] = useState("");
  const [original, setOriginal] = useState("");
  const [language, setLanguage] = useState<Extension[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [confirmDiscard, setConfirmDiscard] = useState(false);

  const data = content.data;
  const dirty = text !== original;

  useEffect(() => {
    if (!data) {
      return;
    }

    setText(data.content ?? "");
    setOriginal(data.content ?? "");
    setError(null);
    setConflict(false);
    let active = true;
    void languageForPath(path).then((extensions) => {
      if (active) {
        setLanguage(extensions);
      }
    });

    return () => {
      active = false;
    };
  }, [data, path]);

  useEffect(() => {
    if (!dirty) {
      return;
    }

    const handler = (event: BeforeUnloadEvent) => {
      event.preventDefault();
      event.returnValue = "";
    };

    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, [dirty]);

  async function save(expectedSha256: string | null, targetPath: string): Promise<string | null> {
    if (!data) {
      return null;
    }

    setBusy(true);
    setError(null);
    setConflict(false);
    try {
      const result = await serversApi.files.saveContent(
        serverId,
        targetPath,
        encodeFileContent(text, data),
        expectedSha256,
      );
      notify("success", t("servers.editor.saved"));
      onSaved();
      onClose();
      void result;
      return null;
    } catch (err) {
      if (err instanceof ApiError && err.code === "file_conflict") {
        setConflict(true);
        return err.code;
      }

      setError(errorMessage(err));
      return err instanceof ApiError ? err.code : "error";
    } finally {
      setBusy(false);
    }
  }

  async function saveCopy() {
    if (!data) {
      return;
    }

    // 不覆盖已有副本：先尝试 .copy，冲突时追加时间戳。
    const code = await save(null, `${data.path}.copy`);
    if (code !== "file_exists") {
      return;
    }

    const stamp = new Date().toISOString().replace(/[-:T]/g, "").slice(0, 14);
    await save(null, `${data.path}.copy-${stamp}`);
  }

  async function reload() {
    setConflict(false);
    setError(null);
    await content.refetch();
  }

  const readOnlyReason = !data
    ? null
    : data.truncated
      ? t("servers.editor.tooLarge")
      : data.readOnly
        ? data.encoding === "non-utf8"
          ? t("servers.editor.nonUtf8")
          : t("servers.editor.binary")
        : null;

  const readOnly = !canWrite || !data?.sha256 || Boolean(readOnlyReason);

  function requestClose() {
    if (dirty && !busy) {
      setConfirmDiscard(true);
      return;
    }

    onClose();
  }

  return (
    <Modal
      title={t("servers.editor.title")}
      description={path}
      xl
      tall
      onClose={busy ? () => undefined : requestClose}
      footer={
        <>
          <Button variant="quiet" onClick={requestClose} disabled={busy}>{t("common.close")}</Button>
          {!readOnly ? (
            <Button
              variant="primary"
              busy={busy}
              disabled={!dirty || !data?.sha256}
              onClick={() => void save(data?.sha256 ?? null, data?.path ?? path)}
            >
              {t(busy ? "servers.editor.saving" : "servers.editor.save")}
            </Button>
          ) : null}
        </>
      }
    >
      <FileEditorBody
        loading={content.isLoading}
        loadFailed={content.isError || !data}
        loadError={content.error}
        onRetry={() => { void content.refetch(); }}
        data={data ?? null}
        readOnlyReason={readOnlyReason}
        canWrite={canWrite}
        conflict={conflict}
        error={error}
        text={text}
        onText={setText}
        language={language}
        readOnly={readOnly}
        onReload={() => void reload()}
        onSaveCopy={() => void saveCopy()}
        onCancelConflict={() => setConflict(false)}
      />

      {confirmDiscard ? (
        <ConfirmDialog
          title={t("servers.editor.discardTitle")}
          message={t("servers.editor.discardHint")}
          busy={false}
          onConfirm={() => {
            setConfirmDiscard(false);
            onClose();
          }}
          onClose={() => setConfirmDiscard(false)}
        />
      ) : null}
    </Modal>
  );
}
