import type { ComponentPropsWithoutRef, ReactNode } from "react";
import { AlertCircle, Check } from "lucide-react";
import { cn } from "../../lib/cn";

export type MetronicStepperOrientation = "horizontal" | "vertical";
export type MetronicStepperStatus = "complete" | "current" | "incomplete" | "error";
export type MetronicStepperSize = "xs" | "sm" | "md" | "lg";
export type MetronicStepperVariant = "default" | "rail";
export type MetronicStepperDensity = "default" | "compact";
export type MetronicStepperLabelVisibility = "visible" | "sr-only" | "hidden";

export type MetronicStepperStep = {
  id: string;
  title: ReactNode;
  description?: ReactNode;
  status?: MetronicStepperStatus;
  disabled?: boolean;
  ariaLabel?: string;
};

export type MetronicStepperProps = Omit<ComponentPropsWithoutRef<"nav">, "children" | "onSelect"> & {
  steps: MetronicStepperStep[];
  activeStepId?: string;
  orientation?: MetronicStepperOrientation;
  onStepSelect?: (step: MetronicStepperStep) => void;
  readOnly?: boolean;
  size?: MetronicStepperSize;
  variant?: MetronicStepperVariant;
  density?: MetronicStepperDensity;
  showDescriptions?: boolean;
  labelVisibility?: MetronicStepperLabelVisibility;
  markerOnly?: boolean;
};

export function MetronicStepper({
  activeStepId,
  "aria-label": ariaLabel = "Progress",
  className,
  onStepSelect,
  orientation = "horizontal",
  readOnly = true,
  size = "md",
  variant = "default",
  density = "default",
  showDescriptions = true,
  labelVisibility = "visible",
  markerOnly = false,
  steps,
  ...props
}: MetronicStepperProps) {
  const activeIndex = steps.findIndex((step) => step.id === activeStepId);
  const interactive = !readOnly && Boolean(onStepSelect);

  return (
    <nav
      aria-label={ariaLabel}
      className={cn("w-full", className)}
      data-density={density}
      data-orientation={orientation}
      data-slot="stepper"
      data-variant={variant}
      {...props}
    >
      <ol
        className={cn(
          "m-0 flex list-none p-0",
          orientation === "horizontal" ? "w-full flex-row items-start" : "flex-col gap-3",
          orientation === "vertical" && density === "compact" && "gap-2",
          orientation === "vertical" && variant === "rail" && "gap-1.5",
          orientation === "vertical" && markerOnly && "items-center gap-1"
        )}
        data-slot="stepper-list"
      >
        {steps.map((step, index) => {
          const status = resolveStepStatus(step, index, activeIndex);

          return (
            <MetronicStepperItem
              interactive={interactive}
              isLast={index === steps.length - 1}
              key={step.id}
              onSelect={onStepSelect}
              orientation={orientation}
              size={size}
              variant={variant}
              density={density}
              labelVisibility={labelVisibility}
              markerOnly={markerOnly}
              showDescriptions={showDescriptions}
              status={status}
              step={step}
              stepNumber={index + 1}
            />
          );
        })}
      </ol>
    </nav>
  );
}

export type MetronicStepperItemProps = Omit<ComponentPropsWithoutRef<"li">, "onSelect"> & {
  step: MetronicStepperStep;
  stepNumber?: number;
  status?: MetronicStepperStatus;
  orientation?: MetronicStepperOrientation;
  size?: MetronicStepperSize;
  variant?: MetronicStepperVariant;
  density?: MetronicStepperDensity;
  labelVisibility?: MetronicStepperLabelVisibility;
  markerOnly?: boolean;
  showDescriptions?: boolean;
  interactive?: boolean;
  isLast?: boolean;
  onSelect?: (step: MetronicStepperStep) => void;
};

export function MetronicStepperItem({
  className,
  interactive = false,
  isLast = false,
  onSelect,
  orientation = "horizontal",
  size = "md",
  variant = "default",
  density = "default",
  labelVisibility = "visible",
  markerOnly = false,
  showDescriptions = true,
  status = "incomplete",
  step,
  stepNumber,
  ...props
}: MetronicStepperItemProps) {
  const label = step.ariaLabel ?? textFromReactNode(step.title);
  const showText = labelVisibility !== "hidden";
  const itemBody = (
    <>
      <MetronicStepperIndicator size={size} status={status} stepNumber={stepNumber} />
      {showText ? (
        <span className={cn("min-w-0", variant === "rail" && !markerOnly && "pt-0.5", labelVisibility === "sr-only" && "sr-only")}>
          <MetronicStepperTitle density={density} status={status}>{step.title}</MetronicStepperTitle>
          {showDescriptions && step.description ? (
            <MetronicStepperDescription density={density} status={status}>{step.description}</MetronicStepperDescription>
          ) : null}
        </span>
      ) : null}
    </>
  );

  return (
    <li
      className={cn(
        "group/step min-w-0",
        orientation === "horizontal" ? "flex flex-1 items-start gap-2 last:flex-none" : "flex items-start gap-3",
        orientation === "vertical" && density === "compact" && "gap-2",
        orientation === "vertical" && variant === "rail" && "gap-2",
        orientation === "vertical" && markerOnly && "flex-col items-center gap-1.5",
        className
      )}
      data-density={density}
      data-disabled={step.disabled || undefined}
      data-orientation={orientation}
      data-slot="stepper-item"
      data-state={status}
      data-variant={variant}
      {...props}
    >
      {interactive ? (
        <button
          aria-current={status === "current" ? "step" : undefined}
          aria-label={label}
          className={cn(
            "inline-flex min-w-0 items-start gap-2.5 rounded-md text-start outline-none transition-opacity focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:pointer-events-none disabled:opacity-50",
            orientation === "horizontal" ? "max-w-48" : markerOnly ? "w-auto" : "w-full",
            density === "compact" && "gap-2",
            variant === "rail" && "gap-2",
            markerOnly && "items-center justify-center gap-0"
          )}
          data-slot="stepper-trigger"
          data-state={status}
          disabled={step.disabled}
          onClick={() => onSelect?.(step)}
          type="button"
        >
          {itemBody}
        </button>
      ) : (
        <div
          aria-current={status === "current" ? "step" : undefined}
          aria-label={label}
          className={cn(
            "inline-flex min-w-0 items-start gap-2.5",
            orientation === "horizontal" ? "max-w-48" : markerOnly ? "w-auto" : "w-full",
            density === "compact" && "gap-2",
            variant === "rail" && "gap-2",
            markerOnly && "items-center justify-center gap-0"
          )}
          data-slot="stepper-trigger"
          data-state={status}
        >
          {itemBody}
        </div>
      )}
      {!isLast ? <MetronicStepperSeparator density={density} markerOnly={markerOnly} orientation={orientation} status={status} variant={variant} /> : null}
    </li>
  );
}

export type MetronicStepperIndicatorProps = ComponentPropsWithoutRef<"span"> & {
  status?: MetronicStepperStatus;
  stepNumber?: number;
  size?: MetronicStepperSize;
};

export function MetronicStepperIndicator({
  children,
  className,
  size = "md",
  status = "incomplete",
  stepNumber,
  ...props
}: MetronicStepperIndicatorProps) {
  return (
    <span
      className={cn(
        "flex shrink-0 items-center justify-center rounded-full text-sm font-semibold transition-colors",
        size === "xs" && "size-6 text-[10px] [&_svg]:size-3.5",
        size === "sm" && "size-7 text-xs",
        size === "md" && "size-8 text-sm",
        size === "lg" && "size-10 text-base",
        status === "complete" && "bg-green-500 text-white",
        status === "current" && "bg-primary text-primary-foreground",
        status === "error" && "bg-destructive text-destructive-foreground",
        status === "incomplete" && "bg-muted text-muted-foreground",
        className
      )}
      data-slot="stepper-indicator"
      data-state={status}
      {...props}
    >
      {children ?? defaultIndicator(status, stepNumber)}
    </span>
  );
}

export type MetronicStepperTitleProps = ComponentPropsWithoutRef<"span"> & {
  status?: MetronicStepperStatus;
  density?: MetronicStepperDensity;
};

export function MetronicStepperTitle({
  className,
  density = "default",
  status = "incomplete",
  ...props
}: MetronicStepperTitleProps) {
  return (
    <span
      className={cn(
        "block truncate text-sm font-medium leading-5 text-foreground",
        density === "compact" && "text-xs leading-4",
        status === "complete" && "opacity-70",
        status === "error" && "text-destructive",
        className
      )}
      data-slot="stepper-title"
      data-state={status}
      {...props}
    />
  );
}

export type MetronicStepperDescriptionProps = ComponentPropsWithoutRef<"span"> & {
  status?: MetronicStepperStatus;
  density?: MetronicStepperDensity;
};

export function MetronicStepperDescription({
  className,
  density = "default",
  status = "incomplete",
  ...props
}: MetronicStepperDescriptionProps) {
  return (
    <span
      className={cn(
        "block truncate text-xs leading-5 text-muted-foreground",
        density === "compact" && "text-[11px] leading-4",
        status === "complete" && "opacity-70",
        status === "error" && "text-destructive/80",
        className
      )}
      data-slot="stepper-description"
      data-state={status}
      {...props}
    />
  );
}

export type MetronicStepperSeparatorProps = ComponentPropsWithoutRef<"div"> & {
  orientation?: MetronicStepperOrientation;
  status?: MetronicStepperStatus;
  variant?: MetronicStepperVariant;
  density?: MetronicStepperDensity;
  markerOnly?: boolean;
};

export function MetronicStepperSeparator({
  className,
  density = "default",
  markerOnly = false,
  orientation = "horizontal",
  status = "incomplete",
  variant = "default",
  ...props
}: MetronicStepperSeparatorProps) {
  return (
    <div
      aria-hidden="true"
      className={cn(
        "rounded-full transition-colors",
        orientation === "horizontal" ? "mt-4 h-0.5 min-w-6 flex-1" : markerOnly ? "h-5 w-0.5" : "ms-4 h-8 w-0.5",
        orientation === "vertical" && density === "compact" && !markerOnly && "h-5",
        orientation === "vertical" && variant === "rail" && !markerOnly && "ms-3.5 h-4",
        status === "complete" ? "bg-primary" : "bg-muted",
        className
      )}
      data-density={density}
      data-orientation={orientation}
      data-slot="stepper-separator"
      data-state={status}
      data-variant={variant}
      {...props}
    />
  );
}

function resolveStepStatus(step: MetronicStepperStep, index: number, activeIndex: number): MetronicStepperStatus {
  if (step.status) {
    return step.status;
  }

  if (activeIndex < 0) {
    return index === 0 ? "current" : "incomplete";
  }

  if (index < activeIndex) {
    return "complete";
  }

  if (index === activeIndex) {
    return "current";
  }

  return "incomplete";
}

function defaultIndicator(status: MetronicStepperStatus, stepNumber?: number) {
  if (status === "complete") {
    return <Check aria-hidden="true" className="size-4" />;
  }

  if (status === "error") {
    return <AlertCircle aria-hidden="true" className="size-4" />;
  }

  return stepNumber ?? null;
}

function textFromReactNode(value: ReactNode): string | undefined {
  if (typeof value === "string" || typeof value === "number") {
    return String(value);
  }

  return undefined;
}
