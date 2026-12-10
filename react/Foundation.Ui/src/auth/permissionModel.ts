import type { CurrentUserDto } from "./authTypes";
import type { FoundationNavItem } from "../types/appManifest";

export type PermissionRequirement =
  | { mode: "authenticated" }
  | { mode: "role"; anyOf: string[] }
  | { mode: "permission"; anyOf: string[] }
  | { mode: "all"; requirements: PermissionRequirement[] }
  | { mode: "any"; requirements: PermissionRequirement[] };

export type PermissionEvaluationResult = {
  allowed: boolean;
  reason: string | null;
};

export function hasRole(user: CurrentUserDto | null | undefined, roles: string[]) {
  if (!user?.isAuthenticated || roles.length === 0) {
    return roles.length === 0 && Boolean(user?.isAuthenticated);
  }

  const currentRoles = toNormalizedSet(user.roles);
  return roles.some((role) => currentRoles.has(normalize(role)));
}

export function hasPermission(user: CurrentUserDto | null | undefined, permissions: string[]) {
  if (!user?.isAuthenticated || permissions.length === 0) {
    return permissions.length === 0 && Boolean(user?.isAuthenticated);
  }

  const currentPermissions = toNormalizedSet(getUserPermissionNames(user));
  return permissions.some((permission) => currentPermissions.has(normalize(permission)));
}

export function canAccess(user: CurrentUserDto | null | undefined, requirement?: PermissionRequirement | null) {
  return evaluatePermissionRequirement(user, requirement).allowed;
}

export function evaluatePermissionRequirement(
  user: CurrentUserDto | null | undefined,
  requirement?: PermissionRequirement | null
): PermissionEvaluationResult {
  if (!requirement) {
    return { allowed: true, reason: null };
  }

  if (!user?.isAuthenticated) {
    return { allowed: false, reason: "Sign in is required." };
  }

  switch (requirement.mode) {
    case "authenticated":
      return { allowed: true, reason: null };
    case "role":
      return hasRole(user, requirement.anyOf)
        ? { allowed: true, reason: null }
        : { allowed: false, reason: `Requires one of these roles: ${requirement.anyOf.join(", ")}.` };
    case "permission":
      return hasPermission(user, requirement.anyOf)
        ? { allowed: true, reason: null }
        : { allowed: false, reason: `Requires one of these permissions: ${requirement.anyOf.join(", ")}.` };
    case "all": {
      for (const child of requirement.requirements) {
        const result = evaluatePermissionRequirement(user, child);
        if (!result.allowed) {
          return result;
        }
      }

      return { allowed: true, reason: null };
    }
    case "any": {
      const results = requirement.requirements.map((child) => evaluatePermissionRequirement(user, child));
      if (results.some((result) => result.allowed)) {
        return { allowed: true, reason: null };
      }

      return { allowed: false, reason: results.find((result) => result.reason)?.reason ?? "Access is not allowed." };
    }
    default:
      return { allowed: false, reason: "Access requirement is not recognized." };
  }
}

// Navigation filtering is UI guidance only. Backend authorization remains authoritative.
export function filterNavItemsByAccess(items: FoundationNavItem[], user: CurrentUserDto | null | undefined) {
  return items
    .map((item) => filterNavItemByAccess(item, user))
    .filter((item): item is FoundationNavItem => Boolean(item));
}

export function getUserPermissionNames(user: CurrentUserDto | null | undefined) {
  return [...(user?.permissions ?? []), ...(user?.permissionNames ?? [])];
}

function filterNavItemByAccess(item: FoundationNavItem, user: CurrentUserDto | null | undefined): FoundationNavItem | null {
  const ownAllowed = canAccess(user, item.required);

  if (!ownAllowed) {
    return null;
  }

  const children = item.children
    ?.map((child) => filterNavItemByAccess(child, user))
    .filter((child): child is FoundationNavItem => Boolean(child));

  if (item.children?.length && !children?.length && !item.path) {
    return null;
  }

  return children ? { ...item, children } : item;
}

function toNormalizedSet(values: readonly string[] | null | undefined) {
  return new Set((values ?? []).map(normalize).filter(Boolean));
}

function normalize(value: string) {
  return value.trim().toLowerCase();
}

