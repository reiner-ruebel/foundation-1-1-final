import { QRCodeSVG } from "qrcode.react";

type TwoFactorQrCodeProps = {
  value?: string | null;
  testId: string;
};

export function TwoFactorQrCode({ value, testId }: TwoFactorQrCodeProps) {
  if (!value) {
    return null;
  }

  return (
    <div
      className="inline-flex rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-control-border)] bg-white p-3"
      data-testid={testId}
    >
      <QRCodeSVG
        value={value}
        size={176}
        level="M"
        marginSize={2}
        role="img"
        aria-label="Authenticator setup QR code"
      />
    </div>
  );
}
