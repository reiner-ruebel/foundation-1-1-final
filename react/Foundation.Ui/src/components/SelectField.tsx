import { Check, ChevronDown } from "lucide-react";
import { useEffect, useId, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent } from "react";
import { cn } from "../utilities/cn";
import { foundationScrollbarClassName } from "./ScrollArea";

export type SelectFieldOption = {
  value: string;
  label: string;
  disabled?: boolean;
};

export type SelectFieldProps = {
  label: string;
  value: string;
  options: SelectFieldOption[];
  onValueChange: (value: string, option: SelectFieldOption | null) => void;
  placeholder?: string;
  required?: boolean;
  disabled?: boolean;
  error?: string;
  hint?: string;
  floatingLabel?: boolean;
  id?: string;
  name?: string;
  variant?: "default" | "workbench";
  density?: "default" | "compact" | "table";
  className?: string;
};

const openTriggerStyle: CSSProperties = {
  borderColor: "var(--foundation-color-focus-border)",
  boxShadow: "0 0 0 1px var(--foundation-color-focus-ring), 0 1px 1px rgba(15, 23, 42, 0.03)"
};

const listboxStyle: CSSProperties = {
  borderColor: "var(--foundation-color-border-strong)"
};

const selectedOptionStyle: CSSProperties = {
  backgroundColor: "var(--foundation-color-info-soft)",
  color: "var(--foundation-color-info-text)",
  fontWeight: 500
};

const selectedCheckStyle: CSSProperties = {
  color: "var(--foundation-color-info)"
};

export function SelectField({
  label,
  value,
  options,
  onValueChange,
  placeholder = "Please select",
  required,
  disabled,
  error,
  hint,
  floatingLabel = false,
  id,
  name,
  variant = "default",
  density = "default",
  className
}: SelectFieldProps) {
  const generatedId = useId();
  const selectId = id ?? `select-field-${generatedId}`;
  const labelId = `${selectId}-label`;
  const valueId = `${selectId}-value`;
  const listboxId = `${selectId}-listbox`;
  const errorId = `${selectId}-error`;
  const hintId = `${selectId}-hint`;
  const describedBy = [error ? errorId : null, hint && !error ? hintId : null].filter(Boolean).join(" ") || undefined;
  const isWorkbench = variant === "workbench";
  const isCompact = density === "compact";
  const isTable = density === "table";
  const hasEmbeddedLabel = isWorkbench && floatingLabel;
  const labelClassName = cn(
    "font-medium text-[var(--foundation-color-text-muted)]",
    isCompact || isTable ? "text-xs" : "text-sm",
    isWorkbench && "text-[11px] font-semibold uppercase tracking-[0.12em] text-[var(--foundation-color-text-subtle)]",
    hasEmbeddedLabel && "text-[9px] leading-3 tracking-[0.12em]"
  );
  const selectedOption = useMemo(() => options.find((option) => option.value === value) ?? null, [options, value]);
  const selectedIndex = selectedOption ? options.findIndex((option) => option.value === selectedOption.value) : -1;
  const [isOpen, setIsOpen] = useState(false);
  const [activeIndex, setActiveIndex] = useState(() => getInitialActiveIndex(options, selectedIndex));
  const rootRef = useRef<HTMLDivElement | null>(null);
  const triggerRef = useRef<HTMLButtonElement | null>(null);
  const optionRefs = useRef<Array<HTMLButtonElement | null>>([]);

  useEffect(() => {
    setActiveIndex(getInitialActiveIndex(options, selectedIndex));
  }, [options, selectedIndex]);

  useEffect(() => {
    if (!isOpen) {
      return;
    }

    function handlePointerDown(event: PointerEvent) {
      if (!rootRef.current?.contains(event.target as Node)) {
        setIsOpen(false);
      }
    }

    document.addEventListener("pointerdown", handlePointerDown);
    return () => document.removeEventListener("pointerdown", handlePointerDown);
  }, [isOpen]);

  useEffect(() => {
    if (isOpen && activeIndex >= 0) {
      optionRefs.current[activeIndex]?.scrollIntoView({ block: "nearest" });
    }
  }, [activeIndex, isOpen]);

  function openSelect(nextIndex = getInitialActiveIndex(options, selectedIndex)) {
    if (disabled) {
      return;
    }

    setActiveIndex(nextIndex);
    setIsOpen(true);
  }

  function closeSelect({ restoreFocus = false } = {}) {
    setIsOpen(false);
    if (restoreFocus) {
      window.requestAnimationFrame(() => triggerRef.current?.focus());
    }
  }

  function selectOption(option: SelectFieldOption | null) {
    if (!option || option.disabled) {
      return;
    }

    onValueChange(option.value, option);
    closeSelect({ restoreFocus: true });
  }

  function handleTriggerKeyDown(event: KeyboardEvent<HTMLButtonElement>) {
    if (disabled) {
      return;
    }

    if (!isOpen && (event.key === "Enter" || event.key === " " || event.key === "ArrowDown" || event.key === "ArrowUp")) {
      event.preventDefault();
      openSelect(event.key === "ArrowUp" ? getPreviousEnabledIndex(options, options.length) : getInitialActiveIndex(options, selectedIndex));
      return;
    }

    if (!isOpen) {
      return;
    }

    if (event.key === "ArrowDown") {
      event.preventDefault();
      setActiveIndex((current) => getNextEnabledIndex(options, current));
    } else if (event.key === "ArrowUp") {
      event.preventDefault();
      setActiveIndex((current) => getPreviousEnabledIndex(options, current));
    } else if (event.key === "Home") {
      event.preventDefault();
      setActiveIndex(getNextEnabledIndex(options, -1));
    } else if (event.key === "End") {
      event.preventDefault();
      setActiveIndex(getPreviousEnabledIndex(options, options.length));
    } else if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      selectOption(options[activeIndex] ?? null);
    } else if (event.key === "Escape") {
      event.preventDefault();
      closeSelect();
    }
  }

  return (
    <div ref={rootRef} className={cn("relative grid", hasEmbeddedLabel ? "gap-0" : isCompact || isTable ? "gap-1" : "gap-1.5", className)}>
      {!hasEmbeddedLabel ? (
        <label id={labelId} htmlFor={selectId} className={labelClassName}>
          {label}
          {required ? <span className="ml-0.5 text-[var(--foundation-color-error)]" aria-hidden="true">*</span> : null}
        </label>
      ) : null}
      {name ? <input type="hidden" name={name} value={value} /> : null}
      <button
        ref={triggerRef}
        id={selectId}
        type="button"
        role="button"
        aria-haspopup="listbox"
        aria-expanded={isOpen}
        aria-controls={listboxId}
        aria-labelledby={`${labelId} ${valueId}`}
        aria-describedby={describedBy}
        aria-required={required || undefined}
        aria-invalid={error ? true : undefined}
        disabled={disabled}
        className={cn(
          "flex w-full items-center justify-between rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] text-left text-sm text-[var(--foundation-color-text)] shadow-[0_1px_1px_rgba(15,23,42,0.03)] outline-none transition-[border-color,box-shadow,background-color] duration-150 hover:border-[var(--foundation-color-border-strong)] focus:border-[var(--foundation-color-focus-border)] focus:ring-1 focus:ring-[var(--foundation-color-focus-ring)] disabled:cursor-not-allowed disabled:bg-[var(--foundation-color-surface-muted)] disabled:text-[var(--foundation-color-text-subtle)] disabled:hover:border-[var(--foundation-color-control-border)]",
          isTable ? "h-8 px-2" : hasEmbeddedLabel ? "h-11 px-3 py-1" : isCompact ? "h-9 px-2.5" : "h-10 px-3",
          error && "border-[var(--foundation-color-error)] focus:border-[var(--foundation-color-error)] focus:ring-[var(--foundation-color-error-soft)]"
        )}
        style={isOpen && !error ? openTriggerStyle : undefined}
        onClick={() => (isOpen ? closeSelect() : openSelect())}
        onKeyDown={handleTriggerKeyDown}
      >
        <span className={cn("grid min-w-0 flex-1", hasEmbeddedLabel && "gap-0.5")}>
          {hasEmbeddedLabel ? (
            <span id={labelId} className={labelClassName}>
              {label}
              {required ? <span className="ml-0.5 text-[var(--foundation-color-error)]" aria-hidden="true">*</span> : null}
            </span>
          ) : null}
          <span id={valueId} className={cn("min-w-0 truncate text-sm leading-5", selectedOption ? "" : "text-[var(--foundation-color-text-subtle)]")}>
            {selectedOption?.label ?? placeholder}
          </span>
        </span>
        <ChevronDown
          className={cn("ml-2 h-4 w-4 shrink-0 text-[var(--foundation-color-text-muted)] transition", isOpen && "rotate-180")}
          aria-hidden="true"
        />
      </button>

      {isOpen ? (
        <div
          id={listboxId}
          role="listbox"
          aria-labelledby={labelId}
          aria-activedescendant={activeIndex >= 0 ? `${selectId}-option-${activeIndex}` : undefined}
          className={cn(
            "absolute left-0 right-0 top-full z-50 mt-1.5 max-h-[250px] origin-top overflow-auto rounded-[var(--foundation-radius-control)] border bg-[var(--foundation-color-surface)] p-1 shadow-[0_18px_38px_rgba(15,23,42,0.12),0_4px_10px_rgba(15,23,42,0.06)] transition-[opacity,transform] duration-150 ease-out",
            foundationScrollbarClassName
          )}
          style={listboxStyle}
        >
          {options.map((option, index) => {
            const isSelected = option.value === selectedOption?.value;
            const isActive = index === activeIndex;
            return (
              <button
                key={option.value}
                ref={(node) => {
                  optionRefs.current[index] = node;
                }}
                id={`${selectId}-option-${index}`}
                type="button"
                role="option"
                aria-selected={isSelected}
                disabled={option.disabled}
                className={cn(
                  "flex w-full items-center justify-between gap-3 rounded-[0.3rem] bg-[var(--foundation-color-surface)] px-2.5 py-2 text-left text-sm transition-colors duration-100",
                  isSelected ? "" : "text-[var(--foundation-color-text)]",
                  isActive && !isSelected && "bg-[var(--foundation-color-surface-muted)]",
                  !option.disabled && "hover:bg-[var(--foundation-color-surface-muted)]",
                  option.disabled && "cursor-not-allowed text-[var(--foundation-color-text-subtle)] opacity-70 hover:bg-transparent"
                )}
                style={isSelected ? selectedOptionStyle : undefined}
                onMouseEnter={() => {
                  if (!option.disabled) {
                    setActiveIndex(index);
                  }
                }}
                onClick={() => selectOption(option)}
              >
                <span className="min-w-0 truncate">{option.label}</span>
                {isSelected ? <Check className="h-4 w-4 shrink-0" style={selectedCheckStyle} aria-hidden="true" /> : null}
              </button>
            );
          })}
        </div>
      ) : null}

      {error ? <span id={errorId} className="text-sm text-[var(--foundation-color-error)]">{error}</span> : null}
      {hint && !error ? <span id={hintId} className="text-sm text-[var(--foundation-color-text-subtle)]">{hint}</span> : null}
    </div>
  );
}

function getInitialActiveIndex(options: SelectFieldOption[], selectedIndex: number) {
  if (selectedIndex >= 0 && !options[selectedIndex]?.disabled) {
    return selectedIndex;
  }

  return getNextEnabledIndex(options, -1);
}

function getNextEnabledIndex(options: SelectFieldOption[], currentIndex: number) {
  if (options.length === 0) {
    return -1;
  }

  for (let offset = 1; offset <= options.length; offset += 1) {
    const nextIndex = (currentIndex + offset) % options.length;
    if (!options[nextIndex]?.disabled) {
      return nextIndex;
    }
  }

  return -1;
}

function getPreviousEnabledIndex(options: SelectFieldOption[], currentIndex: number) {
  if (options.length === 0) {
    return -1;
  }

  for (let offset = 1; offset <= options.length; offset += 1) {
    const nextIndex = (currentIndex - offset + options.length) % options.length;
    if (!options[nextIndex]?.disabled) {
      return nextIndex;
    }
  }

  return -1;
}
