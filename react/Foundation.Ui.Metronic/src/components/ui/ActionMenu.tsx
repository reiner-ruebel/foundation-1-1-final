import { createElement, isValidElement, type ComponentPropsWithoutRef, type ReactNode } from "react";
import { MoreHorizontal, type LucideIcon } from "lucide-react";
import { cn } from "../../lib/cn";
import { MetronicBadge, type MetronicBadgeProps } from "./Badge";
import { MetronicButton } from "./Button";
import {
  MetronicDropdownMenu,
  MetronicDropdownMenuContent,
  MetronicDropdownMenuGroup,
  MetronicDropdownMenuHeading,
  MetronicDropdownMenuItem,
  MetronicDropdownMenuLabel,
  MetronicDropdownMenuSeparator,
  MetronicDropdownMenuTrigger
} from "./DropdownMenu";

export type MetronicEntityActionDisabledKind = "disabled" | "permission" | "state";

export type MetronicEntityActionMenuAction = {
  badge?: ReactNode;
  badgeAppearance?: MetronicBadgeProps["appearance"];
  badgeVariant?: MetronicBadgeProps["variant"];
  closeOnSelect?: boolean;
  description?: ReactNode;
  destructive?: boolean;
  disabled?: boolean;
  disabledKind?: MetronicEntityActionDisabledKind;
  disabledReason?: ReactNode;
  icon?: LucideIcon | ReactNode;
  id: string;
  label: ReactNode;
  onSelect?: () => void;
  planned?: boolean;
  deferred?: boolean;
  warning?: boolean;
};

export type MetronicEntityActionMenuSeparator = {
  id?: string;
  type: "separator";
};

export type MetronicEntityActionMenuGroup = {
  destructive?: boolean;
  id: string;
  items: MetronicEntityActionMenuAction[];
  label?: ReactNode;
  type: "group";
};

export type MetronicEntityActionMenuItem =
  | MetronicEntityActionMenuAction
  | MetronicEntityActionMenuGroup
  | MetronicEntityActionMenuSeparator;

export type MetronicEntityActionMenuProps = ComponentPropsWithoutRef<typeof MetronicDropdownMenu> & {
  align?: ComponentPropsWithoutRef<typeof MetronicDropdownMenuContent>["align"];
  className?: string;
  compact?: boolean;
  contentClassName?: string;
  items: MetronicEntityActionMenuItem[];
  side?: ComponentPropsWithoutRef<typeof MetronicDropdownMenuContent>["side"];
  title?: ReactNode;
  titleSeparator?: boolean;
  trigger?: ReactNode;
  triggerClassName?: string;
  triggerLabel?: string;
};

export function MetronicEntityActionMenu({
  align = "end",
  className,
  compact = true,
  contentClassName,
  items,
  side,
  title,
  titleSeparator = false,
  trigger,
  triggerClassName,
  triggerLabel = "Open actions",
  ...props
}: MetronicEntityActionMenuProps) {
  return (
    <MetronicDropdownMenu {...props}>
      <MetronicDropdownMenuTrigger asChild>
        {trigger ? (
          trigger
        ) : (
          <MetronicButton
            aria-label={triggerLabel}
            className={triggerClassName}
            mode="icon"
            size={compact ? "sm" : "md"}
            type="button"
            variant="ghost"
          >
            <MoreHorizontal aria-hidden="true" />
          </MetronicButton>
        )}
      </MetronicDropdownMenuTrigger>
      <MetronicDropdownMenuContent
        align={align}
        className={cn(compact ? "w-72" : "w-80", className, contentClassName)}
        side={side}
      >
        {title ? (
          titleSeparator ? (
            <MetronicDropdownMenuHeading>{title}</MetronicDropdownMenuHeading>
          ) : (
            <MetronicDropdownMenuLabel className="font-semibold">{title}</MetronicDropdownMenuLabel>
          )
        ) : null}
        {items.map((item, index) => renderActionMenuItem(item, index, compact))}
      </MetronicDropdownMenuContent>
    </MetronicDropdownMenu>
  );
}

function renderActionMenuItem(item: MetronicEntityActionMenuItem, index: number, compact: boolean) {
  if ("type" in item && item.type === "separator") {
    return <MetronicDropdownMenuSeparator key={item.id ?? `separator-${index}`} />;
  }

  if ("type" in item && item.type === "group") {
    return (
      <MetronicDropdownMenuGroup key={item.id}>
        {item.label ? (
          <MetronicDropdownMenuLabel className={cn(item.destructive && "text-destructive")}>{item.label}</MetronicDropdownMenuLabel>
        ) : null}
        {item.items.map((action) => renderAction(action, compact, item.destructive))}
      </MetronicDropdownMenuGroup>
    );
  }

  return renderAction(item, compact);
}

function renderAction(action: MetronicEntityActionMenuAction, compact: boolean, groupDestructive = false) {
  const disabled = action.disabled || Boolean(action.disabledReason);
  const badge = action.badge ?? (action.planned ? "Planned" : action.deferred ? "Deferred" : null);
  const badgeVariant = action.badgeVariant ?? (action.planned || action.deferred ? "warning" : "secondary");
  const supportingText = action.disabledReason ?? action.description;
  const destructive = action.destructive || groupDestructive;

  return (
    <MetronicDropdownMenuItem
      disabled={disabled}
      key={action.id}
      onSelect={(event) => {
        if (disabled) {
          event.preventDefault();
          return;
        }

        if (action.closeOnSelect === false) {
          event.preventDefault();
        }

        action.onSelect?.();
      }}
      variant={destructive ? "destructive" : action.warning ? "warning" : undefined}
      data-action-tone={destructive ? "destructive" : action.warning ? "warning" : "default"}
      data-disabled-kind={disabled ? action.disabledKind ?? "disabled" : undefined}
    >
      {renderIcon(action.icon)}
      <span className={cn("flex min-w-0 flex-1 flex-col", compact ? "gap-0.5" : "gap-1")}>
        <span className="flex min-w-0 items-center gap-2">
          <span className="min-w-0 truncate">{action.label}</span>
          {badge ? (
            <MetronicBadge
              appearance={action.badgeAppearance ?? "light"}
              className="ms-auto shrink-0"
              size="sm"
              variant={badgeVariant}
            >
              {badge}
            </MetronicBadge>
          ) : null}
        </span>
        {supportingText ? (
          <span className={cn("text-xs leading-4", disabled ? "text-muted-foreground" : "text-muted-foreground")}>
            {supportingText}
          </span>
        ) : null}
      </span>
    </MetronicDropdownMenuItem>
  );
}

function renderIcon(icon: MetronicEntityActionMenuAction["icon"]) {
  if (!icon) {
    return null;
  }

  if (isValidElement(icon)) {
    return icon;
  }

  if (typeof icon === "function" || (typeof icon === "object" && icon !== null && "$$typeof" in icon)) {
    return createElement(icon as LucideIcon, { "aria-hidden": true });
  }

  return <span aria-hidden="true">{icon}</span>;
}
