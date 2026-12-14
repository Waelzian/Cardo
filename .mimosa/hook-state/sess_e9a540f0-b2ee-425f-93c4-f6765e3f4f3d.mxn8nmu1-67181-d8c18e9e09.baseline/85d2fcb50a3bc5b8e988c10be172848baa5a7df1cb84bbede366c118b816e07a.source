import { useEffect, useState } from "react";
import QRCode from "qrcode";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { CopyButton } from "./CopyButton";

type Props = {
  secret: string;
  otpAuthUri: string;
};

export function OtpSetup({ secret, otpAuthUri }: Props) {
  const { t } = useI18n();
  const [image, setImage] = useState<string | null>(null);

  useEffect(() => {
    let active = true;

    QRCode.toDataURL(otpAuthUri, {
      margin: 0,
      width: 304,
      color: { dark: "#0f141c", light: "#ffffff" },
    })
      .then((url) => {
        if (active) {
          setImage(url);
        }
      })
      .catch(() => {
        if (active) {
          setImage(null);
        }
      });

    return () => {
      active = false;
    };
  }, [otpAuthUri]);

  return (
    <div className="qr-panel">
      {image ? <img src={image} alt="" width={152} height={152} /> : null}
      <div className="qr-meta">
        <div>
          <span>{t("auth.secret")}</span>
          <p className="qr-secret">{secret}</p>
        </div>
        <div className="f-dialog-actions">
          <CopyButton value={secret} />
          <a className="link-button" href={otpAuthUri}>
            {t("auth.openInApp")}
          </a>
        </div>
      </div>
    </div>
  );
}
