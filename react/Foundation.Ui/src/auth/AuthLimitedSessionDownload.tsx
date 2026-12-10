import { BookOpen, Download, X } from "lucide-react";
import { useCallback, useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import type { ApiDownloadResult } from "../api/apiClient";
import { Button } from "../components/Button";

export type AuthLimitedSessionDownloadProps = {
  label: string;
  title: string;
  description: string;
  fileName: string;
  fileMeta: string;
  onDownload: () => Promise<ApiDownloadResult>;
};

export function AuthLimitedSessionDownload({
  label,
  title,
  description,
  fileName,
  fileMeta,
  onDownload
}: AuthLimitedSessionDownloadProps) {
  const titleId = useId();
  const descriptionId = useId();
  const actionRef = useRef<HTMLButtonElement>(null);
  const closeRef = useRef<HTMLButtonElement>(null);
  const downloadRef = useRef<HTMLButtonElement>(null);
  const [isOpen, setIsOpen] = useState(false);
  const [isDownloading, setIsDownloading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [status, setStatus] = useState<string | null>(null);

  useEffect(() => {
    if (isOpen) {
      downloadRef.current?.focus();
    }
  }, [isOpen]);

  const close = useCallback(() => {
    if (isDownloading) return;
    setIsOpen(false);
    setError(null);
    setStatus(null);
    requestAnimationFrame(() => actionRef.current?.focus());
  }, [isDownloading]);

  useEffect(() => {
    if (!isOpen) return;
    const handleEscape = (event: globalThis.KeyboardEvent) => {
      if (event.key !== "Escape") return;
      event.preventDefault();
      close();
    };
    document.addEventListener("keydown", handleEscape);
    return () => document.removeEventListener("keydown", handleEscape);
  }, [close, isOpen]);

  const handleDialogKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key !== "Tab") return;
    const first = closeRef.current;
    const last = downloadRef.current;
    if (!first || !last) return;

    if (isDownloading) {
      event.preventDefault();
      first.focus();
      return;
    }

    if (event.shiftKey && document.activeElement === first) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && document.activeElement === last) {
      event.preventDefault();
      first.focus();
    }
  };

  const download = async () => {
    if (isDownloading) return;
    setError(null);
    setStatus(null);
    closeRef.current?.focus();
    setIsDownloading(true);
    try {
      const result = await onDownload();
      const href = window.URL.createObjectURL(result.blob);
      const anchor = document.createElement("a");
      try {
        anchor.href = href;
        anchor.download = result.fileName || fileName;
        anchor.hidden = true;
        document.body.append(anchor);
        anchor.click();
      } finally {
        anchor.remove();
        window.URL.revokeObjectURL(href);
      }
      setStatus("Download started.");
    } catch {
      setError("The User Guide could not be downloaded. Check that this verification session is still active and try again.");
    } finally {
      setIsDownloading(false);
    }
  };

  return (
    <>
      <div className="mt-4 border-t border-[var(--foundation-color-neutral-border)] pt-4">
        <button
          className="inline-flex items-center gap-2 text-sm font-medium text-[var(--foundation-color-primary)] hover:text-[var(--foundation-color-primary-hover)]"
          data-testid="foundation-auth-limited-download-open"
          onClick={() => setIsOpen(true)}
          ref={actionRef}
          type="button"
        >
          <BookOpen className="h-4 w-4" aria-hidden="true" />
          {label}
        </button>
      </div>

      {isOpen ? (
        <div className="fixed inset-0 z-[60] flex items-center justify-center bg-[var(--foundation-color-overlay)] p-4">
          <section
            aria-describedby={descriptionId}
            aria-labelledby={titleId}
            aria-modal="true"
            className="w-full max-w-lg rounded-[var(--foundation-radius-panel)] bg-[var(--foundation-color-surface)] p-6 shadow-xl"
            data-testid="foundation-auth-limited-download-dialog"
            onKeyDown={handleDialogKeyDown}
            role="dialog"
          >
            <div className="flex items-start justify-between gap-4">
              <div>
                <p className="text-xs font-semibold uppercase tracking-wide text-[var(--foundation-color-text-muted)]">
                  User Guide
                </p>
                <h2 className="mt-1 text-lg font-semibold text-[var(--foundation-color-text)]" id={titleId}>
                  {title}
                </h2>
              </div>
              <button
                aria-label="Close User Guide dialog"
                aria-disabled={isDownloading}
                className="rounded p-1 text-[var(--foundation-color-text-muted)] hover:bg-[var(--foundation-color-neutral-soft)]"
                data-testid="foundation-auth-limited-download-close"
                onClick={close}
                ref={closeRef}
                type="button"
              >
                <X className="h-5 w-5" aria-hidden="true" />
              </button>
            </div>
            <p className="mt-3 text-sm text-[var(--foundation-color-text-subtle)]" id={descriptionId}>
              {description}
            </p>
            <div className="mt-5 rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-neutral-border)] p-4">
              <p className="break-words text-sm font-semibold text-[var(--foundation-color-text)]">{fileName}</p>
              <p className="mt-1 text-xs text-[var(--foundation-color-text-muted)]">{fileMeta}</p>
            </div>
            {error ? <p className="mt-4 text-sm text-[var(--foundation-color-error)]" role="alert">{error}</p> : null}
            {status ? <p className="mt-4 text-sm text-[var(--foundation-color-success)]" role="status">{status}</p> : null}
            <div className="mt-6 flex justify-end">
              <Button
                buttonRef={downloadRef}
                data-testid="foundation-auth-limited-download-confirm"
                disabled={isDownloading}
                icon={<Download className="h-4 w-4" aria-hidden="true" />}
                isLoading={isDownloading}
                onClick={download}
                type="button"
              >
                Download
              </Button>
            </div>
          </section>
        </div>
      ) : null}
    </>
  );
}
