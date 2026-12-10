import { useId, useRef, type ChangeEvent, type ComponentPropsWithoutRef, type CSSProperties, type KeyboardEvent, type ReactNode } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { Search } from "lucide-react";
import { cn } from "../../lib/cn";

const inputVariants = cva(
  "flex w-full border border-input bg-background text-foreground shadow-xs transition-[color,box-shadow] placeholder:text-muted-foreground/80 focus-visible:outline-none focus-visible:ring-1 disabled:cursor-not-allowed disabled:opacity-60 read-only:cursor-not-allowed read-only:bg-muted/80",
  {
    variants: {
      variant: {
        lg: "h-10 rounded-md px-4 text-sm",
        md: "h-9 rounded-md px-3 text-sm",
        sm: "h-8 rounded-md px-2.5 text-xs"
      },
      focusVariant: {
        default: "focus-visible:border-[var(--foundation-color-focus-border,var(--ring))] focus-visible:ring-[var(--foundation-color-focus-ring,var(--ring))] aria-invalid:border-destructive/60 aria-invalid:ring-destructive/10",
        primary: "focus-visible:border-[var(--foundation-color-focus-border,var(--ring))] focus-visible:ring-[var(--foundation-color-focus-ring,var(--ring))] aria-invalid:border-destructive/60 aria-invalid:ring-destructive/10"
      }
    },
    defaultVariants: {
      focusVariant: "default",
      variant: "md"
    }
  }
);

const inputAddonVariants = cva(
  "flex shrink-0 items-center justify-center rounded-md border border-input bg-muted text-secondary-foreground shadow-xs [&_svg]:text-secondary-foreground/60",
  {
    variants: {
      variant: {
        lg: "h-10 min-w-10 px-4 text-sm",
        md: "h-9 min-w-9 px-3 text-sm",
        sm: "h-8 min-w-8 px-2.5 text-xs"
      },
      mode: {
        default: "",
        icon: "px-0"
      }
    },
    defaultVariants: {
      variant: "md",
      mode: "default"
    }
  }
);

const inputGroupVariants = cva(
  "flex items-stretch [&_[data-slot=input]]:grow [&_[data-slot=input-addon]:has(+[data-slot=input])]:rounded-e-none [&_[data-slot=input-addon]:has(+[data-slot=input])]:border-e-0 [&_[data-slot=input-addon]+[data-slot=input]]:rounded-s-none [&_[data-slot=input]:has(+[data-slot=input-addon])]:rounded-e-none [&_[data-slot=input]+[data-slot=input-addon]]:rounded-s-none [&_[data-slot=input]+[data-slot=input-addon]]:border-s-0"
);

type MetronicInputElementRef = ((instance: HTMLInputElement | null) => void) | { current: HTMLInputElement | null } | null;

export type MetronicInputProps = ComponentPropsWithoutRef<"input"> &
  VariantProps<typeof inputVariants> & {
    inputRef?: MetronicInputElementRef;
  };
export type MetronicFileInputProps = Omit<MetronicInputProps, "type">;
export type MetronicInputGroupProps = ComponentPropsWithoutRef<"div"> & VariantProps<typeof inputGroupVariants>;
export type MetronicInputAddonProps = ComponentPropsWithoutRef<"div"> & VariantProps<typeof inputAddonVariants>;
export type MetronicInputAlignment = "start" | "center" | "end";
export type MetronicInputErrorLayout = "inline" | "reserved" | "floating" | "none";
export type MetronicInputLabelMode = "top" | "left" | "hidden" | "embedded";
export type MetronicMeasureLabelFormat = "parenthetical" | "none";

export type MetronicInputFieldProps = Omit<MetronicInputProps, "className" | "prefix" | "suffix"> & {
  label: ReactNode;
  helperText?: ReactNode;
  error?: ReactNode;
  invalid?: boolean;
  labelMode?: MetronicInputLabelMode;
  errorLayout?: MetronicInputErrorLayout;
  hideLabel?: boolean;
  requiredIndicator?: boolean;
  showErrorMessage?: boolean;
  prefix?: ReactNode;
  suffix?: ReactNode;
  className?: string;
  controlClassName?: string;
  inputClassName?: string;
  addonClassName?: string;
  labelClassName?: string;
  helperTextClassName?: string;
  errorClassName?: string;
};

export type MetronicSearchInputProps = Omit<MetronicInputProps, "className" | "type"> & {
  label: ReactNode;
  className?: string;
  iconClassName?: string;
  inputClassName?: string;
  labelClassName?: string;
};

export type MetronicMoneyInputProps = Omit<
  MetronicInputFieldProps,
  "inputMode" | "onChange" | "prefix" | "type" | "value"
> & {
  value: string;
  onValueChange: (value: string) => void;
  align?: MetronicInputAlignment;
  currencySymbol?: ReactNode;
  showCurrencyAdornment?: boolean;
  allowDecimals?: boolean;
  decimalScale?: number;
  stepAmount?: number;
  stepOnArrowKeys?: boolean;
  minValue?: number;
  maxValue?: number;
  showStepButtons?: boolean;
  decrementLabel?: string;
  incrementLabel?: string;
};

export type MetronicPercentInputProps = Omit<
  MetronicInputFieldProps,
  "inputMode" | "onChange" | "suffix" | "type" | "value"
> & {
  value: string;
  onValueChange: (value: string) => void;
  align?: MetronicInputAlignment;
  percentSymbol?: ReactNode;
  showPercentAdornment?: boolean;
};

export type MetronicInputNumberFieldProps = Omit<
  MetronicInputFieldProps,
  "inputMode" | "onChange" | "type" | "value"
> & {
  value: string;
  onValueChange: (value: string) => void;
  align?: MetronicInputAlignment;
  hideNativeSteppers?: boolean;
  showStepButtons?: boolean;
  decrementLabel?: string;
  incrementLabel?: string;
};

export function MetronicInput({ className, focusVariant, inputRef, type, variant, ...props }: MetronicInputProps) {
  return <input className={cn(inputVariants({ focusVariant, variant }), className)} data-slot="input" ref={inputRef} type={type} {...props} />;
}

/** Native file selection with one consistent Foundation button affordance.
 * The browser retains file-picker semantics and filename presentation. */
export function MetronicFileInput({ className, disabled, style, variant = "lg", ...props }: MetronicFileInputProps) {
  return (
    <MetronicInput
      {...props}
      className={cn(
        "cursor-pointer p-0 pe-3 leading-10 file:me-3 file:h-full file:cursor-pointer file:border-0 file:border-e file:border-input file:bg-primary/10 file:px-3 file:text-sm file:font-medium file:text-primary hover:file:bg-primary/15 disabled:cursor-not-allowed disabled:file:cursor-not-allowed",
        className
      )}
      data-slot="file-input"
      disabled={disabled}
      style={{ ...style, cursor: disabled ? "not-allowed" : "pointer" }}
      type="file"
      variant={variant}
    />
  );
}

export function MetronicSearchInput({
  className,
  iconClassName,
  id,
  inputClassName,
  label,
  labelClassName,
  name,
  style,
  variant = "md",
  ...props
}: MetronicSearchInputProps) {
  const generatedId = useId();
  const inputId = id ?? `metronic-search-${generatedId}`;

  return (
    <label className={cn("relative block", className)} data-slot="search-input" htmlFor={inputId}>
      <span className={cn("sr-only", labelClassName)} data-slot="search-input-label">
        {label}
      </span>
      <Search
        aria-hidden="true"
        className={cn("pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground", iconClassName)}
        data-slot="search-input-icon"
      />
      <MetronicInput
        {...props}
        className={cn("pe-3 ps-9", inputClassName)}
        id={inputId}
        name={name ?? inputId}
        style={{ ...style, ...getMetronicSearchInputStyle(variant) }}
        type="search"
        variant={variant}
      />
    </label>
  );
}

export function getMetronicSearchInputStyle(variant: MetronicInputProps["variant"] = "md"): CSSProperties {
  const normalizedVariant = variant ?? "md";
  const paddingInlineStart = normalizedVariant === "sm" ? "2.25rem" : "2.5rem";

  return {
    paddingInlineEnd: "0.75rem",
    paddingInlineStart
  };
}

export function getMetronicMeasureLabel(
  label: string,
  measure: string | null | undefined,
  format: MetronicMeasureLabelFormat = "parenthetical"
) {
  const trimmedMeasure = measure?.trim();
  if (!trimmedMeasure || format === "none") {
    return label;
  }

  return `${label} (${trimmedMeasure})`;
}

export function MetronicInputGroup({ className, ...props }: MetronicInputGroupProps) {
  return <div className={cn(inputGroupVariants(), className)} data-slot="input-group" {...props} />;
}

export function MetronicInputAddon({ className, mode, variant, ...props }: MetronicInputAddonProps) {
  return (
    <div
      className={cn(inputAddonVariants({ mode, variant }), className)}
      data-slot="input-addon"
      {...props}
    />
  );
}

export function MetronicInputField({
  label,
  helperText,
  error,
  invalid,
  labelMode = "top",
  errorLayout = "inline",
  hideLabel = false,
  required,
  requiredIndicator,
  showErrorMessage = true,
  prefix,
  suffix,
  inputRef,
  className,
  controlClassName,
  inputClassName,
  addonClassName,
  labelClassName,
  helperTextClassName,
  errorClassName,
  id,
  variant,
  "aria-describedby": ariaDescribedBy,
  "aria-invalid": ariaInvalid,
  ...props
}: MetronicInputFieldProps) {
  const generatedId = useId();
  const inputId = id ?? `metronic-input-${generatedId}`;
  const resolvedLabelMode = hideLabel ? "hidden" : labelMode;
  const isEmbeddedLabel = resolvedLabelMode === "embedded";
  const isHiddenLabel = resolvedLabelMode === "hidden";
  const isLeftLabel = resolvedLabelMode === "left";
  const hasVisibleError = Boolean(error && showErrorMessage && errorLayout !== "none");
  const isInvalid = invalid ?? Boolean(error);
  const helperId = helperText && !hasVisibleError && errorLayout !== "none" ? `${inputId}-helper` : undefined;
  const errorId = hasVisibleError ? `${inputId}-error` : undefined;
  const describedBy = [ariaDescribedBy, errorId, helperId].filter(Boolean).join(" ") || undefined;
  const input = (
    <MetronicInput
      {...props}
      aria-describedby={describedBy}
      aria-invalid={ariaInvalid ?? (isInvalid ? true : undefined)}
      className={inputClassName}
      id={inputId}
      placeholder={isEmbeddedLabel ? undefined : props.placeholder}
      inputRef={inputRef}
      required={required}
      type={props.type ?? "text"}
      variant={variant}
    />
  );
  const control = prefix || suffix ? (
    <MetronicInputGroup className={controlClassName} data-slot="input-field-control">
      {prefix ? (
        <MetronicInputAddon className={addonClassName} variant={variant}>
          {prefix}
        </MetronicInputAddon>
      ) : null}
      {input}
      {suffix ? (
        <MetronicInputAddon className={addonClassName} variant={variant}>
          {suffix}
        </MetronicInputAddon>
      ) : null}
    </MetronicInputGroup>
  ) : (
    <div className={controlClassName} data-slot="input-field-control">
      {input}
    </div>
  );
  const feedback = renderInputFeedback({
    error,
    errorClassName,
    errorId,
    errorLayout,
    hasVisibleError,
    helperId,
    helperText,
    helperTextClassName
  });
  const labelElement = (
    <label
      className={cn(
        "text-sm font-medium text-foreground",
        isHiddenLabel && "sr-only",
        isLeftLabel && "pt-2",
        labelClassName
      )}
      data-slot="input-field-label"
      htmlFor={inputId}
    >
      {label}
      {required || requiredIndicator ? <span aria-hidden="true" className="ml-0.5 text-destructive">*</span> : null}
    </label>
  );

  return (
    <div
      className={cn(
        isLeftLabel ? "grid gap-2 sm:grid-cols-[minmax(8rem,0.32fr)_minmax(0,1fr)]" : "grid gap-1.5",
        errorLayout === "floating" && "relative",
        className
      )}
      data-error-layout={errorLayout}
      data-invalid={isInvalid ? true : undefined}
      data-label-mode={resolvedLabelMode}
      data-slot="input-field"
    >
      {isEmbeddedLabel ? (
        <label className={cn("grid gap-1.5", labelClassName)} data-slot="input-field-label" htmlFor={inputId}>
          <span className="text-xs font-medium text-muted-foreground">
            {label}
            {required || requiredIndicator ? <span aria-hidden="true" className="ml-0.5 text-destructive">*</span> : null}
          </span>
          {control}
        </label>
      ) : (
        <>
          {labelElement}
          <div className={cn("grid gap-1.5", errorLayout === "floating" && "relative")} data-slot="input-field-body">
            {control}
            {feedback}
          </div>
        </>
      )}
      {isEmbeddedLabel ? feedback : null}
    </div>
  );
}

function renderInputFeedback({
  error,
  errorClassName,
  errorId,
  errorLayout,
  hasVisibleError,
  helperId,
  helperText,
  helperTextClassName
}: {
  error: ReactNode;
  errorClassName?: string;
  errorId?: string;
  errorLayout: MetronicInputErrorLayout;
  hasVisibleError: boolean;
  helperId?: string;
  helperText?: ReactNode;
  helperTextClassName?: string;
}) {
  if (hasVisibleError) {
    return (
      <div
        className={cn(
          "text-xs text-destructive",
          errorLayout === "reserved" && "min-h-4",
          errorLayout === "floating" &&
            "pointer-events-none absolute left-0 right-0 top-full z-20 mt-1 rounded-md border border-destructive/20 bg-background px-2 py-1 text-[11px] font-medium shadow-md",
          errorClassName
        )}
        data-slot="input-field-error"
        id={errorId}
      >
        {error}
      </div>
    );
  }

  if (helperText && errorLayout !== "floating" && errorLayout !== "none") {
    return (
      <div className={cn("text-xs text-muted-foreground", errorLayout === "reserved" && "min-h-4", helperTextClassName)} data-slot="input-field-helper" id={helperId}>
        {helperText}
      </div>
    );
  }

  if (errorLayout === "reserved") {
    return <div aria-hidden="true" className="min-h-4 text-xs" data-slot="input-field-feedback-placeholder" />;
  }

  return null;
}

export function MetronicInputNumberField({
  value,
  onValueChange,
  align = "start",
  hideNativeSteppers = false,
  showStepButtons = false,
  decrementLabel = "Decrease value",
  incrementLabel = "Increase value",
  disabled,
  readOnly,
  inputRef: externalInputRef,
  inputClassName,
  suffix,
  ...props
}: MetronicInputNumberFieldProps) {
  const inputRef = useRef<HTMLInputElement>(null);
  const setInputRef = (instance: HTMLInputElement | null) => {
    inputRef.current = instance;
    assignInputRef(externalInputRef, instance);
  };
  const isStepDisabled = Boolean(disabled || readOnly);
  const step = (direction: "down" | "up") => {
    const input = inputRef.current;
    if (!input || input.disabled || input.readOnly) {
      return;
    }

    try {
      if (direction === "up") {
        input.stepUp();
      } else {
        input.stepDown();
      }
    } catch {
      return;
    }

    onValueChange(input.value);
    input.focus();
  };
  const stepButtons = showStepButtons ? (
    <span className="inline-flex items-center gap-1" data-slot="input-number-buttons">
      <button
        aria-label={decrementLabel}
        className="grid size-5 place-items-center rounded text-xs font-semibold text-secondary-foreground hover:bg-background disabled:pointer-events-none disabled:opacity-50"
        disabled={isStepDisabled}
        onClick={() => step("down")}
        type="button"
      >
        -
      </button>
      <button
        aria-label={incrementLabel}
        className="grid size-5 place-items-center rounded text-xs font-semibold text-secondary-foreground hover:bg-background disabled:pointer-events-none disabled:opacity-50"
        disabled={isStepDisabled}
        onClick={() => step("up")}
        type="button"
      >
        +
      </button>
    </span>
  ) : null;
  const numberSuffix = stepButtons && suffix ? (
    <span className="inline-flex items-center gap-2">
      <span>{suffix}</span>
      <span aria-hidden="true" className="h-4 w-px bg-border" />
      {stepButtons}
    </span>
  ) : stepButtons ?? suffix;

  return (
    <MetronicInputField
      {...props}
      disabled={disabled}
      inputClassName={cn(inputAlignmentClassName(align), hideNativeSteppers && nativeStepperHiddenClassName, inputClassName)}
      inputMode="decimal"
      inputRef={setInputRef}
      onChange={(event: ChangeEvent<HTMLInputElement>) => onValueChange(event.target.value)}
      readOnly={readOnly}
      suffix={numberSuffix}
      type="number"
      value={value}
    />
  );
}

const nativeStepperHiddenClassName =
  "[appearance:textfield] [-moz-appearance:textfield] [&::-webkit-inner-spin-button]:m-0 [&::-webkit-inner-spin-button]:appearance-none [&::-webkit-outer-spin-button]:m-0 [&::-webkit-outer-spin-button]:appearance-none";

function assignInputRef(inputRef: MetronicInputElementRef | undefined, instance: HTMLInputElement | null) {
  if (!inputRef) {
    return;
  }

  if (typeof inputRef === "function") {
    inputRef(instance);
    return;
  }

  inputRef.current = instance;
}

function inputAlignmentClassName(align: MetronicInputAlignment) {
  switch (align) {
    case "center":
      return "text-center tabular-nums";
    case "end":
      return "text-right tabular-nums";
    case "start":
    default:
      return "text-left tabular-nums";
  }
}

export function MetronicMoneyInput({
  value,
  onValueChange,
  align = "end",
  currencySymbol = "\u00a3",
  showCurrencyAdornment = true,
  allowDecimals = false,
  decimalScale = 2,
  min = 0,
  max,
  step = 100,
  stepAmount,
  stepOnArrowKeys = false,
  minValue,
  maxValue,
  showStepButtons = false,
  decrementLabel = "Decrease value",
  incrementLabel = "Increase value",
  disabled,
  readOnly,
  inputRef: externalInputRef,
  inputClassName,
  onKeyDown,
  suffix,
  ...props
}: MetronicMoneyInputProps) {
  const settings = { allowDecimals, decimalScale };
  const inputRef = useRef<HTMLInputElement>(null);
  const setInputRef = (instance: HTMLInputElement | null) => {
    inputRef.current = instance;
    assignInputRef(externalInputRef, instance);
  };
  const resolvedStepAmount = stepAmount ?? numericInputAttribute(step);
  const clampValues = {
    minValue: minValue ?? numericInputAttribute(min),
    maxValue: maxValue ?? numericInputAttribute(max)
  };
  const handleKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    onKeyDown?.(event);

    if (
      event.defaultPrevented ||
      !stepOnArrowKeys ||
      !resolvedStepAmount ||
      !Number.isFinite(resolvedStepAmount) ||
      event.altKey ||
      event.ctrlKey ||
      event.metaKey ||
      event.shiftKey
    ) {
      return;
    }

    if (event.key !== "ArrowUp" && event.key !== "ArrowDown") {
      return;
    }

    event.preventDefault();
    onValueChange(stepMetronicMoneyValue(event.currentTarget.value, event.key === "ArrowUp" ? resolvedStepAmount : -resolvedStepAmount, settings, clampValues));
  };
  const isStepDisabled = Boolean(disabled || readOnly || !resolvedStepAmount || !Number.isFinite(resolvedStepAmount));
  const stepMoney = (direction: "down" | "up") => {
    const input = inputRef.current;
    if (!input || input.disabled || input.readOnly || !resolvedStepAmount || !Number.isFinite(resolvedStepAmount)) {
      return;
    }

    onValueChange(stepMetronicMoneyValue(input.value, direction === "up" ? resolvedStepAmount : -resolvedStepAmount, settings, clampValues));
    input.focus();
  };
  const stepButtons = showStepButtons ? (
    <span className="inline-flex items-center gap-1" data-slot="input-money-buttons">
      <button
        aria-label={decrementLabel}
        className="grid size-5 place-items-center rounded text-xs font-semibold text-secondary-foreground hover:bg-background disabled:pointer-events-none disabled:opacity-50"
        disabled={isStepDisabled}
        onClick={() => stepMoney("down")}
        type="button"
      >
        -
      </button>
      <button
        aria-label={incrementLabel}
        className="grid size-5 place-items-center rounded text-xs font-semibold text-secondary-foreground hover:bg-background disabled:pointer-events-none disabled:opacity-50"
        disabled={isStepDisabled}
        onClick={() => stepMoney("up")}
        type="button"
      >
        +
      </button>
    </span>
  ) : null;
  const moneySuffix = stepButtons && suffix ? (
    <span className="inline-flex items-center gap-2">
      <span>{suffix}</span>
      <span aria-hidden="true" className="h-4 w-px bg-border" />
      {stepButtons}
    </span>
  ) : stepButtons ?? suffix;

  return (
    <MetronicInputField
      {...props}
      disabled={disabled}
      inputClassName={cn(inputAlignmentClassName(align), inputClassName)}
      inputMode={allowDecimals ? "decimal" : "numeric"}
      inputRef={setInputRef}
      max={max}
      min={min}
      onChange={(event: ChangeEvent<HTMLInputElement>) => onValueChange(normalizeMetronicMoneyValue(event.target.value, settings))}
      onKeyDown={handleKeyDown}
      prefix={showCurrencyAdornment ? currencySymbol : null}
      readOnly={readOnly}
      suffix={moneySuffix}
      step={step}
      type="text"
      value={formatMetronicMoneyValue(value, settings)}
    />
  );
}

function stepMetronicMoneyValue(
  value: string,
  delta: number,
  settings: {
    allowDecimals: boolean;
    decimalScale: number;
  },
  clamps: {
    minValue?: number;
    maxValue?: number;
  }
) {
  const compact = normalizeMetronicMoneyValue(value, settings);
  const current = compact && compact !== "-" ? Number(compact) : 0;
  const baseValue = Number.isFinite(current) ? current : 0;
  let nextValue = baseValue + delta;

  if (clamps.minValue !== undefined) {
    nextValue = Math.max(clamps.minValue, nextValue);
  }

  if (clamps.maxValue !== undefined) {
    nextValue = Math.min(clamps.maxValue, nextValue);
  }

  if (!settings.allowDecimals) {
    return String(Math.trunc(nextValue));
  }

  const scale = Math.max(0, settings.decimalScale);
  const factor = 10 ** scale;
  const rounded = Math.round(nextValue * factor) / factor;
  const fixedValue = rounded.toFixed(scale);
  return fixedValue.includes(".") ? fixedValue.replace(/0+$/, "").replace(/\.$/, "") : fixedValue;
}

function numericInputAttribute(value: string | number | undefined) {
  if (value === undefined || value === "") {
    return undefined;
  }

  const numberValue = Number(value);
  return Number.isFinite(numberValue) ? numberValue : undefined;
}

export function MetronicPercentInput({
  value,
  onValueChange,
  align = "end",
  percentSymbol = "%",
  showPercentAdornment = true,
  min = 0,
  max = 100,
  step = 5,
  inputClassName,
  ...props
}: MetronicPercentInputProps) {
  return (
    <MetronicInputField
      {...props}
      inputClassName={cn(inputAlignmentClassName(align), inputClassName)}
      inputMode="decimal"
      max={max}
      min={min}
      onChange={(event: ChangeEvent<HTMLInputElement>) => onValueChange(event.target.value)}
      step={step}
      suffix={showPercentAdornment ? percentSymbol : null}
      type="text"
      value={value}
    />
  );
}

export function normalizeMetronicMoneyValue(
  value: string,
  {
    allowDecimals,
    decimalScale
  }: {
    allowDecimals: boolean;
    decimalScale: number;
  }
) {
  const compact = value.replace(/,/g, "").trim();
  if (!compact) {
    return "";
  }

  const isNegative = compact.startsWith("-");

  if (!allowDecimals) {
    const digits = compact.replace(/\D/g, "");
    if (!digits) {
      return isNegative ? "-" : "";
    }

    return `${isNegative ? "-" : ""}${digits}`;
  }

  const scale = Math.max(0, decimalScale);
  const [integerPart = "", ...decimalParts] = compact.replace(/[^\d.]/g, "").split(".");
  const decimalPart = decimalParts.join("").slice(0, scale);
  const normalizedInteger = `${isNegative ? "-" : ""}${integerPart}`;
  return decimalParts.length > 0
    ? `${normalizedInteger}.${decimalPart}`
    : normalizedInteger;
}

export function formatMetronicMoneyValue(
  value: string,
  {
    allowDecimals,
    decimalScale
  }: {
    allowDecimals: boolean;
    decimalScale: number;
  }
) {
  const compact = normalizeMetronicMoneyValue(value, { allowDecimals, decimalScale });
  if (!compact) {
    return "";
  }

  if (compact === "-") {
    return compact;
  }

  const [integerPart = "", decimalPart] = compact.split(".");
  const isNegative = integerPart.startsWith("-");
  const unsignedInteger = integerPart.replace(/^-/, "");
  const normalizedInteger = unsignedInteger.replace(/^0+(?=\d)/, "") || "0";
  const groupedInteger = `${isNegative ? "-" : ""}${normalizedInteger.replace(/\B(?=(\d{3})+(?!\d))/g, ",")}`;
  return allowDecimals && decimalPart !== undefined
    ? `${groupedInteger}.${decimalPart}`
    : groupedInteger;
}

export { inputAddonVariants, inputGroupVariants, inputVariants };
