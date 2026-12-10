import { createContext, useContext, type HTMLAttributes, type ReactNode } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { cn } from "../../lib/cn";

type CardVariant = "default" | "muted" | "accent";

const CardContext = createContext<{ variant: CardVariant }>({ variant: "default" });

function useCardContext() {
  return useContext(CardContext);
}

const cardVariants = cva("flex flex-col items-stretch rounded-xl text-card-foreground", {
  variants: {
    variant: {
      default: "border border-border bg-card shadow-xs",
      muted: "border border-border bg-muted/45",
      accent: "bg-muted p-1 shadow-xs"
    }
  },
  defaultVariants: {
    variant: "default"
  }
});

export type MetronicCardProps = HTMLAttributes<HTMLDivElement> &
  VariantProps<typeof cardVariants> & {
    clip?: boolean;
    fullHeight?: boolean;
  };

// Adapted from Metronic 9.4.13 card anatomy for Foundation contracts.
export function MetronicCard({
  className,
  variant,
  clip = false,
  fullHeight = false,
  ...props
}: MetronicCardProps) {
  return (
    <CardContext.Provider value={{ variant: (variant ?? "default") as CardVariant }}>
      <div
        className={cn(cardVariants({ variant }), fullHeight && "h-full", clip && "overflow-hidden", className)}
        data-slot="card"
        {...props}
      />
    </CardContext.Provider>
  );
}

export function MetronicCardHeader({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  const { variant } = useCardContext();

  return (
    <div
      className={cn(
        "flex min-h-14 flex-wrap items-start justify-between gap-3 px-5 py-4",
        variant !== "accent" && "border-b border-border",
        className
      )}
      data-slot="card-header"
      {...props}
    />
  );
}

export function MetronicCardHeading({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return <div className={cn("min-w-0 flex-1 space-y-1.5", className)} data-slot="card-heading" {...props} />;
}

export function MetronicCardTitle({ className, ...props }: HTMLAttributes<HTMLHeadingElement>) {
  return (
    <h3
      className={cn("text-base font-semibold leading-none tracking-normal text-card-foreground", className)}
      data-slot="card-title"
      {...props}
    />
  );
}

export function MetronicCardDescription({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return <div className={cn("text-sm leading-5 text-muted-foreground", className)} data-slot="card-description" {...props} />;
}

export function MetronicCardToolbar({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return <div className={cn("flex shrink-0 items-center gap-2.5 self-start pt-1", className)} data-slot="card-toolbar" {...props} />;
}

export type MetronicCardHeaderLayoutProps = Omit<HTMLAttributes<HTMLDivElement>, "title"> & {
  actions?: ReactNode;
  actionsClassName?: string;
  description?: ReactNode;
  descriptionClassName?: string;
  headingClassName?: string;
  icon?: ReactNode;
  iconClassName?: string;
  title: ReactNode;
  titleAccessory?: ReactNode;
  titleClassName?: string;
};

export function MetronicCardHeaderLayout({
  actions,
  actionsClassName,
  className,
  description,
  descriptionClassName,
  headingClassName,
  icon,
  iconClassName,
  title,
  titleAccessory,
  titleClassName,
  ...props
}: MetronicCardHeaderLayoutProps) {
  return (
    <MetronicCardHeader className={cn("flex-col flex-nowrap items-stretch gap-x-3 gap-y-1.5", className)} {...props}>
      <div className="flex min-w-0 flex-wrap items-start justify-between gap-x-3 gap-y-1" data-slot="card-header-layout-row">
        <MetronicCardHeading className={cn("min-w-0 flex-1 space-y-0", headingClassName)}>
          <MetronicCardTitle className={cn("flex min-w-0 items-center gap-2", titleClassName)}>
            {icon ? (
              <span
                className={cn("grid size-8 shrink-0 place-items-center rounded-md bg-primary/10 text-primary", iconClassName)}
                data-slot="card-header-layout-icon"
              >
                {icon}
              </span>
            ) : null}
            <span className="inline-flex min-w-0 items-center gap-2">
              <span className="min-w-0" data-slot="card-header-layout-title">
                {title}
              </span>
              {titleAccessory ? (
                <span className="inline-flex shrink-0 items-center" data-slot="card-header-layout-title-accessory">
                  {titleAccessory}
                </span>
              ) : null}
            </span>
          </MetronicCardTitle>
        </MetronicCardHeading>
        {actions ? (
          <MetronicCardToolbar className={cn("flex-wrap justify-end pt-0", actionsClassName)}>
            {actions}
          </MetronicCardToolbar>
        ) : null}
      </div>
      {description ? (
        <MetronicCardDescription className={cn("min-w-0 max-w-none", descriptionClassName)}>
          {description}
        </MetronicCardDescription>
      ) : null}
    </MetronicCardHeader>
  );
}

export function MetronicCardContent({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  const { variant } = useCardContext();

  return (
    <div
      className={cn("grow p-5", variant === "accent" && "rounded-t-xl bg-card [&:last-child]:rounded-b-xl", className)}
      data-slot="card-content"
      {...props}
    />
  );
}

export function MetronicCardTable({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  const { variant } = useCardContext();

  return (
    <div className={cn("grid grow", variant === "accent" && "rounded-xl bg-card", className)} data-slot="card-table" {...props} />
  );
}

export function MetronicCardFooter({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  const { variant } = useCardContext();

  return (
    <div
      className={cn(
        "flex min-h-14 items-center justify-between gap-3 px-5",
        variant === "accent" ? "mt-[2px] rounded-b-xl bg-card" : "border-t border-border",
        className
      )}
      data-slot="card-footer"
      {...props}
    />
  );
}
