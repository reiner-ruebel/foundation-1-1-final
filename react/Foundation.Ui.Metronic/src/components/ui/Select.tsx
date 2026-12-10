import { createContext, isValidElement, useContext, useId, type ComponentPropsWithoutRef, type ReactNode } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { Check, ChevronDown, ChevronUp } from "lucide-react";
import { Select as SelectPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

type MetronicSelectIndicatorPosition = "left" | "right";

type MetronicSelectContextValue = {
  indicatorPosition: MetronicSelectIndicatorPosition;
  indicatorVisibility: boolean;
  indicator?: ReactNode;
};

const MetronicSelectContext = createContext<MetronicSelectContextValue>({
  indicatorPosition: "left",
  indicatorVisibility: true
});

const selectTriggerVariants = cva(
  "flex w-full items-center justify-between border border-input bg-background text-foreground shadow-xs shadow-black/5 outline-none transition-shadow data-[placeholder]:text-muted-foreground focus-visible:outline-none focus-visible:ring-1 disabled:cursor-not-allowed disabled:opacity-60 [&>span]:line-clamp-1",
  {
    variants: {
      size: {
        sm: "h-8 gap-1 rounded-md px-2.5 text-xs",
        md: "h-9 gap-1 rounded-md px-3 text-sm",
        lg: "h-10 gap-1.5 rounded-md px-4 text-sm"
      },
      focusVariant: {
        default: "focus-visible:border-[var(--foundation-color-focus-border,var(--ring))] focus-visible:ring-[var(--foundation-color-focus-ring,var(--ring))] aria-invalid:border-destructive/60 aria-invalid:ring-destructive/10",
        primary: "focus-visible:border-[var(--foundation-color-focus-border,var(--ring))] focus-visible:ring-[var(--foundation-color-focus-ring,var(--ring))] aria-invalid:border-destructive/60 aria-invalid:ring-destructive/10"
      }
    },
    defaultVariants: {
      focusVariant: "default",
      size: "md"
    }
  }
);

export type MetronicSelectProps = ComponentPropsWithoutRef<typeof SelectPrimitive.Root> & {
  indicatorPosition?: MetronicSelectIndicatorPosition;
  indicatorVisibility?: boolean;
  indicator?: ReactNode;
};

export function MetronicSelect({
  indicator,
  indicatorPosition = "left",
  indicatorVisibility = true,
  ...props
}: MetronicSelectProps) {
  return (
    <MetronicSelectContext.Provider value={{ indicator, indicatorPosition, indicatorVisibility }}>
      <SelectPrimitive.Root data-slot="select" {...props} />
    </MetronicSelectContext.Provider>
  );
}

export function MetronicSelectGroup(props: ComponentPropsWithoutRef<typeof SelectPrimitive.Group>) {
  return <SelectPrimitive.Group data-slot="select-group" {...props} />;
}

export function MetronicSelectValue(props: ComponentPropsWithoutRef<typeof SelectPrimitive.Value>) {
  return <SelectPrimitive.Value data-slot="select-value" {...props} />;
}

export type MetronicSelectTriggerProps = ComponentPropsWithoutRef<typeof SelectPrimitive.Trigger> &
  VariantProps<typeof selectTriggerVariants> & {
    invalid?: boolean;
  };

export function MetronicSelectTrigger({
  children,
  className,
  focusVariant,
  invalid = false,
  size,
  ...props
}: MetronicSelectTriggerProps) {
  return (
    <SelectPrimitive.Trigger
      aria-invalid={invalid || undefined}
      className={cn(selectTriggerVariants({ focusVariant, size }), className)}
      data-slot="select-trigger"
      {...props}
    >
      {children}
      <SelectPrimitive.Icon asChild>
        <ChevronDown aria-hidden="true" className="-me-0.5 size-4 opacity-60" />
      </SelectPrimitive.Icon>
    </SelectPrimitive.Trigger>
  );
}

export function MetronicSelectScrollUpButton({
  className,
  ...props
}: ComponentPropsWithoutRef<typeof SelectPrimitive.ScrollUpButton>) {
  return (
    <SelectPrimitive.ScrollUpButton
      className={cn("flex cursor-default items-center justify-center py-1", className)}
      data-slot="select-scroll-up-button"
      {...props}
    >
      <ChevronUp aria-hidden="true" className="size-4" />
    </SelectPrimitive.ScrollUpButton>
  );
}

export function MetronicSelectScrollDownButton({
  className,
  ...props
}: ComponentPropsWithoutRef<typeof SelectPrimitive.ScrollDownButton>) {
  return (
    <SelectPrimitive.ScrollDownButton
      className={cn("flex cursor-default items-center justify-center py-1", className)}
      data-slot="select-scroll-down-button"
      {...props}
    >
      <ChevronDown aria-hidden="true" className="size-4" />
    </SelectPrimitive.ScrollDownButton>
  );
}

export function MetronicSelectContent({
  children,
  className,
  position = "popper",
  ...props
}: ComponentPropsWithoutRef<typeof SelectPrimitive.Content>) {
  return (
    <SelectPrimitive.Portal>
      <SelectPrimitive.Content
        className={cn(
          "relative z-50 max-h-96 min-w-32 overflow-hidden rounded-md border border-border bg-popover text-popover-foreground shadow-md shadow-black/5 data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=closed]:zoom-out-95 data-[state=open]:animate-in data-[state=open]:fade-in-0 data-[state=open]:zoom-in-95 data-[side=bottom]:slide-in-from-top-2 data-[side=left]:slide-in-from-right-2 data-[side=right]:slide-in-from-left-2 data-[side=top]:slide-in-from-bottom-2",
          position === "popper" &&
            "data-[side=bottom]:translate-y-1.5 data-[side=left]:-translate-x-1.5 data-[side=right]:translate-x-1.5 data-[side=top]:-translate-y-1.5",
          className
        )}
        data-slot="select-content"
        position={position}
        {...props}
      >
        <MetronicSelectScrollUpButton />
        <SelectPrimitive.Viewport
          className={cn(
            "foundation-scroll-area p-1.5",
            position === "popper" && "h-[var(--radix-select-trigger-height)] w-full min-w-[var(--radix-select-trigger-width)]"
          )}
        >
          {children}
        </SelectPrimitive.Viewport>
        <MetronicSelectScrollDownButton />
      </SelectPrimitive.Content>
    </SelectPrimitive.Portal>
  );
}

export function MetronicSelectLabel({
  className,
  ...props
}: ComponentPropsWithoutRef<typeof SelectPrimitive.Label>) {
  return (
    <SelectPrimitive.Label
      className={cn("py-1.5 pe-2 ps-8 text-xs font-medium text-muted-foreground", className)}
      data-slot="select-label"
      {...props}
    />
  );
}

export function MetronicSelectItem({
  children,
  className,
  ...props
}: ComponentPropsWithoutRef<typeof SelectPrimitive.Item>) {
  const { indicator, indicatorPosition, indicatorVisibility } = useContext(MetronicSelectContext);

  return (
    <SelectPrimitive.Item
      className={cn(
        "relative flex w-full cursor-default select-none items-center rounded-sm py-1.5 text-sm text-foreground outline-none hover:bg-accent focus:bg-accent focus:text-accent-foreground data-[disabled]:pointer-events-none data-[disabled]:opacity-50",
        indicatorPosition === "left" ? "pe-2 ps-8" : "pe-8 ps-2",
        className
      )}
      data-slot="select-item"
      {...props}
    >
      {indicatorVisibility &&
        (indicator && isValidElement(indicator) ? (
          indicator
        ) : (
          <span
            className={cn(
              "absolute flex size-3.5 items-center justify-center",
              indicatorPosition === "left" ? "start-2" : "end-2"
            )}
          >
            <SelectPrimitive.ItemIndicator>
              <Check aria-hidden="true" className="size-4 text-primary" />
            </SelectPrimitive.ItemIndicator>
          </span>
        ))}
      <SelectPrimitive.ItemText>{children}</SelectPrimitive.ItemText>
    </SelectPrimitive.Item>
  );
}

export function MetronicSelectIndicator({
  children,
  className,
  ...props
}: ComponentPropsWithoutRef<typeof SelectPrimitive.ItemIndicator>) {
  const { indicatorPosition } = useContext(MetronicSelectContext);

  return (
    <span
      className={cn(
        "absolute top-1/2 flex -translate-y-1/2 items-center justify-center",
        indicatorPosition === "left" ? "start-2" : "end-2",
        className
      )}
      data-slot="select-indicator"
    >
      <SelectPrimitive.ItemIndicator {...props}>{children}</SelectPrimitive.ItemIndicator>
    </span>
  );
}

export function MetronicSelectSeparator({
  className,
  ...props
}: ComponentPropsWithoutRef<typeof SelectPrimitive.Separator>) {
  return (
    <SelectPrimitive.Separator
      className={cn("-mx-1.5 my-1.5 h-px bg-border", className)}
      data-slot="select-separator"
      {...props}
    />
  );
}

export type MetronicSelectOption = {
  value: string;
  label: ReactNode;
  disabled?: boolean;
};

export type MetronicSelectFieldProps = Omit<MetronicSelectProps, "children"> & {
  id?: string;
  label?: ReactNode;
  placeholder?: string;
  items: MetronicSelectOption[];
  helperText?: ReactNode;
  error?: ReactNode;
  invalid?: boolean;
  required?: boolean;
  focusVariant?: VariantProps<typeof selectTriggerVariants>["focusVariant"];
  size?: VariantProps<typeof selectTriggerVariants>["size"];
  className?: string;
  labelClassName?: string;
  triggerClassName?: string;
  contentClassName?: string;
  itemClassName?: string;
};

export function MetronicSelectField({
  className,
  contentClassName,
  error,
  focusVariant,
  helperText,
  id,
  invalid = false,
  itemClassName,
  items,
  label,
  labelClassName,
  placeholder,
  required,
  size,
  triggerClassName,
  ...props
}: MetronicSelectFieldProps) {
  const generatedId = useId();
  const fieldId = id ?? generatedId;
  const descriptionId = helperText || error ? `${fieldId}-description` : undefined;
  const isInvalid = invalid || Boolean(error);

  return (
    <div className={cn("grid gap-1.5", className)} data-slot="select-field">
      {label ? (
        <label className={cn("text-sm font-medium text-foreground", labelClassName)} htmlFor={fieldId}>
          {label}
          {required ? <span className="text-destructive"> *</span> : null}
        </label>
      ) : null}
      <MetronicSelect required={required} {...props}>
        <MetronicSelectTrigger
          aria-describedby={descriptionId}
          id={fieldId}
          invalid={isInvalid}
          focusVariant={focusVariant}
          size={size}
          className={triggerClassName}
        >
          <MetronicSelectValue placeholder={placeholder} />
        </MetronicSelectTrigger>
        <MetronicSelectContent className={contentClassName}>
          {items.map((item) => (
            <MetronicSelectItem className={itemClassName} disabled={item.disabled} key={item.value} value={item.value}>
              {item.label}
            </MetronicSelectItem>
          ))}
        </MetronicSelectContent>
      </MetronicSelect>
      {helperText || error ? (
        <p className={cn("text-xs text-muted-foreground", isInvalid && "text-destructive")} id={descriptionId}>
          {error ?? helperText}
        </p>
      ) : null}
    </div>
  );
}

export { selectTriggerVariants };
