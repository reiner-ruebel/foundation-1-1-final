import { createContext, useContext, type ComponentPropsWithoutRef } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { Tabs as TabsPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

type MetronicTabsVariant = "default" | "button" | "line";
type MetronicTabsSize = "xs" | "sm" | "md" | "lg";

type MetronicTabsContextValue = {
  variant: MetronicTabsVariant;
  size: MetronicTabsSize;
};

const MetronicTabsContext = createContext<MetronicTabsContextValue>({
  variant: "default",
  size: "md"
});

const tabsListVariants = cva("flex shrink-0 items-center", {
  variants: {
    variant: {
      default: "bg-accent",
      button: "",
      line: "border-b border-border"
    },
    shape: {
      default: "",
      pill: ""
    },
    size: {
      xs: "gap-1",
      sm: "gap-1.5",
      md: "gap-2",
      lg: "gap-2.5"
    }
  },
  compoundVariants: [
    { variant: "default", size: "xs", className: "p-1" },
    { variant: "default", size: "sm", className: "p-1" },
    { variant: "default", size: "md", className: "p-1" },
    { variant: "default", size: "lg", className: "p-1.5" },
    { variant: "default", shape: "default", size: "xs", className: "rounded-md" },
    { variant: "default", shape: "default", size: "sm", className: "rounded-md" },
    { variant: "default", shape: "default", size: "md", className: "rounded-lg" },
    { variant: "default", shape: "default", size: "lg", className: "rounded-lg" },
    { variant: "line", size: "xs", className: "gap-4" },
    { variant: "line", size: "sm", className: "gap-4" },
    { variant: "line", size: "md", className: "gap-8" },
    { variant: "line", size: "lg", className: "gap-9" },
    { shape: "pill", className: "rounded-full [&_[role=tab]]:rounded-full" }
  ],
  defaultVariants: {
    variant: "default",
    shape: "default",
    size: "md"
  }
});

const tabsTriggerVariants = cva(
  "inline-flex shrink-0 cursor-pointer items-center justify-center whitespace-nowrap font-medium text-muted-foreground ring-offset-background transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:pointer-events-none disabled:opacity-50 data-[disabled]:pointer-events-none data-[disabled]:opacity-50 [&_svg]:shrink-0 [&_svg]:text-muted-foreground hover:[&_svg]:text-primary data-[state=active]:[&_svg]:text-primary",
  {
    variants: {
      variant: {
        default:
          "hover:text-foreground data-[state=active]:bg-background data-[state=active]:text-foreground data-[state=active]:shadow-xs data-[state=active]:shadow-black/5",
        button:
          "rounded-lg text-accent-foreground hover:bg-accent hover:text-foreground data-[state=active]:bg-accent data-[state=active]:text-foreground",
        line:
          "border-b-2 border-transparent hover:text-primary data-[state=active]:border-primary data-[state=active]:text-primary"
      },
      size: {
        xs: "gap-1 text-xs [&_svg]:size-3.5",
        sm: "gap-1.5 text-xs [&_svg]:size-3.5",
        md: "gap-2 text-sm [&_svg]:size-4",
        lg: "gap-2.5 text-sm [&_svg]:size-5"
      }
    },
    compoundVariants: [
      { variant: "default", size: "xs", className: "rounded-sm px-2 py-1" },
      { variant: "default", size: "sm", className: "rounded-sm px-2.5 py-1.5" },
      { variant: "default", size: "md", className: "rounded-md px-3 py-1.5" },
      { variant: "default", size: "lg", className: "rounded-md px-4 py-2.5" },
      { variant: "button", size: "xs", className: "px-2 py-1.5" },
      { variant: "button", size: "sm", className: "px-2.5 py-2" },
      { variant: "button", size: "md", className: "px-3 py-2.5" },
      { variant: "button", size: "lg", className: "px-4 py-3" },
      { variant: "line", size: "xs", className: "py-1.5" },
      { variant: "line", size: "sm", className: "py-2" },
      { variant: "line", size: "md", className: "py-2.5" },
      { variant: "line", size: "lg", className: "py-3" }
    ],
    defaultVariants: {
      variant: "default",
      size: "md"
    }
  }
);

export type MetronicTabsProps = ComponentPropsWithoutRef<typeof TabsPrimitive.Root>;

export function MetronicTabs({ className, ...props }: MetronicTabsProps) {
  return <TabsPrimitive.Root className={cn("", className)} data-slot="tabs" {...props} />;
}

export type MetronicTabsListProps = ComponentPropsWithoutRef<typeof TabsPrimitive.List> &
  VariantProps<typeof tabsListVariants>;

export function MetronicTabsList({
  className,
  shape = "default",
  size = "md",
  variant = "default",
  ...props
}: MetronicTabsListProps) {
  return (
    <MetronicTabsContext.Provider
      value={{ size: (size ?? "md") as MetronicTabsSize, variant: (variant ?? "default") as MetronicTabsVariant }}
    >
      <TabsPrimitive.List
        className={cn(tabsListVariants({ shape, size, variant }), className)}
        data-slot="tabs-list"
        {...props}
      />
    </MetronicTabsContext.Provider>
  );
}

export type MetronicTabsTriggerProps = ComponentPropsWithoutRef<typeof TabsPrimitive.Trigger>;

export function MetronicTabsTrigger({ className, ...props }: MetronicTabsTriggerProps) {
  const { size, variant } = useContext(MetronicTabsContext);

  return (
    <TabsPrimitive.Trigger
      className={cn(tabsTriggerVariants({ size, variant }), className)}
      data-slot="tabs-trigger"
      {...props}
    />
  );
}

export type MetronicTabsContentProps = ComponentPropsWithoutRef<typeof TabsPrimitive.Content>;

export function MetronicTabsContent({ className, ...props }: MetronicTabsContentProps) {
  return (
    <TabsPrimitive.Content
      className={cn("mt-2.5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2", className)}
      data-slot="tabs-content"
      {...props}
    />
  );
}

export { tabsListVariants, tabsTriggerVariants };
