import type { ComponentPropsWithoutRef } from "react";
import { cn } from "../../lib/cn";

export function MetronicSkeleton({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return <div className={cn("animate-pulse rounded-md bg-muted", className)} data-slot="skeleton" {...props} />;
}
