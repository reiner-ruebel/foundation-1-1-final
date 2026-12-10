import { cloneElement, isValidElement, type ReactElement, type ReactNode } from "react";
import type { PermissionRequirement } from "./permissionModel";
import { usePermissions } from "./usePermissions";

type PermissionGateProps = {
  required?: PermissionRequirement | null;
  roles?: string[];
  behavior?: "hide" | "disable";
  disabledReason?: string;
  fallback?: ReactNode;
  children: ReactNode;
};

export function PermissionGate({
  required,
  roles = [],
  behavior = "hide",
  disabledReason,
  fallback = null,
  children
}: PermissionGateProps) {
  const permissions = usePermissions();
  const effectiveRequirement = required ?? (roles.length ? { mode: "role" as const, anyOf: roles } : undefined);
  const result = permissions.evaluate(effectiveRequirement);

  if (result.allowed) {
    return children;
  }

  if (fallback !== null) {
    return fallback;
  }

  if (behavior === "disable" && isValidElement(children)) {
    return cloneElement(children as ReactElement<{ disabled?: boolean; title?: string }>, {
      disabled: true,
      title: disabledReason ?? result.reason ?? "Not allowed"
    });
  }

  return null;
}
