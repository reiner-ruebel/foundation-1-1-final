import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { Card } from "../components/Card";
import { PageHeader } from "../components/PageHeader";
import { StatusBadge } from "../components/StatusBadge";
import type { PermissionRequirement } from "../auth/permissionModel";
import { useAuth } from "../auth/useAuth";
import { usePermissions } from "../auth/usePermissions";

type PermissionRouteGuardProps = {
  required?: PermissionRequirement | null;
  title?: string;
  description?: string;
  homePath?: string;
  children: ReactNode;
};

export function PermissionRouteGuard({
  required,
  title = "Not allowed",
  description = "Your account is signed in, but it is not allowed to open this page.",
  homePath = "/app/home",
  children
}: PermissionRouteGuardProps) {
  const { user } = useAuth();
  const permissions = usePermissions();
  const result = permissions.evaluate(required);

  if (result.allowed) {
    return children;
  }

  return (
    <>
      <PageHeader
        eyebrow="Access"
        title={title}
        description={description}
        actions={<StatusBadge label="Restricted" severity="warning" />}
      />
      <Card title="Permission required" description={result.reason ?? "This page has an access requirement."}>
        <dl className="grid gap-3 text-sm sm:grid-cols-2">
          <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3">
            <dt className="text-xs font-medium uppercase text-[var(--foundation-color-text-subtle)]">Current user</dt>
            <dd className="mt-1 font-medium text-[var(--foundation-color-text)]">{user?.displayName || user?.userName || user?.email || "-"}</dd>
          </div>
          <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3">
            <dt className="text-xs font-medium uppercase text-[var(--foundation-color-text-subtle)]">Roles</dt>
            <dd className="mt-1 font-medium text-[var(--foundation-color-text)]">{user?.roles?.length ? user.roles.join(", ") : "-"}</dd>
          </div>
        </dl>
        <div className="mt-4">
          <Link
            className="inline-flex h-10 items-center justify-center rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] px-4 text-sm font-medium text-[var(--foundation-color-text)] transition hover:bg-[var(--foundation-color-surface-muted)] focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--foundation-color-border-strong)]"
            to={homePath}
          >
            Back to home
          </Link>
        </div>
      </Card>
    </>
  );
}
