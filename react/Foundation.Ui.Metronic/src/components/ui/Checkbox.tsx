import { useId, type ComponentPropsWithoutRef, type ReactNode } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { Check, Minus } from "lucide-react";
import { Checkbox as CheckboxPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

const checkboxVariants = cva(
  "group peer shrink-0 rounded-md border border-input bg-background text-primary-foreground ring-offset-background transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60 aria-invalid:border-destructive/60 aria-invalid:ring-destructive/10 data-[state=checked]:border-primary data-[state=checked]:bg-primary data-[state=indeterminate]:border-primary data-[state=indeterminate]:bg-primary",
  {
    variants: {
      size: {
        sm: "size-4 [&_svg]:size-3",
        md: "size-5 [&_svg]:size-3.5",
        lg: "size-6 [&_svg]:size-4"
      }
    },
    defaultVariants: {
      size: "md"
    }
  }
);

export type MetronicCheckboxProps = ComponentPropsWithoutRef<typeof CheckboxPrimitive.Root> &
  VariantProps<typeof checkboxVariants> & {
    invalid?: boolean;
  };

export function MetronicCheckbox({
  className,
  invalid = false,
  size,
  ...props
}: MetronicCheckboxProps) {
  return (
    <CheckboxPrimitive.Root
      aria-invalid={invalid || undefined}
      className={cn(checkboxVariants({ size }), className)}
      data-slot="checkbox"
      {...props}
    >
      <CheckboxPrimitive.Indicator className="flex items-center justify-center text-current">
        <Check aria-hidden="true" className="group-data-[state=indeterminate]:hidden" />
        <Minus aria-hidden="true" className="hidden group-data-[state=indeterminate]:block" />
      </CheckboxPrimitive.Indicator>
    </CheckboxPrimitive.Root>
  );
}

export type MetronicCheckboxFieldProps = Omit<MetronicCheckboxProps, "className"> & {
  label: ReactNode;
  description?: ReactNode;
  error?: ReactNode;
  className?: string;
  checkboxClassName?: string;
  labelClassName?: string;
};

export function MetronicCheckboxField({
  checkboxClassName,
  className,
  description,
  error,
  id,
  invalid = false,
  label,
  labelClassName,
  required,
  ...props
}: MetronicCheckboxFieldProps) {
  const generatedId = useId();
  const fieldId = id ?? generatedId;
  const descriptionId = description || error ? `${fieldId}-description` : undefined;
  const isInvalid = invalid || Boolean(error);

  return (
    <div className={cn("flex items-start gap-2.5", className)} data-slot="checkbox-field">
      <MetronicCheckbox
        aria-describedby={descriptionId}
        className={checkboxClassName}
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
        {description || error ? (
          <p className={cn("text-xs leading-5 text-muted-foreground", isInvalid && "text-destructive")} id={descriptionId}>
            {error ?? description}
          </p>
        ) : null}
      </div>
    </div>
  );
}

export { checkboxVariants };
