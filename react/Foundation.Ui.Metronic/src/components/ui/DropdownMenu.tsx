import type { ComponentPropsWithoutRef, ReactNode } from "react";
import { Check, ChevronRight, Circle } from "lucide-react";
import { DropdownMenu as DropdownMenuPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

export function MetronicDropdownMenu(props: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Root>) {
  return <DropdownMenuPrimitive.Root data-slot="dropdown-menu" {...props} />;
}

export function MetronicDropdownMenuTrigger(props: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Trigger>) {
  return <DropdownMenuPrimitive.Trigger className="select-none" data-slot="dropdown-menu-trigger" {...props} />;
}

export function MetronicDropdownMenuPortal(props: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Portal>) {
  return <DropdownMenuPrimitive.Portal data-slot="dropdown-menu-portal" {...props} />;
}

export function MetronicDropdownMenuContent({
  className,
  sideOffset = 4,
  ...props
}: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Content>) {
  return (
    <DropdownMenuPrimitive.Portal>
      <DropdownMenuPrimitive.Content
        className={cn(
          "z-50 min-w-32 space-y-0.5 overflow-hidden rounded-md border border-border bg-popover p-2 text-popover-foreground shadow-md shadow-black/5 data-[state=open]:animate-in data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=open]:fade-in-0 data-[state=closed]:zoom-out-95 data-[state=open]:zoom-in-95",
          className
        )}
        data-slot="dropdown-menu-content"
        sideOffset={sideOffset}
        {...props}
      />
    </DropdownMenuPrimitive.Portal>
  );
}

export function MetronicDropdownMenuGroup(props: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Group>) {
  return <DropdownMenuPrimitive.Group data-slot="dropdown-menu-group" {...props} />;
}

export function MetronicDropdownMenuItem({
  className,
  inset,
  variant,
  ...props
}: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Item> & {
  inset?: boolean;
  variant?: "destructive" | "warning";
}) {
  return (
    <DropdownMenuPrimitive.Item
      className={cn(
        "relative flex cursor-default select-none items-center gap-2 rounded-md px-2 py-1.5 text-sm text-foreground outline-none transition-colors focus:bg-accent focus:text-accent-foreground data-[active=true]:bg-accent data-[disabled]:pointer-events-none data-[disabled]:opacity-50 [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*=size-])]:size-4",
        inset && "ps-8",
        variant === "destructive" && "text-destructive focus:bg-destructive/5 focus:text-destructive",
        variant === "warning" &&
          "text-amber-700 focus:bg-amber-50 focus:text-amber-800 dark:text-amber-300 dark:focus:bg-amber-950 dark:focus:text-amber-200",
        className
      )}
      data-slot="dropdown-menu-item"
      {...props}
    />
  );
}

export type MetronicDropdownMenuClearFilterItemProps = Omit<
  ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Item>,
  "children"
> & {
  children?: ReactNode;
  filterLabel: string;
};

export function MetronicDropdownMenuClearFilterItem({
  children,
  className,
  filterLabel,
  ...props
}: MetronicDropdownMenuClearFilterItemProps) {
  return (
    <MetronicDropdownMenuItem
      className={cn("justify-center font-medium text-primary focus:text-primary", className)}
      data-slot="dropdown-menu-clear-filter-item"
      {...props}
    >
      {children ?? `Clear ${formatFilterClearLabel(filterLabel)} filter`}
    </MetronicDropdownMenuItem>
  );
}

export function MetronicDropdownMenuLabel({
  className,
  inset,
  ...props
}: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Label> & {
  inset?: boolean;
}) {
  return (
    <DropdownMenuPrimitive.Label
      className={cn("px-2 py-1.5 text-xs font-medium text-muted-foreground", inset && "ps-8", className)}
      data-slot="dropdown-menu-label"
      {...props}
    />
  );
}

export function MetronicDropdownMenuHeading({
  className,
  separatorClassName,
  ...props
}: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Label> & {
  separatorClassName?: string;
}) {
  return (
    <>
      <MetronicDropdownMenuLabel
        className={cn("text-sm font-semibold text-foreground", className)}
        data-slot="dropdown-menu-heading"
        {...props}
      />
      <MetronicDropdownMenuSeparator className={separatorClassName} />
    </>
  );
}

export function MetronicDropdownMenuSeparator({ className, ...props }: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Separator>) {
  return <DropdownMenuPrimitive.Separator className={cn("-mx-2 my-1.5 h-px bg-muted", className)} data-slot="dropdown-menu-separator" {...props} />;
}

export function MetronicDropdownMenuSub(props: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.Sub>) {
  return <DropdownMenuPrimitive.Sub data-slot="dropdown-menu-sub" {...props} />;
}

export function MetronicDropdownMenuSubTrigger({
  children,
  className,
  inset,
  ...props
}: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.SubTrigger> & {
  inset?: boolean;
}) {
  return (
    <DropdownMenuPrimitive.SubTrigger
      className={cn(
        "flex cursor-default select-none items-center gap-2 rounded-md px-2 py-1.5 text-sm outline-none focus:bg-accent focus:text-accent-foreground data-[state=open]:bg-accent data-[state=open]:text-accent-foreground data-[here=true]:bg-accent [&_svg]:shrink-0 [&_svg:not([class*=size-])]:size-4",
        inset && "ps-8",
        className
      )}
      data-slot="dropdown-menu-sub-trigger"
      {...props}
    >
      {children}
      <ChevronRight className="ms-auto size-3.5 rtl:rotate-180" data-slot="dropdown-menu-sub-trigger-indicator" />
    </DropdownMenuPrimitive.SubTrigger>
  );
}

export function MetronicDropdownMenuSubContent({ className, ...props }: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.SubContent>) {
  return (
    <DropdownMenuPrimitive.SubContent
      className={cn(
        "z-50 min-w-32 space-y-0.5 overflow-hidden rounded-md border border-border bg-popover p-2 text-popover-foreground shadow-md shadow-black/5 data-[state=open]:animate-in data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=open]:fade-in-0 data-[state=closed]:zoom-out-95 data-[state=open]:zoom-in-95",
        className
      )}
      data-slot="dropdown-menu-sub-content"
      {...props}
    />
  );
}

export function MetronicDropdownMenuCheckboxItem({
  children,
  className,
  checked,
  ...props
}: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.CheckboxItem>) {
  return (
    <DropdownMenuPrimitive.CheckboxItem
      checked={checked}
      className={cn("relative flex cursor-default select-none items-center rounded-md py-1.5 pe-2 ps-8 text-sm outline-none focus:bg-accent focus:text-accent-foreground", className)}
      data-slot="dropdown-menu-checkbox-item"
      {...props}
    >
      <span className="absolute start-2 flex size-3.5 items-center justify-center text-muted-foreground">
        <DropdownMenuPrimitive.ItemIndicator>
          <Check className="size-4 text-primary" />
        </DropdownMenuPrimitive.ItemIndicator>
      </span>
      {children}
    </DropdownMenuPrimitive.CheckboxItem>
  );
}

export function MetronicDropdownMenuRadioGroup(props: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.RadioGroup>) {
  return <DropdownMenuPrimitive.RadioGroup data-slot="dropdown-menu-radio-group" {...props} />;
}

export function MetronicDropdownMenuRadioItem({
  children,
  className,
  ...props
}: ComponentPropsWithoutRef<typeof DropdownMenuPrimitive.RadioItem>) {
  return (
    <DropdownMenuPrimitive.RadioItem
      className={cn("relative flex cursor-default select-none items-center rounded-md py-1.5 pe-2 ps-6 text-sm outline-none focus:bg-accent focus:text-accent-foreground", className)}
      data-slot="dropdown-menu-radio-item"
      {...props}
    >
      <span className="absolute start-1.5 flex size-3.5 items-center justify-center">
        <DropdownMenuPrimitive.ItemIndicator>
          <Circle className="size-1.5 fill-primary stroke-primary" />
        </DropdownMenuPrimitive.ItemIndicator>
      </span>
      {children}
    </DropdownMenuPrimitive.RadioItem>
  );
}

export function MetronicDropdownMenuShortcut({ className, ...props }: ComponentPropsWithoutRef<"span">) {
  return <span className={cn("ms-auto text-xs tracking-widest opacity-60", className)} data-slot="dropdown-menu-shortcut" {...props} />;
}

function formatFilterClearLabel(label: string) {
  return label.trim().toLocaleLowerCase();
}
