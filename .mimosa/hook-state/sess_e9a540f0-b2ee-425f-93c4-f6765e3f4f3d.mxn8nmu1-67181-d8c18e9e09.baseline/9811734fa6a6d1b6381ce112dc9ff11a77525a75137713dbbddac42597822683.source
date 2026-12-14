import { useI18n } from "@/shared/i18n/I18nProvider";
import "./RecoveryCodes.css";

type Props = {
  codes: string[];
  hint?: string;
};

/** 恢复码一次性展示：只在生成响应中出现，离开后无法再次查看。 */
export function RecoveryCodesPanel({ codes, hint }: Props) {
  const { t } = useI18n();

  return (
    <div className="f-stack">
      <p className="f-notice" role="status">
        {hint ?? t("recoveryCodes.hint")}
      </p>
      <ol className="f-recovery-codes" aria-label={t("recoveryCodes.title")}>
        {codes.map((code) => (
          <li key={code}>
            <code>{code}</code>
          </li>
        ))}
      </ol>
    </div>
  );
}
