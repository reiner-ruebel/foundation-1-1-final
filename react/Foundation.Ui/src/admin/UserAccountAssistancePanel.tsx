import type { ReactNode } from "react";
import { Alert } from "../components/Alert";
import { Button } from "../components/Button";
import { StatusBadge } from "../components/StatusBadge";
import { PermissionGate } from "../auth/PermissionGate";
import {
  adminStatusLabel,
  adminStatusSeverity,
  formatAdminNullable,
  joinLabels
} from "./adminFormatters";
import type {
  FoundationAdminAccountAssistanceAction,
  FoundationAdminAccountAssistanceConfig,
  FoundationAdminUserItem
} from "./types";

type UserAccountAssistancePanelProps = {
  user: FoundationAdminUserItem;
  config: FoundationAdminAccountAssistanceConfig;
};

export function UserAccountAssistancePanel({ user, config }: UserAccountAssistancePanelProps) {
  return (
    <PermissionGate required={config.required}>
      <section aria-labelledby="account-assistance-title" className="grid gap-4">
        <div>
          <h3 id="account-assistance-title" className="text-sm font-semibold text-[var(--foundation-color-text)]">
            Account assistance
          </h3>
          <p className="mt-1 text-sm text-[var(--foundation-color-text-muted)]">
            Safe v0 planning surface for invitation, password, unlock, and access recovery actions.
          </p>
        </div>

        {config.note ? <Alert severity="info" title="Safe shell v0" message={config.note} /> : null}

        <div className="grid gap-3 sm:grid-cols-2">
          <SummaryItem label="Access status">
            <StatusBadge label={adminStatusLabel(user)} severity={adminStatusSeverity(user)} />
          </SummaryItem>
          <SummaryItem label="Two-factor">{formatAdminNullable(user.twoFactorEnabled)}</SummaryItem>
          <SummaryItem label="Roles">{joinLabels(user.roles)}</SummaryItem>
          <SummaryItem label="Companies">{companyLabels(user).join(", ") || "-"}</SummaryItem>
        </div>

        <div className="grid gap-3">
          <h4 className="text-xs font-semibold uppercase text-[var(--foundation-color-text-subtle)]">Available actions</h4>
          {config.actions.map((action) => (
            <div
              className="grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-neutral-border)] bg-[var(--foundation-color-surface-muted)] p-3 md:grid-cols-[minmax(0,1fr)_auto]"
              key={action.id}
            >
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-2">
                <p className="text-sm font-semibold text-[var(--foundation-color-text)]">{action.label}</p>
                  <StatusBadge label={action.statusLabel} severity={action.statusSeverity ?? "warning"} />
                </div>
                <p className="mt-1 text-sm text-[var(--foundation-color-text-muted)]">{action.description}</p>
                {action.disabledReason ? (
                  <p className="mt-2 text-xs text-[var(--foundation-color-text-subtle)]">{action.disabledReason}</p>
                ) : null}
              </div>
              <AccountAssistanceActionButton action={action} user={user} />
            </div>
          ))}
        </div>
      </section>
    </PermissionGate>
  );
}

function AccountAssistanceActionButton({
  action,
  user
}: {
  action: FoundationAdminAccountAssistanceAction;
  user: FoundationAdminUserItem;
}) {
  const isEnabled = Boolean(action.onSelect);
  const button = (
    <Button
      type="button"
      variant="secondary"
      size="sm"
      disabled={!isEnabled}
      title={isEnabled ? undefined : action.disabledReason}
      onClick={isEnabled ? () => action.onSelect?.(user) : undefined}
    >
      {action.actionLabel ?? (isEnabled ? action.label : "Deferred")}
    </Button>
  );

  if (!action.required) {
    return button;
  }

  return (
    <PermissionGate
      required={action.required}
      behavior="disable"
      disabledReason={action.permissionDeniedReason ?? action.disabledReason ?? "Requires permission for this action."}
    >
      {button}
    </PermissionGate>
  );
}

function SummaryItem({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-neutral-border)] bg-[var(--foundation-color-surface-muted)] p-3">
      <p className="text-xs font-semibold uppercase text-[var(--foundation-color-text-subtle)]">{label}</p>
      <div className="mt-1 break-words text-sm text-[var(--foundation-color-text)]">{children}</div>
    </div>
  );
}

function companyLabels(user: FoundationAdminUserItem) {
  return (
    user.companies
      ?.map((company) => company.displayName || company.name || company.id || "")
      .filter(Boolean) ?? []
  );
}
