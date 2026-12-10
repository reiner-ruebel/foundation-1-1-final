import { useId, type ComponentPropsWithoutRef, type ReactNode } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { cn } from "../../lib/cn";
import { getMetronicMeasureLabel } from "./Input";

export type MetronicWorkbenchDensity = "default" | "compact";
export type MetronicWorkbenchUnitTreatment = "unit-in-label" | "unit-left" | "semantic";
export type MetronicWorkbenchSemanticUnitPosition = "prefix" | "suffix";
export type MetronicWorkbenchValueKind = "default" | "editable" | "calculated" | "readonly";
export type MetronicWorkbenchAlignment = "start" | "center" | "end";
export type MetronicWorkbenchHeaderAlignment = "start" | "center";
export type MetronicWorkbenchTableSeparators = "rows" | "grid" | "none";
export type MetronicWorkbenchTone = "default" | "primary" | "success" | "warning" | "danger" | "muted";

const workbenchFieldGroupVariants = cva("grid rounded-lg border bg-card text-card-foreground", {
  variants: {
    density: {
      default: "gap-4 border-border p-4",
      compact: "gap-3 border-border/80 p-3"
    }
  },
  defaultVariants: {
    density: "compact"
  }
});

const workbenchControlVariants = cva(
  "flex min-w-0 items-stretch overflow-hidden rounded-md border bg-background shadow-xs transition-[border-color,box-shadow,background-color] focus-within:ring-1 data-[invalid=true]:border-destructive/60 data-[invalid=true]:ring-destructive/10 data-[readonly=true]:bg-muted/20 data-[disabled=true]:cursor-not-allowed data-[disabled=true]:opacity-60",
  {
    variants: {
      density: {
        default: "min-h-11",
        compact: "min-h-9"
      },
      focusVariant: {
        default: "border-input focus-within:border-[var(--foundation-color-focus-border,var(--ring))] focus-within:ring-[var(--foundation-color-focus-ring,var(--ring))]",
        primary: "border-input focus-within:border-[var(--foundation-color-focus-border,var(--ring))] focus-within:ring-[var(--foundation-color-focus-ring,var(--ring))]",
        calm: "border-border focus-within:border-[var(--foundation-color-focus-border,var(--ring))] focus-within:ring-[var(--foundation-color-focus-ring,var(--ring))]"
      }
    },
    defaultVariants: {
      density: "compact",
      focusVariant: "calm"
    }
  }
);

const workbenchValueCellVariants = cva(
  "grid min-w-0 content-center rounded-md border text-sm transition-[border-color,box-shadow,background-color] focus-within:ring-1",
  {
    variants: {
      density: {
        default: "min-h-11 gap-1 px-3 py-2",
        compact: "min-h-9 gap-0.5 px-2.5 py-1.5"
      },
      kind: {
        default: "border-border bg-background text-foreground",
        editable: "border-primary/45 bg-background text-foreground shadow-xs focus-within:border-[var(--foundation-color-focus-border,var(--ring))] focus-within:ring-[var(--foundation-color-focus-ring,var(--ring))]",
        calculated: "border-border bg-background text-foreground",
        readonly: "border-border bg-muted/20 text-foreground"
      },
      align: {
        start: "justify-items-start text-left",
        center: "justify-items-center text-center",
        end: "justify-items-end text-right"
      }
    },
    defaultVariants: {
      align: "start",
      density: "compact",
      kind: "default"
    }
  }
);

const workbenchTableVariants = cva("w-full min-w-full border-collapse text-left text-sm text-foreground", {
  variants: {
    density: {
      default: "[&_td]:px-4 [&_td]:py-3 [&_th]:px-4 [&_th]:py-3",
      compact: "[&_td]:px-3 [&_td]:py-2 [&_th]:px-3 [&_th]:py-2"
    },
    separators: {
      rows: "[&_tbody_tr]:border-b [&_thead_tr]:border-b [&_tr:last-child]:border-b-0",
      grid: "[&_td]:border-b [&_td]:border-e [&_td:last-child]:border-e-0 [&_th]:border-b [&_th]:border-e [&_th:last-child]:border-e-0",
      none: ""
    }
  },
  defaultVariants: {
    density: "compact",
    separators: "rows"
  }
});

const toneClassNames: Record<MetronicWorkbenchTone, string> = {
  default: "border-border bg-background text-foreground",
  primary: "border-primary/25 bg-primary/10 text-primary",
  success: "border-green-200 bg-green-50 text-green-700 dark:border-green-900 dark:bg-green-950 dark:text-green-300",
  warning: "border-amber-200 bg-amber-50 text-amber-700 dark:border-amber-900 dark:bg-amber-950 dark:text-amber-300",
  danger: "border-red-200 bg-red-50 text-red-700 dark:border-red-900 dark:bg-red-950 dark:text-red-300",
  muted: "border-border bg-muted/35 text-muted-foreground"
};

export type MetronicWorkbenchFieldGroupProps = ComponentPropsWithoutRef<"fieldset"> &
  VariantProps<typeof workbenchFieldGroupVariants> & {
    title: ReactNode;
    description?: ReactNode;
    icon?: ReactNode;
    actions?: ReactNode;
    bodyClassName?: string;
    headerAlignment?: MetronicWorkbenchHeaderAlignment;
  };

export function MetronicWorkbenchFieldGroup({
  actions,
  bodyClassName,
  children,
  className,
  density,
  description,
  headerAlignment = "start",
  icon,
  title,
  ...props
}: MetronicWorkbenchFieldGroupProps) {
  const centersHeader = headerAlignment === "center";

  return (
    <fieldset className={cn(workbenchFieldGroupVariants({ density }), className)} data-slot="workbench-field-group" {...props}>
      <legend className="sr-only">{title}</legend>
      <div
        className={cn("flex min-w-0 justify-between gap-3", centersHeader ? "items-center" : "items-start")}
        data-slot="workbench-field-group-header"
      >
        <div className={cn("flex min-w-0 gap-2", centersHeader ? "items-center" : "items-start")}>
          {icon ? (
            <span
              className={cn(
                "inline-flex size-7 shrink-0 items-center justify-center rounded-md bg-primary/10 text-primary [&_svg]:size-4",
                centersHeader ? null : "mt-0.5"
              )}
              data-slot="workbench-field-group-icon"
            >
              {icon}
            </span>
          ) : null}
          <div className="min-w-0">
            <div className="text-sm font-semibold text-foreground" data-slot="workbench-field-group-title">
              {title}
            </div>
            {description ? (
              <p className="mt-1 text-xs leading-5 text-muted-foreground" data-slot="workbench-field-group-description">
                {description}
              </p>
            ) : null}
          </div>
        </div>
        {actions ? (
          <div className={cn("flex shrink-0 items-center gap-2", centersHeader ? "self-center" : null)} data-slot="workbench-field-group-actions">
            {actions}
          </div>
        ) : null}
      </div>
      <div className={cn("grid gap-3", bodyClassName)} data-slot="workbench-field-group-body">
        {children}
      </div>
    </fieldset>
  );
}

export type MetronicWorkbenchInputFieldProps = Omit<ComponentPropsWithoutRef<"input">, "className" | "prefix"> &
  VariantProps<typeof workbenchControlVariants> & {
    label: string;
    description?: ReactNode;
    error?: ReactNode;
    icon?: ReactNode;
    labelMode?: "top" | "micro" | "hidden";
    unit?: ReactNode;
    unitLabel?: string;
    unitTreatment?: MetronicWorkbenchUnitTreatment;
    semanticUnitPosition?: MetronicWorkbenchSemanticUnitPosition;
    wrapperClassName?: string;
    controlClassName?: string;
    inputClassName?: string;
    labelClassName?: string;
    descriptionClassName?: string;
    errorClassName?: string;
  };

export function MetronicWorkbenchInputField({
  label,
  description,
  error,
  icon,
  labelMode = "micro",
  unit,
  unitLabel,
  unitTreatment = "unit-in-label",
  semanticUnitPosition = "suffix",
  wrapperClassName,
  controlClassName,
  inputClassName,
  labelClassName,
  descriptionClassName,
  errorClassName,
  id,
  density,
  focusVariant,
  disabled,
  readOnly,
  required,
  "aria-describedby": ariaDescribedBy,
  "aria-invalid": ariaInvalid,
  ...props
}: MetronicWorkbenchInputFieldProps) {
  const generatedId = useId();
  const inputId = id ?? `metronic-workbench-input-${generatedId}`;
  const descriptionId = description && !error ? `${inputId}-description` : undefined;
  const errorId = error ? `${inputId}-error` : undefined;
  const describedBy = joinAriaIds(ariaDescribedBy, errorId, descriptionId);
  const isInvalid = Boolean(error || ariaInvalid);
  const resolvedUnitLabel = unitLabel ?? (typeof unit === "string" ? unit : undefined);
  const visibleLabel = getMetronicWorkbenchUnitLabel(label, resolvedUnitLabel, unitTreatment);
  const showTopLabel = labelMode === "top";
  const showMicroLabel = labelMode === "micro";
  const labelElement = (
    <label
      className={cn(
        showTopLabel ? "text-sm font-medium text-foreground" : "text-[0.6875rem] font-medium leading-3 text-muted-foreground",
        labelMode === "hidden" && "sr-only",
        labelClassName
      )}
      htmlFor={inputId}
    >
      {visibleLabel}
      {required ? <span aria-hidden="true" className="ml-0.5 text-destructive">*</span> : null}
    </label>
  );

  return (
    <div className={cn("grid min-w-0 gap-1.5", wrapperClassName)} data-slot="workbench-input-field">
      {showTopLabel || labelMode === "hidden" ? labelElement : null}
      <div
        className={cn(workbenchControlVariants({ density, focusVariant }), controlClassName)}
        data-disabled={disabled ? true : undefined}
        data-invalid={isInvalid ? true : undefined}
        data-readonly={readOnly ? true : undefined}
        data-slot="workbench-input-control"
      >
        {icon ? (
          <span className="flex w-9 shrink-0 items-center justify-center border-e border-border/80 bg-muted/30 text-muted-foreground [&_svg]:size-4" data-slot="workbench-input-icon">
            {icon}
          </span>
        ) : null}
        {unit && shouldRenderUnitPrefix(unitTreatment, semanticUnitPosition) ? (
          <span className="flex shrink-0 items-center border-e border-border/80 bg-muted/35 px-2.5 text-xs font-medium text-muted-foreground" data-slot="workbench-input-unit">
            {unit}
          </span>
        ) : null}
        <span className="grid min-w-0 flex-1 content-center gap-0.5 px-2.5 py-1" data-slot="workbench-input-main">
          {showMicroLabel ? labelElement : null}
          <input
            {...props}
            aria-describedby={describedBy}
            aria-invalid={ariaInvalid ?? (isInvalid ? true : undefined)}
            className={cn(
              "min-w-0 border-0 bg-transparent p-0 text-sm text-foreground outline-none placeholder:text-muted-foreground/70 disabled:cursor-not-allowed",
              "tabular-nums",
              inputClassName
            )}
            disabled={disabled}
            id={inputId}
            readOnly={readOnly}
            required={required}
          />
        </span>
        {unit && shouldRenderUnitSuffix(unitTreatment, semanticUnitPosition) ? (
          <span className="flex shrink-0 items-center border-s border-border/80 bg-muted/35 px-2.5 text-xs font-medium text-muted-foreground" data-slot="workbench-input-unit">
            {unit}
          </span>
        ) : null}
      </div>
      {error ? (
        <p className={cn("text-xs font-medium text-destructive", errorClassName)} data-slot="workbench-input-error" id={errorId}>
          {error}
        </p>
      ) : description ? (
        <p className={cn("text-xs leading-5 text-muted-foreground", descriptionClassName)} data-slot="workbench-input-description" id={descriptionId}>
          {description}
        </p>
      ) : null}
    </div>
  );
}

export type MetronicWorkbenchValueCellProps = ComponentPropsWithoutRef<"div"> &
  VariantProps<typeof workbenchValueCellVariants> & {
    label?: string;
    value: ReactNode;
    unit?: ReactNode;
    unitLabel?: string;
    unitTreatment?: MetronicWorkbenchUnitTreatment;
    semanticUnitPosition?: MetronicWorkbenchSemanticUnitPosition;
    microcopy?: ReactNode;
  };

export function MetronicWorkbenchValueCell({
  align,
  className,
  density,
  kind,
  label,
  microcopy,
  unit,
  unitLabel,
  unitTreatment = "unit-in-label",
  semanticUnitPosition = "suffix",
  value,
  ...props
}: MetronicWorkbenchValueCellProps) {
  const resolvedUnitLabel = unitLabel ?? (typeof unit === "string" ? unit : undefined);
  const ariaLabel =
    props["aria-label"] ??
    (label && typeof value === "string"
      ? getMetronicWorkbenchValueAriaLabel({
          kind: kind ?? "default",
          label,
          unit: resolvedUnitLabel,
          unitTreatment,
          value
        })
      : undefined);

  return (
    <div
      aria-label={ariaLabel}
      className={cn(workbenchValueCellVariants({ align, density, kind }), className)}
      data-slot="workbench-value-cell"
      data-value-kind={kind ?? "default"}
      {...props}
    >
      <span className={cn("inline-flex min-w-0 items-baseline gap-1.5", align === "end" && "justify-end")} data-slot="workbench-value-cell-value">
        {unit && shouldRenderUnitPrefix(unitTreatment, semanticUnitPosition) ? (
          <span className="text-xs font-medium text-muted-foreground" data-slot="workbench-value-cell-unit">
            {unit}
          </span>
        ) : null}
        <span className="min-w-0 truncate font-medium tabular-nums">{value}</span>
        {unit && shouldRenderUnitSuffix(unitTreatment, semanticUnitPosition) ? (
          <span className="text-xs font-medium text-muted-foreground" data-slot="workbench-value-cell-unit">
            {unit}
          </span>
        ) : null}
      </span>
      {microcopy ? (
        <span className="text-[0.6875rem] leading-3 text-muted-foreground" data-slot="workbench-value-cell-microcopy">
          {microcopy}
        </span>
      ) : null}
    </div>
  );
}

export type MetronicWorkbenchEditableRowProps = ComponentPropsWithoutRef<"div"> & {
  label: ReactNode;
  description?: ReactNode;
  value: ReactNode;
  unit?: ReactNode;
  unitLabel?: string;
  unitTreatment?: MetronicWorkbenchUnitTreatment;
  kind?: MetronicWorkbenchValueKind;
  validation?: ReactNode;
  action?: ReactNode;
};

export function MetronicWorkbenchEditableRow({
  action,
  className,
  description,
  kind = "editable",
  label,
  unit,
  unitLabel,
  unitTreatment = "unit-in-label",
  validation,
  value,
  ...props
}: MetronicWorkbenchEditableRowProps) {
  return (
    <div
      className={cn(
        "grid min-w-0 gap-3 border-b border-border/70 py-2.5 last:border-b-0 sm:grid-cols-[minmax(0,1fr)_minmax(8rem,0.48fr)_auto] sm:items-center",
        className
      )}
      data-slot="workbench-editable-row"
      {...props}
    >
      <div className="min-w-0">
        <div className="text-sm font-medium text-foreground" data-slot="workbench-editable-row-label">
          {label}
        </div>
        {description ? (
          <div className="mt-1 text-xs leading-5 text-muted-foreground" data-slot="workbench-editable-row-description">
            {description}
          </div>
        ) : null}
        {validation ? (
          <div className="mt-1 text-xs font-medium text-destructive" data-slot="workbench-editable-row-validation">
            {validation}
          </div>
        ) : null}
      </div>
      <MetronicWorkbenchValueCell
        align="end"
        kind={kind}
        label={typeof label === "string" ? label : undefined}
        microcopy={kind === "editable" ? "editable" : kind === "calculated" ? "calculated" : undefined}
        unit={unit}
        unitLabel={unitLabel}
        unitTreatment={unitTreatment}
        value={value}
      />
      {action ? <div className="flex justify-start sm:justify-end">{action}</div> : null}
    </div>
  );
}

export type MetronicWorkbenchTableProps = ComponentPropsWithoutRef<"table"> &
  VariantProps<typeof workbenchTableVariants> & {
    wrapperClassName?: string;
  };

export function MetronicWorkbenchTable({
  className,
  density,
  separators,
  wrapperClassName,
  ...props
}: MetronicWorkbenchTableProps) {
  return (
    <div className={cn("kt-scrollable w-full overflow-x-auto overflow-y-clip rounded-lg border border-border bg-background", wrapperClassName)} data-slot="workbench-table-wrapper">
      <table className={cn(workbenchTableVariants({ density, separators }), className)} data-slot="workbench-table" {...props} />
    </div>
  );
}

export function MetronicWorkbenchTableHeader({ className, ...props }: ComponentPropsWithoutRef<"thead">) {
  return <thead className={cn("bg-muted/45 text-xs font-medium text-muted-foreground", className)} data-slot="workbench-table-header" {...props} />;
}

export function MetronicWorkbenchTableBody({ className, ...props }: ComponentPropsWithoutRef<"tbody">) {
  return <tbody className={cn("divide-border/70", className)} data-slot="workbench-table-body" {...props} />;
}

export function MetronicWorkbenchTableRow({ className, ...props }: ComponentPropsWithoutRef<"tr">) {
  return <tr className={cn("transition-colors hover:bg-muted/25", className)} data-slot="workbench-table-row" {...props} />;
}

export type MetronicWorkbenchTableCellProps = Omit<ComponentPropsWithoutRef<"td">, "align"> & {
  align?: MetronicWorkbenchAlignment;
};

export function MetronicWorkbenchTableCell({ align = "start", className, ...props }: MetronicWorkbenchTableCellProps) {
  return <td className={cn("align-middle", alignClassName(align), className)} data-slot="workbench-table-cell" {...props} />;
}

export type MetronicWorkbenchTableHeadProps = Omit<ComponentPropsWithoutRef<"th">, "align"> & {
  align?: MetronicWorkbenchAlignment;
};

export function MetronicWorkbenchTableHead({ align = "start", className, ...props }: MetronicWorkbenchTableHeadProps) {
  return <th className={cn("align-middle font-medium", alignClassName(align), className)} data-slot="workbench-table-head" {...props} />;
}

export type MetronicWorkbenchResultGroupProps = ComponentPropsWithoutRef<"section"> & {
  title?: ReactNode;
  description?: ReactNode;
  actions?: ReactNode;
};

export function MetronicWorkbenchResultGroup({
  actions,
  children,
  className,
  description,
  title,
  ...props
}: MetronicWorkbenchResultGroupProps) {
  return (
    <section className={cn("grid gap-3 rounded-lg border border-border bg-background p-3", className)} data-slot="workbench-result-group" {...props}>
      {title || description || actions ? (
        <div className="flex min-w-0 items-start justify-between gap-3" data-slot="workbench-result-group-header">
          <div className="min-w-0">
            {title ? <h3 className="text-sm font-semibold text-foreground">{title}</h3> : null}
            {description ? <p className="mt-1 text-xs leading-5 text-muted-foreground">{description}</p> : null}
          </div>
          {actions ? <div className="shrink-0">{actions}</div> : null}
        </div>
      ) : null}
      <div className="grid gap-3 sm:grid-cols-[repeat(auto-fit,minmax(9rem,1fr))]" data-slot="workbench-result-group-body">
        {children}
      </div>
    </section>
  );
}

export type MetronicWorkbenchResultItemProps = ComponentPropsWithoutRef<"div"> & {
  label: ReactNode;
  value: ReactNode;
  description?: ReactNode;
  tone?: MetronicWorkbenchTone;
};

export function MetronicWorkbenchResultItem({
  className,
  description,
  label,
  tone = "default",
  value,
  ...props
}: MetronicWorkbenchResultItemProps) {
  return (
    <div className={cn("grid min-w-0 gap-1 rounded-md border px-3 py-2", toneClassNames[tone], className)} data-slot="workbench-result-item" {...props}>
      <div className="text-[0.6875rem] font-medium leading-4 text-muted-foreground" data-slot="workbench-result-item-label">
        {label}
      </div>
      <div className="min-w-0 truncate text-lg font-semibold tabular-nums text-foreground" data-slot="workbench-result-item-value">
        {value}
      </div>
      {description ? <div className="text-xs leading-5 text-muted-foreground">{description}</div> : null}
    </div>
  );
}

export type MetronicWorkbenchLegendProps = ComponentPropsWithoutRef<"aside"> & {
  title?: ReactNode;
  description?: ReactNode;
};

export function MetronicWorkbenchLegend({
  children,
  className,
  description,
  title,
  ...props
}: MetronicWorkbenchLegendProps) {
  return (
    <aside className={cn("grid gap-2 rounded-lg border border-border bg-muted/20 p-3", className)} data-slot="workbench-legend" {...props}>
      {title ? <h3 className="text-sm font-semibold text-foreground">{title}</h3> : null}
      {description ? <p className="text-xs leading-5 text-muted-foreground">{description}</p> : null}
      <div className="grid gap-2" data-slot="workbench-legend-body">
        {children}
      </div>
    </aside>
  );
}

export type MetronicWorkbenchLegendItemProps = ComponentPropsWithoutRef<"div"> & {
  marker?: ReactNode;
  label: ReactNode;
  description?: ReactNode;
  tone?: MetronicWorkbenchTone;
};

export function MetronicWorkbenchLegendItem({
  className,
  description,
  label,
  marker,
  tone = "muted",
  ...props
}: MetronicWorkbenchLegendItemProps) {
  return (
    <div className={cn("flex min-w-0 items-start gap-2 text-sm", className)} data-slot="workbench-legend-item" {...props}>
      <span className={cn("mt-0.5 inline-flex min-h-5 min-w-5 shrink-0 items-center justify-center rounded border px-1 text-[0.6875rem] font-semibold", toneClassNames[tone])}>
        {marker ?? ""}
      </span>
      <span className="grid min-w-0 gap-0.5">
        <span className="font-medium text-foreground">{label}</span>
        {description ? <span className="text-xs leading-5 text-muted-foreground">{description}</span> : null}
      </span>
    </div>
  );
}

export function getMetronicWorkbenchUnitLabel(
  label: string,
  unit: string | undefined,
  treatment: MetronicWorkbenchUnitTreatment = "unit-in-label"
) {
  if (treatment !== "unit-in-label" || !unit?.trim()) {
    return label;
  }

  return getMetronicMeasureLabel(label, unit);
}

export function getMetronicWorkbenchValueAriaLabel({
  kind = "default",
  label,
  unit,
  unitTreatment = "unit-in-label",
  value
}: {
  kind?: MetronicWorkbenchValueKind;
  label: string;
  unit?: string;
  unitTreatment?: MetronicWorkbenchUnitTreatment;
  value: string;
}) {
  const unitText = unit?.trim();
  const labelledValue = unitText && unitTreatment !== "unit-in-label" ? `${unitText} ${value}` : value;
  const stateText = kind === "editable" ? "editable" : kind === "calculated" ? "calculated" : kind === "readonly" ? "read only" : undefined;

  return [getMetronicWorkbenchUnitLabel(label, unitText, unitTreatment), labelledValue, stateText].filter(Boolean).join(", ");
}

function shouldRenderUnitPrefix(
  treatment: MetronicWorkbenchUnitTreatment,
  semanticPosition: MetronicWorkbenchSemanticUnitPosition
) {
  return treatment === "unit-left" || (treatment === "semantic" && semanticPosition === "prefix");
}

function shouldRenderUnitSuffix(
  treatment: MetronicWorkbenchUnitTreatment,
  semanticPosition: MetronicWorkbenchSemanticUnitPosition
) {
  return treatment === "semantic" && semanticPosition === "suffix";
}

function joinAriaIds(...ids: Array<string | undefined>) {
  return ids.filter(Boolean).join(" ") || undefined;
}

function alignClassName(align: MetronicWorkbenchAlignment) {
  if (align === "center") {
    return "text-center";
  }

  if (align === "end") {
    return "text-right";
  }

  return "text-left";
}

export {
  workbenchControlVariants,
  workbenchFieldGroupVariants,
  workbenchTableVariants,
  workbenchValueCellVariants
};
