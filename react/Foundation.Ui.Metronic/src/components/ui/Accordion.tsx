import { createContext, useContext, type ComponentPropsWithoutRef } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { ChevronDown, Plus } from "lucide-react";
import { Accordion as AccordionPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

type MetronicAccordionVariant = "default" | "outline" | "solid";
type MetronicAccordionIndicator = "arrow" | "plus" | "none";

type MetronicAccordionContextValue = {
  variant: MetronicAccordionVariant;
  indicator: MetronicAccordionIndicator;
};

const MetronicAccordionContext = createContext<MetronicAccordionContextValue>({
  variant: "default",
  indicator: "arrow"
});

const accordionRootVariants = cva("", {
  variants: {
    variant: {
      default: "",
      outline: "space-y-2",
      solid: "space-y-2"
    }
  },
  defaultVariants: {
    variant: "default"
  }
});

const accordionItemVariants = cva("", {
  variants: {
    variant: {
      default: "border-b border-border",
      outline: "rounded-lg border border-border px-4",
      solid: "rounded-lg bg-accent/70 px-4"
    }
  },
  defaultVariants: {
    variant: "default"
  }
});

const accordionTriggerVariants = cva(
  "flex flex-1 cursor-pointer items-center justify-between gap-2.5 py-4 text-left font-medium text-foreground transition-all focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:pointer-events-none disabled:opacity-50 [&[data-state=open]>svg]:rotate-180",
  {
    variants: {
      indicator: {
        arrow: "",
        plus: "[&>svg>path:last-child]:origin-center [&>svg>path:last-child]:transition-all [&>svg>path:last-child]:duration-200 [&[data-state=open]>svg>path:last-child]:rotate-90 [&[data-state=open]>svg>path:last-child]:opacity-0",
        none: ""
      }
    },
    defaultVariants: {
      indicator: "arrow"
    }
  }
);

const accordionContentVariants = cva(
  "overflow-hidden text-sm text-muted-foreground transition-all data-[state=closed]:animate-accordion-up data-[state=open]:animate-accordion-down"
);

export type MetronicAccordionProps = ComponentPropsWithoutRef<typeof AccordionPrimitive.Root> &
  VariantProps<typeof accordionRootVariants> & {
    indicator?: MetronicAccordionIndicator;
  };

export function MetronicAccordion({
  children,
  className,
  indicator = "arrow",
  variant = "default",
  ...props
}: MetronicAccordionProps) {
  return (
    <MetronicAccordionContext.Provider
      value={{
        indicator: (indicator ?? "arrow") as MetronicAccordionIndicator,
        variant: (variant ?? "default") as MetronicAccordionVariant
      }}
    >
      <AccordionPrimitive.Root
        className={cn(accordionRootVariants({ variant }), className)}
        data-slot="accordion"
        {...props}
      >
        {children}
      </AccordionPrimitive.Root>
    </MetronicAccordionContext.Provider>
  );
}

export type MetronicAccordionItemProps = ComponentPropsWithoutRef<typeof AccordionPrimitive.Item>;

export function MetronicAccordionItem({ className, ...props }: MetronicAccordionItemProps) {
  const { variant } = useContext(MetronicAccordionContext);

  return (
    <AccordionPrimitive.Item
      className={cn(accordionItemVariants({ variant }), className)}
      data-slot="accordion-item"
      {...props}
    />
  );
}

export type MetronicAccordionTriggerProps = ComponentPropsWithoutRef<typeof AccordionPrimitive.Trigger>;

export function MetronicAccordionTrigger({ children, className, ...props }: MetronicAccordionTriggerProps) {
  const { indicator } = useContext(MetronicAccordionContext);

  return (
    <AccordionPrimitive.Header className="flex">
      <AccordionPrimitive.Trigger
        className={cn(accordionTriggerVariants({ indicator }), className)}
        data-slot="accordion-trigger"
        {...props}
      >
        {children}
        {indicator === "plus" ? <Plus aria-hidden="true" className="size-4 shrink-0 transition-transform duration-200" strokeWidth={1} /> : null}
        {indicator === "arrow" ? <ChevronDown aria-hidden="true" className="size-4 shrink-0 transition-transform duration-200" strokeWidth={1} /> : null}
      </AccordionPrimitive.Trigger>
    </AccordionPrimitive.Header>
  );
}

export type MetronicAccordionContentProps = ComponentPropsWithoutRef<typeof AccordionPrimitive.Content> & {
  bodyClassName?: string;
};

export function MetronicAccordionContent({
  bodyClassName,
  children,
  className,
  ...props
}: MetronicAccordionContentProps) {
  return (
    <AccordionPrimitive.Content
      className={cn(accordionContentVariants(), className)}
      data-slot="accordion-content"
      {...props}
    >
      <div className={cn("pb-5 pt-0", bodyClassName)}>{children}</div>
    </AccordionPrimitive.Content>
  );
}

export { accordionContentVariants, accordionItemVariants, accordionRootVariants, accordionTriggerVariants };
