import type { ReactNode } from "react";
import { cn } from "../utilities/cn";
import { Button } from "./Button";

export type DisplayModeSelectorOption = {
  icon?: ReactNode;
  label: string;
  value: string;
};

type DisplayModeSelectorProps = {
  "aria-label": string;
  className?: string;
  disabled?: boolean;
  onValueChange: (value: string) => void;
  options: DisplayModeSelectorOption[];
  value: string;
};

export function DisplayModeSelector({
  "aria-label": ariaLabel,
  className,
  disabled = false,
  onValueChange,
  options,
  value
}: DisplayModeSelectorProps) {
  return (
    <div
      aria-label={ariaLabel}
      className={cn(
        "inline-flex items-center gap-1 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-1",
        className
      )}
      role="radiogroup"
    >
      {options.map((option) => {
        const selected = option.value === value;

        return (
          <Button
            aria-checked={selected}
            className={cn(
              "h-8 px-2.5",
              selected &&
                "border-[var(--foundation-color-border-strong)] bg-[var(--foundation-color-surface)] text-[var(--foundation-color-text)] shadow-[0_1px_2px_rgb(15_23_42_/_0.08)]"
            )}
            disabled={disabled}
            key={option.value}
            onClick={() => onValueChange(option.value)}
            role="radio"
            size="sm"
            type="button"
            variant={selected ? "secondary" : "ghost"}
          >
            {option.icon}
            {option.label}
          </Button>
        );
      })}
    </div>
  );
}
