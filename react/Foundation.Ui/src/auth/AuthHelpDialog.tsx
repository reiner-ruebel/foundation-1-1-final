import { CircleHelp, X } from "lucide-react";
import { useCallback, useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import { Button } from "../components/Button";
import type { FoundationAuthHelpDialogConfig } from "../types/appManifest";

export type AuthHelpDialogProps = {
  config: FoundationAuthHelpDialogConfig;
  testIdPrefix: string;
  triggerVariant?: "link" | "info";
  showDivider?: boolean;
  onAction?: (actionId: string) => Promise<void> | void;
};

export function AuthHelpDialog({
  config,
  testIdPrefix,
  triggerVariant = "link",
  showDivider = true,
  onAction
}: AuthHelpDialogProps) {
  const titleId = useId();
  const introId = useId();
  const triggerRef = useRef<HTMLButtonElement>(null);
  const headerCloseRef = useRef<HTMLButtonElement>(null);
  const footerCloseRef = useRef<HTMLButtonElement>(null);
  const [isOpen, setIsOpen] = useState(false);
  const [activeActionId, setActiveActionId] = useState<string | null>(null);

  useEffect(() => {
    if (isOpen) {
      headerCloseRef.current?.focus();
    }
  }, [isOpen]);

  const close = useCallback(() => {
    setIsOpen(false);
    triggerRef.current?.focus();
  }, []);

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

    const first = headerCloseRef.current;
    const last = footerCloseRef.current;
    if (!first || !last) return;

    if (event.shiftKey && document.activeElement === first) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && document.activeElement === last) {
      event.preventDefault();
      first.focus();
    }
  };

  const runAction = async (actionId: string) => {
    if (!onAction || activeActionId) return;

    setActiveActionId(actionId);
    try {
      await onAction(actionId);
      setIsOpen(false);
    } finally {
      setActiveActionId(null);
    }
  };

  return (
    <>
      <div className={showDivider ? "mt-4 border-t border-[var(--foundation-color-neutral-border)] pt-4" : undefined}>
        {triggerVariant === "info" ? (
          <Button
            aria-haspopup="dialog"
            buttonRef={triggerRef}
            data-testid={`${testIdPrefix}-open`}
            icon={<CircleHelp className="h-4 w-4 shrink-0" aria-hidden="true" />}
            onClick={() => setIsOpen(true)}
            type="button"
            variant="info"
          >
            {config.triggerLabel}
          </Button>
        ) : (
          <button
            aria-haspopup="dialog"
            className="inline-flex items-center gap-2 text-left text-sm font-medium text-[var(--foundation-color-primary)] hover:text-[var(--foundation-color-primary-hover)]"
            data-testid={`${testIdPrefix}-open`}
            onClick={() => setIsOpen(true)}
            ref={triggerRef}
            type="button"
          >
            <CircleHelp className="h-4 w-4 shrink-0" aria-hidden="true" />
            {config.triggerLabel}
          </button>
        )}
      </div>

      {isOpen ? (
        <div className="fixed inset-0 z-[60] flex items-center justify-center bg-[var(--foundation-color-overlay)] p-4">
          <section
            aria-describedby={config.intro ? introId : undefined}
            aria-labelledby={titleId}
            aria-modal="true"
            className="max-h-[calc(100vh-2rem)] w-full max-w-lg overflow-y-auto rounded-[var(--foundation-radius-panel)] bg-[var(--foundation-color-surface)] p-6 shadow-xl"
            data-testid={`${testIdPrefix}-dialog`}
            onKeyDown={handleDialogKeyDown}
            role="dialog"
          >
            <div className="flex items-start justify-between gap-4">
              <div>
                <p className="text-xs font-semibold uppercase tracking-wide text-[var(--foundation-color-text-muted)]">
                  Help
                </p>
                <h2 className="mt-1 text-lg font-semibold text-[var(--foundation-color-text)]" id={titleId}>
                  {config.title}
                </h2>
              </div>
              <button
                aria-label={`Close ${config.title}`}
                className="rounded p-1 text-[var(--foundation-color-text-muted)] hover:bg-[var(--foundation-color-neutral-soft)]"
                data-testid={`${testIdPrefix}-close-icon`}
                onClick={close}
                ref={headerCloseRef}
                type="button"
              >
                <X className="h-5 w-5" aria-hidden="true" />
              </button>
            </div>

            {config.intro ? (
              <p className="mt-3 text-sm text-[var(--foundation-color-text-subtle)]" id={introId}>
                {config.intro}
              </p>
            ) : null}

            <div className="mt-5 grid gap-5">
              {config.sections.map((section, sectionIndex) => (
                <section className="grid gap-2" key={`${section.title ?? "section"}-${sectionIndex}`}>
                  {section.title ? (
                    <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">{section.title}</h3>
                  ) : null}
                  {section.paragraphs.map((paragraph, paragraphIndex) => (
                    <p
                      className="text-sm text-[var(--foundation-color-text-subtle)]"
                      key={`${sectionIndex}-${paragraphIndex}`}
                    >
                      {paragraph}
                    </p>
                  ))}
                  {section.action && onAction ? (
                    <div className="mt-1">
                      <Button
                        data-testid={`${testIdPrefix}-action-${section.action.id}`}
                        disabled={Boolean(activeActionId)}
                        isLoading={activeActionId === section.action.id}
                        onClick={() => void runAction(section.action!.id)}
                        type="button"
                        variant="info"
                      >
                        {section.action.label}
                      </Button>
                    </div>
                  ) : null}
                </section>
              ))}
            </div>

            <div className="mt-6 flex justify-end">
              <Button
                buttonRef={footerCloseRef}
                data-testid={`${testIdPrefix}-close`}
                onClick={close}
                type="button"
              >
                {config.closeLabel ?? "Close"}
              </Button>
            </div>
          </section>
        </div>
      ) : null}
    </>
  );
}
