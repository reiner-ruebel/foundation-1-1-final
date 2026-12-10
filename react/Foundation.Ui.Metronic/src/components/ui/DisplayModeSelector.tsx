import type { ReactNode } from "react";
import { cn } from "../../lib/cn";
import { MetronicButton } from "./Button";
import { MetronicTooltip, MetronicTooltipContent, MetronicTooltipTrigger } from "./Tooltip";

export type MetronicDisplayModeOption = {
  icon?: ReactNode;
  label: string;
  value: string;
};

export type MetronicDisplayModeSelectorProps = {
  "aria-label": string;
  className?: string;
  disabled?: boolean;
  onValueChange: (value: string) => void;
  options: MetronicDisplayModeOption[];
  showLabels?: boolean;
  value: string;
};

export function MetronicDisplayModeSelector({
  "aria-label": ariaLabel,
  className,
  disabled = false,
  onValueChange,
  options,
  showLabels = true,
  value
}: MetronicDisplayModeSelectorProps) {
  return (
    <div
      aria-label={ariaLabel}
      className={cn("inline-flex items-center gap-1 rounded-lg border border-border bg-muted/45 p-1", className)}
      role="radiogroup"
    >
      {options.map((option) => {
        const selected = option.value === value;

        const button = (
          <MetronicButton
            aria-label={showLabels ? undefined : option.label}
            aria-checked={selected}
            className={cn("h-8", showLabels ? "px-2.5" : "w-8 px-0", selected && "bg-background text-foreground shadow-xs hover:bg-background")}
            disabled={disabled}
            key={option.value}
            onClick={() => onValueChange(option.value)}
            role="radio"
            size="sm"
            type="button"
            variant={selected ? "secondary" : "ghost"}
          >
            {option.icon}
            {showLabels ? option.label : null}
          </MetronicButton>
        );

        return showLabels ? button : (
          <MetronicTooltip key={option.value}>
            <MetronicTooltipTrigger asChild>{button}</MetronicTooltipTrigger>
            <MetronicTooltipContent>{option.label}</MetronicTooltipContent>
          </MetronicTooltip>
        );
      })}
    </div>
  );
}
