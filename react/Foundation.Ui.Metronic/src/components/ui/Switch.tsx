import { useId, type ComponentPropsWithoutRef, type ReactNode } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { Switch as SwitchPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

const switchVariants = cva(
  "peer inline-flex shrink-0 cursor-pointer items-center rounded-full bg-input transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background disabled:cursor-not-allowed disabled:opacity-50 aria-invalid:border aria-invalid:border-destructive/60 aria-invalid:ring-destructive/10 data-[state=checked]:bg-primary",
  {
    variants: {
      size: {
        sm: "h-5 w-8",
        md: "h-6 w-10",
        lg: "h-8 w-14",
        xl: "h-9 w-16"
      },
      shape: {
        pill: "rounded-full",
        square: "rounded-md"
      }
    },
    defaultVariants: {
      size: "md",
      shape: "pill"
    }
  }
);

const switchThumbVariants = cva(
  "pointer-events-none block h-[calc(100%-4px)] w-1/2 translate-x-[2px] bg-white shadow-lg ring-0 transition-transform data-[state=checked]:translate-x-[calc(100%-2px)] rtl:data-[state=checked]:-translate-x-[calc(100%-2px)] rtl:data-[state=unchecked]:-translate-x-[2px]",
  {
    variants: {
      shape: {
        pill: "rounded-full",
        square: "rounded-md"
      }
    },
    defaultVariants: {
      shape: "pill"
    }
  }
);

export type MetronicSwitchProps = ComponentPropsWithoutRef<typeof SwitchPrimitive.Root> &
  VariantProps<typeof switchVariants> & {
    invalid?: boolean;
    thumbClassName?: string;
  };

export function MetronicSwitch({
  className,
  invalid = false,
  shape,
  size,
  thumbClassName,
  ...props
}: MetronicSwitchProps) {
  return (
    <SwitchPrimitive.Root
      aria-invalid={invalid || undefined}
      className={cn(switchVariants({ shape, size }), className)}
      data-slot="switch"
      {...props}
    >
      <SwitchPrimitive.Thumb className={cn(switchThumbVariants({ shape }), thumbClassName)} />
    </SwitchPrimitive.Root>
  );
}

export type MetronicSwitchFieldProps = Omit<MetronicSwitchProps, "className"> & {
  label: ReactNode;
  description?: ReactNode;
  error?: ReactNode;
  className?: string;
  switchClassName?: string;
  labelClassName?: string;
};

export function MetronicSwitchField({
  className,
  description,
  error,
  id,
  invalid = false,
  label,
  labelClassName,
  required,
  switchClassName,
  ...props
}: MetronicSwitchFieldProps) {
  const generatedId = useId();
  const fieldId = id ?? generatedId;
  const descriptionId = description ? `${fieldId}-description` : undefined;
  const errorId = error ? `${fieldId}-error` : undefined;
  const describedBy = [descriptionId, errorId].filter(Boolean).join(" ") || undefined;
  const isInvalid = invalid || Boolean(error);

  return (
    <div className={cn("flex items-start gap-2.5", className)} data-slot="switch-field">
      <MetronicSwitch
        aria-describedby={describedBy}
        className={switchClassName}
        id={fieldId}
        invalid={isInvalid}
        required={required}
        {...props}
      />
      <div className="grid gap-1">
        <label className={cn("text-sm font-medium leading-5 text-foreground", labelClassName)} htmlFor={fieldId}>
          {label}
          {required ? <span className="text-destructive"> *</span> : null}
        </label>
        {description ? (
          <p className="text-xs leading-5 text-muted-foreground" id={descriptionId}>
            {description}
          </p>
        ) : null}
        {error ? (
          <p className="text-xs leading-5 text-destructive" id={errorId}>
            {error}
          </p>
        ) : null}
      </div>
    </div>
  );
}

export { switchThumbVariants, switchVariants };
