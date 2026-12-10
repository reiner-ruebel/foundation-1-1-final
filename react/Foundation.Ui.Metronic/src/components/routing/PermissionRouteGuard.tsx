import {
  useAuth,
  usePermissions,
  type PermissionRequirement
} from "@corvendor/foundation-ui";
import { ShieldAlert } from "lucide-react";
import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import {
  MetronicAccordion,
  MetronicAccordionContent,
  MetronicAccordionItem,
  MetronicAccordionTrigger
} from "../ui/Accordion";
import { MetronicBadge } from "../ui/Badge";
import { MetronicButton } from "../ui/Button";
import {
  MetronicCard,
  MetronicCardContent,
  MetronicCardFooter,
  MetronicCardHeaderLayout
} from "../ui/Card";
import { MetronicPageHeading } from "../ui/PageHeading";

export type MetronicPermissionRouteGuardProps = {
  children: ReactNode;
  description?: ReactNode;
  diagnosticsRequired?: PermissionRequirement | null;
  homePath?: string;
  required?: PermissionRequirement | null;
  title?: ReactNode;
};

export type MetronicPermissionDeniedPageProps = {
  accessDetails?: {
    reason: string;
    roles: readonly string[];
  } | null;
  description?: ReactNode;
  homePath?: string;
  title?: ReactNode;
};

export type MetronicPermissionAccessDetailsProps = {
  reason: string;
  roles: readonly string[];
};

/**
 * Generic Metronic route guard. Hosts own route requirements and decide which
 * current subjects may inspect bounded authorization diagnostics.
 */
export function MetronicPermissionRouteGuard({
  children,
  description,
  diagnosticsRequired,
  homePath,
  required,
  title
}: MetronicPermissionRouteGuardProps) {
  const { user } = useAuth();
  const permissions = usePermissions();
  const result = permissions.evaluate(required);

  if (result.allowed) {
    return children;
  }

  const mayViewDiagnostics = diagnosticsRequired
    ? permissions.evaluate(diagnosticsRequired).allowed
    : false;

  return (
    <MetronicPermissionDeniedPage
      accessDetails={mayViewDiagnostics && result.reason
        ? { reason: describePermissionRequirement(required) ?? result.reason, roles: user?.roles ?? [] }
        : null}
      description={description}
      homePath={homePath}
      title={title}
    />
  );
}

/** Neutral presentation exported separately for visual and host-level tests. */
export function MetronicPermissionDeniedPage({
  accessDetails,
  description = "Your account is signed in, but it is not allowed to open this page.",
  homePath = "/app/home",
  title = "Not allowed"
}: MetronicPermissionDeniedPageProps) {
  return (
    <div className="grid gap-5" data-slot="permission-denied">
      <MetronicPageHeading
        actions={(
          <MetronicBadge appearance="light" variant="warning">
            Restricted
          </MetronicBadge>
        )}
        showSeparator
        subtitle={description}
        title={title}
      />

      <MetronicCard>
        <MetronicCardHeaderLayout
          description="This page is protected by an access policy."
          icon={<ShieldAlert aria-hidden="true" className="size-4" />}
          title="Permission required"
        />
        <MetronicCardContent className="grid gap-4">
          <p className="text-sm leading-6 text-muted-foreground">
            You do not have access to this page. Contact an administrator if you believe you need access.
          </p>

          {accessDetails ? (
            <MetronicAccordion collapsible type="single" variant="outline">
              <MetronicAccordionItem value="access-details">
                <MetronicAccordionTrigger>Access details</MetronicAccordionTrigger>
                <MetronicAccordionContent bodyClassName="pb-4">
                  <MetronicPermissionAccessDetails {...accessDetails} />
                </MetronicAccordionContent>
              </MetronicAccordionItem>
            </MetronicAccordion>
          ) : null}
        </MetronicCardContent>
        <MetronicCardFooter className="justify-start py-3">
          <MetronicButton asChild variant="outline">
            <Link to={homePath}>Back to home</Link>
          </MetronicButton>
        </MetronicCardFooter>
      </MetronicCard>
    </div>
  );
}

export function describePermissionRequirement(required?: PermissionRequirement | null): string | null {
  const description = describePermissionRequirementPart(required);
  return description ? `Requires ${description}.` : null;
}

function describePermissionRequirementPart(required?: PermissionRequirement | null): string | null {
  if (!required) return null;

  switch (required.mode) {
    case "authenticated":
      return "an authenticated account";
    case "role":
      return `one of these roles: ${required.anyOf.join(", ")}`;
    case "permission":
      return `one of these permissions: ${required.anyOf.join(", ")}`;
    case "all":
    case "any": {
      const descriptions = required.requirements
        .map((child) => describePermissionRequirementPart(child))
        .filter((childDescription): childDescription is string => Boolean(childDescription));
      if (!descriptions.length) return null;
      const qualifier = required.mode === "all" ? "all" : "any";
      const joiner = required.mode === "all" ? "; and " : "; or ";
      return `${qualifier} of: ${descriptions.join(joiner)}`;
    }
    default:
      return null;
  }
}

export function MetronicPermissionAccessDetails({
  reason,
  roles
}: MetronicPermissionAccessDetailsProps) {
  return (
    <dl className="grid gap-3 text-sm sm:grid-cols-2" data-slot="permission-access-details">
      <div>
        <dt className="font-medium text-foreground">Current roles</dt>
        <dd className="mt-1 break-words text-muted-foreground">
          {roles.length ? roles.join(", ") : "No roles assigned"}
        </dd>
      </div>
      <div>
        <dt className="font-medium text-foreground">Evaluated requirement</dt>
        <dd className="mt-1 break-words text-muted-foreground">{reason}</dd>
      </div>
    </dl>
  );
}
