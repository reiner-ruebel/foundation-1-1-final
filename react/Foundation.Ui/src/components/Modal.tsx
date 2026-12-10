import { X } from "lucide-react";
import type { ReactNode } from "react";
import { Button } from "./Button";

type ModalProps = {
  title: string;
  isOpen: boolean;
  onClose: () => void;
  children: ReactNode;
};

export function Modal({ title, isOpen, onClose, children }: ModalProps) {
  if (!isOpen) {
    return null;
  }

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-[var(--foundation-color-overlay)] p-4">
      <section
        className="flex w-full max-w-lg flex-col overflow-hidden rounded-[var(--foundation-radius-panel)] bg-[var(--foundation-color-surface)] shadow-xl"
        style={{ maxHeight: "calc(100vh - 2rem)" }}
      >
        <header className="flex items-center justify-between border-b border-[var(--foundation-color-border)] px-5 py-4">
          <h2 className="text-base font-semibold text-[var(--foundation-color-text)]">{title}</h2>
          <Button type="button" variant="ghost" size="sm" onClick={onClose} icon={<X className="h-4 w-4" />}>
            Close
          </Button>
        </header>
        <div className="min-h-0 overflow-y-auto p-5">{children}</div>
      </section>
    </div>
  );
}
