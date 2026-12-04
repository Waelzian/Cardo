import type { CertificateMaterial } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Textarea } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./CertificateForm.css";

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
        <div className="cert-existing f-span-2">
          <span className="f-field__label">{t("gateway.certificates.form.existingMaterials")}</span>
          <ul>
            {existing.map((material, index) => (
              <li key={`${material.keyFingerprint}-${index}`}>
                <span>{t("gateway.certificates.form.keyFingerprint")}</span>
                <b>{material.keyFingerprint || "—"}</b>
              </li>
            ))}
          </ul>
          <span className="f-field__hint">{t("gateway.certificates.form.keepMaterialHint")}</span>
        </div>
      ) : null}

      {pairs.map((pair, index) => (
        <div className="cert-pair" key={index}>
          <div className="cert-pair-head">
            <span className="f-field__label">
              {t("gateway.certificates.form.pair")} {index + 1}
            </span>
            {pairs.length > 1 ? (
              <Button
                size="small"
                variant="quiet"
                onClick={() => onChange(pairs.filter((_, position) => position !== index))}
              >
                {t("common.remove")}
              </Button>
            ) : null}
          </div>

          <FormField
            id={`gateway-cert-pem-${index}`}
            label={t("gateway.certificates.form.certPem")}
            hint={t("gateway.certificates.form.certPemHint")}
          >
            <Textarea
              className="f-control--code"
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
          </FormField>

          <FormField
            id={`gateway-cert-key-${index}`}
            label={t("gateway.certificates.form.keyPem")}
            hint={t("gateway.certificates.form.keyPemHint")}
          >
            <Textarea
              className="f-control--code"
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
          </FormField>
        </div>
      ))}

      {pairs.length < 4 ? (
        <div className="f-span-2">
          <Button size="small" variant="secondary" onClick={() => onChange([...pairs, emptyPair()])}>
            {t("gateway.certificates.form.addPair")}
          </Button>
        </div>
      ) : null}
    </>
  );
}
