import { useAuth } from "./useAuth";
import {
  canAccess,
  evaluatePermissionRequirement,
  getUserPermissionNames,
  hasPermission,
  hasRole,
  type PermissionRequirement
} from "./permissionModel";

export function usePermissions() {
  const { user } = useAuth();
  const roles = user?.roles ?? [];
  const permissions = getUserPermissionNames(user);

  return {
    user,
    roles,
    permissions,
    hasRole: (role: string) => hasRole(user, [role]),
    hasAnyRole: (requiredRoles: string[]) => requiredRoles.length === 0 || hasRole(user, requiredRoles),
    hasPermission: (permission: string) => hasPermission(user, [permission]),
    hasAnyPermission: (requiredPermissions: string[]) =>
      requiredPermissions.length === 0 || hasPermission(user, requiredPermissions),
    canAccess: (required?: PermissionRequirement | null) => canAccess(user, required),
    evaluate: (required?: PermissionRequirement | null) => evaluatePermissionRequirement(user, required)
  };
}
