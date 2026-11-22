import type { CertificateMaterial } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";

export type PendingPair = { cert: string; key: string };

export function emptyPair(): PendingPair {
  return { cert: "", key: "" };
}

export function pairsComplete(pairs: PendingPair[]): boolean {
  return pairs.every(
    (pair) =>
      (pair.cert.trim().length === 0 && pair.key.trim().length === 0)
      || (pair.cert.trim().length > 0 && pair.key.trim().length > 0),
  );
}

export function CertificateMaterialFields({
  pairs,
  onChange,
  existing,
}: {
  pairs: PendingPair[];
  onChange: (pairs: PendingPair[]) => void;
  existing: CertificateMaterial[];
}) {
  const { t } = useI18n();

  return (
    <>
      {existing.length > 0 ? (
        <div className="field-group span-2">
          <span className="field-label">{t("gateway.certificates.form.existingMaterials")}</span>
          <ul className="leaf-refs">
            {existing.map((material, index) => (
              <li key={`${material.keyFingerprint}-${index}`} className="ref ref--medium">
                <i aria-hidden="true" />
                <span>{t("gateway.certificates.form.keyFingerprint")}</span>
                <b className="tnum">{material.keyFingerprint || "—"}</b>
              </li>
            ))}
          </ul>
          <span className="hint">{t("gateway.certificates.form.keepMaterialHint")}</span>
        </div>
      ) : null}

      {pairs.map((pair, index) => (
        <div className="pair-block span-2" key={index}>
          <div className="pair-head">
            <span className="plugin-code">
              {t("gateway.certificates.form.pair")} {index + 1}
            </span>
            {pairs.length > 1 ? (
              <button
                type="button"
                className="btn btn-small btn-quiet"
                onClick={() => onChange(pairs.filter((_, position) => position !== index))}
              >
                {t("common.remove")}
              </button>
            ) : null}
          </div>

          <Field
            label={t("gateway.certificates.form.certPem")}
            htmlFor={`gateway-cert-pem-${index}`}
            hint={t("gateway.certificates.form.certPemHint")}
          >
            <div className="field field-area">
              <textarea
                id={`gateway-cert-pem-${index}`}
                rows={4}
                value={pair.cert}
                spellCheck={false}
                placeholder="-----BEGIN CERTIFICATE-----"
                onChange={(event) =>
                  onChange(
                    pairs.map((item, position) =>
                      position === index ? { ...item, cert: event.target.value } : item,
                    ),
                  )
                }
              />
            </div>
          </Field>

          <Field
            label={t("gateway.certificates.form.keyPem")}
            htmlFor={`gateway-cert-key-${index}`}
            hint={t("gateway.certificates.form.keyPemHint")}
          >
            <div className="field field-area">
              <textarea
                id={`gateway-cert-key-${index}`}
                rows={4}
                value={pair.key}
                spellCheck={false}
                placeholder="-----BEGIN PRIVATE KEY-----"
                onChange={(event) =>
                  onChange(
                    pairs.map((item, position) =>
                      position === index ? { ...item, key: event.target.value } : item,
                    ),
                  )
                }
              />
            </div>
          </Field>
        </div>
      ))}

      {pairs.length < 4 ? (
        <div className="span-2">
          <button
            type="button"
            className="btn btn-small"
            onClick={() => onChange([...pairs, emptyPair()])}
          >
            {t("gateway.certificates.form.addPair")}
          </button>
        </div>
      ) : null}
    </>
  );
}
