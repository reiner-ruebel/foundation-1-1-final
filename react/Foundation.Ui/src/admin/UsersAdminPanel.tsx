import { Ban, Building2, KeyRound, LockOpen, MailPlus, Pencil, Plus, Power, PowerOff, Send, ShieldCheck, Trash2, Undo2 } from "lucide-react";
import { useEffect, useState, type FormEvent } from "react";
import { ApiError, getApiErrorMessage } from "../api/apiErrors";
import { PermissionGate } from "../auth/PermissionGate";
import { usePermissions } from "../auth/usePermissions";
import { Alert } from "../components/Alert";
import { BasicTable, type BasicTableColumn } from "../components/BasicTable";
import { Button } from "../components/Button";
import { Card } from "../components/Card";
import { EmptyState } from "../components/EmptyState";
import { LoadingState } from "../components/LoadingState";
import { Modal } from "../components/Modal";
import { PasswordInput } from "../components/PasswordInput";
import { SelectInput } from "../components/SelectInput";
import { StatusBadge } from "../components/StatusBadge";
import { TextInput } from "../components/TextInput";
import { useFoundationDateTime } from "../dateTime/FoundationDateTime";
import { AdminDetailPanel } from "./AdminDetailPanel";
import { AdminListControls } from "./AdminListControls";
import { AdminPagination } from "./AdminPagination";
import { UserAccountAssistancePanel } from "./UserAccountAssistancePanel";
import {
  adminStatusLabel,
  adminStatusSeverity,
  formatAdminDateTime,
  formatAdminNullable,
  joinLabels
} from "./adminFormatters";
import {
  formatAdminActionTraceBoolean,
  formatAdminActionTraceLabel,
  formatAdminActionTraceMutationKeys
} from "./adminActionTrace";
import type {
  FoundationAdminAccountAssistanceAction,
  FoundationAdminAccountAssistanceConfig,
  FoundationAdminCompanyAssignment,
  FoundationAdminCompanyItem,
  FoundationAdminPanelCommonProps,
  FoundationAdminRequireTwoFactorForUsersResult,
  FoundationAdminRoleItem,
  FoundationAdminUserCompanyAssignmentInput,
  FoundationAdminUserCompanyAssignmentPolicy,
  FoundationAdminUserCreateInput,
  FoundationAdminUserInviteInput,
  FoundationAdminUserItem,
  FoundationAdminUserLifecycleUpdateInput,
  FoundationAdminUserMutationConfig,
  FoundationAdminUserProfileUpdateInput,
  FoundationAdminUserRoleAssignmentInput,
  FoundationAdminUserTwoFactorPolicy
} from "./types";

type UsersAdminPanelProps = FoundationAdminPanelCommonProps<FoundationAdminUserItem> & {
  accountAssistance?: FoundationAdminAccountAssistanceConfig;
  mutations?: FoundationAdminUserMutationConfig;
  twoFactorPolicy?: FoundationAdminUserTwoFactorPolicy | null;
};

type UserFormField =
  | "userName"
  | "email"
  | "displayName"
  | "firstName"
  | "lastName"
  | "password"
  | "confirmPassword"
  | "concurrencyStamp"
  | "confirmation"
  | "roleNames"
  | "companyIds"
  | "defaultCompanyId"
  | "twoFactorRequired";

type UserFormErrors = Partial<Record<UserFormField | "form", string>>;

type MutationMode =
  | "create"
  | "invite"
  | "update"
  | "disable"
  | "enable"
  | "unlock"
  | "softDelete"
  | "restore"
  | "resetTwoFactor"
  | "requireTwoFactor"
  | "requireTwoFactorForAll"
  | "resendActivation"
  | "cancelInvitation"
  | "assignRoles"
  | "assignCompanies";

type UserLifecycleAction = "disable" | "enable" | "unlock" | "softDelete" | "restore" | "resetTwoFactor";
type UserInvitationAction = "resendActivation" | "cancelInvitation";

type UserLifecycleActionState = {
  mode: UserLifecycleAction;
  user: FoundationAdminUserItem;
};

type UserInvitationActionState = {
  mode: UserInvitationAction;
  user: FoundationAdminUserItem;
};

type RequireTwoFactorAllState = {
  confirmation: string;
  isSubmitting: boolean;
  result: FoundationAdminRequireTwoFactorForUsersResult | null;
  error?: string | null;
};

type RoleOption = {
  name: string;
  displayName: string;
  description?: string | null;
  isSystemRole?: boolean | null;
  isUnavailable?: boolean;
};

type CompanyOption = {
  id: string;
  name: string;
  displayName: string;
  externalCode?: string | null;
  isUnavailable?: boolean;
};

type CompanySelectionValue = {
  companyIds: string[];
  defaultCompanyId: string | null;
};

type MutationErrorState = {
  message: string;
  fieldErrors: UserFormErrors;
  isConflict: boolean;
};

type CreateFormValues = {
  userName: string;
  email: string;
  displayName: string;
  firstName: string;
  lastName: string;
  password: string;
  confirmPassword: string;
  isActive: boolean;
  twoFactorRequired: boolean;
};

type InviteFormValues = Omit<CreateFormValues, "password" | "confirmPassword" | "isActive">;

type EditFormValues = {
  email: string;
  displayName: string;
  firstName: string;
  lastName: string;
  isActive: boolean;
};

const defaultCreateValues: CreateFormValues = {
  userName: "",
  email: "",
  displayName: "",
  firstName: "",
  lastName: "",
  password: "",
  confirmPassword: "",
  isActive: false,
  twoFactorRequired: false
};

const defaultInviteValues: InviteFormValues = {
  userName: "",
  email: "",
  displayName: "",
  firstName: "",
  lastName: "",
  twoFactorRequired: false
};

const elevatedRoleNames = ["Admin", "Operator"];
const roleConfirmationPhrase = "UPDATE ROLES";
const requireTwoFactorAllPhrase = "REQUIRE 2FA FOR ALL";

const userLifecycleActionConfig = {
  disable: {
    phrase: "DISABLE USER",
    actionLabel: "Disable user",
    successMessage: "User disabled.",
    title: "Disable user",
    severity: "warning" as const,
    description: "Disabled users cannot sign in. This is not a delete, and it is recorded in the identity audit trail."
  },
  enable: {
    phrase: "ENABLE USER",
    actionLabel: "Enable user",
    successMessage: "User enabled.",
    title: "Enable user",
    severity: "info" as const,
    description: "Enabling a user allows sign-in again when other account requirements are satisfied."
  },
  unlock: {
    phrase: "UNLOCK ACCOUNT",
    actionLabel: "Unlock account",
    successMessage: "Account unlocked.",
    title: "Unlock account",
    severity: "info" as const,
    description:
      "Unlock clears the current lockout and failed sign-in count. It does not change the user's password, roles, companies, invitation state, active or deleted state, two-factor state, or sessions. After unlock, the user can attempt normal login. Separate password or two-factor recovery may still be required."
  },
  softDelete: {
    phrase: "DELETE USER",
    actionLabel: "Soft-delete user",
    successMessage: "User soft-deleted.",
    title: "Soft-delete user",
    severity: "warning" as const,
    description: "Soft-delete hides the user from normal admin lists and disables sign-in. This is not a hard delete."
  },
  restore: {
    phrase: "RESTORE USER",
    actionLabel: "Restore user",
    successMessage: "User restored.",
    title: "Restore user",
    severity: "info" as const,
    description: "Restoring a user makes the record visible again. It does not automatically reactivate a disabled user."
  },
  resetTwoFactor: {
    phrase: "RESET 2FA",
    actionLabel: "Reset 2FA",
    successMessage: "Two-factor setup reset.",
    title: "Reset two-factor setup",
    severity: "warning" as const,
    description: "This disables two-factor authentication and resets the authenticator key. No recovery secrets are shown."
  }
} satisfies Record<
  UserLifecycleAction,
  {
    phrase: string;
    actionLabel: string;
    successMessage: string;
    title: string;
    severity: "info" | "warning";
    description: string;
  }
>;

const userInvitationActionConfig = {
  resendActivation: {
    phrase: "RESEND ACTIVATION",
    actionLabel: "Resend activation",
    successMessage: "Activation message sent.",
    title: "Resend activation",
    severity: "info" as const,
    description: "A new activation message will be delivered through the configured delivery channel."
  },
  cancelInvitation: {
    phrase: "CANCEL INVITATION",
    actionLabel: "Cancel invitation",
    successMessage: "Invitation cancelled.",
    title: "Cancel invitation",
    severity: "warning" as const,
    description: "Cancelling an invitation prevents the pending activation from being completed."
  }
} satisfies Record<
  UserInvitationAction,
  {
    phrase: string;
    actionLabel: string;
    successMessage: string;
    title: string;
    severity: "info" | "warning";
    description: string;
  }
>;

export function UsersAdminPanel(props: UsersAdminPanelProps) {
  const dateTime = useFoundationDateTime();
  const {
    items,
    selectedItem,
    totalCount,
    skip,
    take,
    searchText,
    includeDeleted,
    isLoading,
    isForbidden,
    error,
    queryControls,
    sortField,
    sortDirection,
    onSearchTextChange,
    onIncludeDeletedChange,
    onRefresh,
    onSelect,
    onSortChange,
    onNextPage,
    onPreviousPage,
    accountAssistance,
    mutations,
    twoFactorPolicy
  } = props;

  const { user: currentUser } = usePermissions();
  const currentUserId = currentUser?.userId ?? null;
  const userActionMutationKeys = formatAdminActionTraceMutationKeys([
    ["create", mutations?.create],
    ["invite", mutations?.invite],
    ["update", mutations?.update],
    ["disable", mutations?.disable],
    ["enable", mutations?.enable],
    ["unlock", mutations?.unlock],
    ["softDelete", mutations?.softDelete],
    ["restore", mutations?.restore],
    ["resetTwoFactor", mutations?.resetTwoFactor],
    ["requireTwoFactor", mutations?.requireTwoFactor],
    ["requireTwoFactorForAll", mutations?.requireTwoFactorForAll],
    ["resendActivation", mutations?.resendActivation],
    ["cancelInvitation", mutations?.cancelInvitation],
    ["roleAssignment", mutations?.roleAssignment],
    ["companyAssignment", mutations?.companyAssignment]
  ]);
  const [isCreateOpen, setIsCreateOpen] = useState(false);
  const [isInviteOpen, setIsInviteOpen] = useState(false);
  const [editUser, setEditUser] = useState<FoundationAdminUserItem | null>(null);
  const [roleUser, setRoleUser] = useState<FoundationAdminUserItem | null>(null);
  const [companyUser, setCompanyUser] = useState<FoundationAdminUserItem | null>(null);
  const [pendingLifecycleAction, setPendingLifecycleAction] = useState<UserLifecycleActionState | null>(null);
  const [pendingInvitationAction, setPendingInvitationAction] = useState<UserInvitationActionState | null>(null);
  const [requireTwoFactorAll, setRequireTwoFactorAll] = useState<RequireTwoFactorAllState | null>(null);
  const [requiringTwoFactorUserId, setRequiringTwoFactorUserId] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const handleEdit = (user: FoundationAdminUserItem) => {
    setSuccessMessage(null);
    setActionError(null);
    onSelect(user);
    setEditUser(user);
  };

  const handleManageRoles = (user: FoundationAdminUserItem) => {
    setSuccessMessage(null);
    setActionError(null);
    onSelect(user);
    setRoleUser(user);
  };

  const handleManageCompanies = (user: FoundationAdminUserItem) => {
    setSuccessMessage(null);
    setActionError(null);
    onSelect(user);
    setCompanyUser(user);
  };

  const handleLifecycleAction = (mode: UserLifecycleAction, user: FoundationAdminUserItem) => {
    setSuccessMessage(null);
    setActionError(null);
    onSelect(user);
    setPendingLifecycleAction({ mode, user });
  };

  const handleInvitationAction = (mode: UserInvitationAction, user: FoundationAdminUserItem) => {
    setSuccessMessage(null);
    setActionError(null);
    onSelect(user);
    setPendingInvitationAction({ mode, user });
  };

  const handleRequireTwoFactor = async (user: FoundationAdminUserItem) => {
    if (!mutations?.requireTwoFactor) {
      return;
    }

    setSuccessMessage(null);
    setActionError(null);
    setRequiringTwoFactorUserId(user.id);
    onSelect(user);

    try {
      const updated = await mutations.requireTwoFactor.onSubmit(user);
      handleMutationSuccess(updated, "Two-factor requirement updated.");
    } catch (error) {
      setActionError(getApiErrorMessage(error));
    } finally {
      setRequiringTwoFactorUserId(null);
    }
  };

  const openRequireTwoFactorAll = () => {
    setSuccessMessage(null);
    setActionError(null);
    setRequireTwoFactorAll({ confirmation: "", isSubmitting: false, result: null, error: null });
  };

  const handleMutationSuccess = (user: FoundationAdminUserItem, message: string) => {
    setSuccessMessage(message);
    setEditUser(null);
    setRoleUser(null);
    setCompanyUser(null);
    setPendingLifecycleAction(null);
    setPendingInvitationAction(null);
    setRequireTwoFactorAll(null);
    setActionError(null);
    setIsCreateOpen(false);
    setIsInviteOpen(false);
    onSelect(user);
    onRefresh();
    mutations?.onSuccess?.(user);
  };

  const handleCommandSuccess = (message: string) => {
    setSuccessMessage(message);
    setPendingLifecycleAction(null);
    setPendingInvitationAction(null);
    setRequireTwoFactorAll(null);
    setActionError(null);
    onRefresh();
    mutations?.onSuccess?.(null);
  };

  const submitRequireTwoFactorAll = async () => {
    if (!mutations?.requireTwoFactorForAll || !requireTwoFactorAll) {
      return;
    }

    if (requireTwoFactorAll.confirmation.trim() !== requireTwoFactorAllPhrase) {
      setRequireTwoFactorAll((current) =>
        current ? { ...current, error: `Type ${requireTwoFactorAllPhrase} to confirm.` } : current
      );
      return;
    }

    setRequireTwoFactorAll((current) => current ? { ...current, isSubmitting: true } : current);
    setActionError(null);

    try {
      const result = await mutations.requireTwoFactorForAll.onSubmit();
      setRequireTwoFactorAll({ confirmation: requireTwoFactorAll.confirmation, isSubmitting: false, result, error: null });
      setSuccessMessage(formatRequireTwoFactorAllResult(result));
      onRefresh();
      mutations?.onSuccess?.(null);
    } catch (error) {
      setRequireTwoFactorAll((current) =>
        current ? { ...current, isSubmitting: false, error: getApiErrorMessage(error) } : current
      );
    }
  };

  const submitLifecycleAction = () => {
    if (!pendingLifecycleAction) {
      return Promise.resolve();
    }

    const { mode, user } = pendingLifecycleAction;
    switch (mode) {
      case "disable":
        return mutations?.disable?.onSubmit(user, toLifecycleUpdateInput(user, false)) ?? Promise.resolve();
      case "enable":
        return mutations?.enable?.onSubmit(user, toLifecycleUpdateInput(user, true)) ?? Promise.resolve();
      case "unlock":
        return mutations?.unlock?.onSubmit(user) ?? Promise.resolve();
      case "softDelete":
        return mutations?.softDelete?.onSubmit(user) ?? Promise.resolve();
      case "restore":
        return mutations?.restore?.onSubmit(user) ?? Promise.resolve();
      case "resetTwoFactor":
        return mutations?.resetTwoFactor?.onSubmit(user) ?? Promise.resolve();
    }
  };

  const handleLifecycleModalSuccess = (result: FoundationAdminUserItem | void) => {
    if (!pendingLifecycleAction) {
      return;
    }

    const { mode } = pendingLifecycleAction;
    const message = userLifecycleActionConfig[mode].successMessage;
    if (result) {
      handleMutationSuccess(result, message);
      return;
    }

    handleCommandSuccess(message);
  };

  const submitInvitationAction = () => {
    if (!pendingInvitationAction) {
      return Promise.resolve();
    }

    const { mode, user } = pendingInvitationAction;
    switch (mode) {
      case "resendActivation":
        return mutations?.resendActivation?.onSubmit(user) ?? Promise.resolve(user);
      case "cancelInvitation":
        return mutations?.cancelInvitation?.onSubmit(user) ?? Promise.resolve(user);
    }
  };

  const handleInvitationModalSuccess = (result: FoundationAdminUserItem | void) => {
    if (!pendingInvitationAction) {
      return;
    }

    const { mode } = pendingInvitationAction;
    const message = userInvitationActionConfig[mode].successMessage;
    if (result) {
      handleMutationSuccess(result, message);
      return;
    }

    handleCommandSuccess(message);
  };

  const renderRoleAssignmentButton = (user: FoundationAdminUserItem, label = "Manage roles") => {
    if (!mutations?.roleAssignment) {
      return null;
    }

    const isSelf = isSameId(user.id, currentUserId);
    const button = (
      <Button
        type="button"
        variant="secondary"
        size="sm"
        icon={<ShieldCheck className="h-4 w-4" />}
        disabled={isSelf}
        title={isSelf ? "Changing your own roles is disabled in this workflow." : undefined}
        onClick={() => handleManageRoles(user)}
      >
        {label}
      </Button>
    );

    if (isSelf) {
      return button;
    }

    return (
      <PermissionGate
        required={mutations.roleAssignment.required}
        behavior="disable"
        disabledReason="Requires permission to assign Foundation user roles."
      >
        {button}
      </PermissionGate>
    );
  };

  const renderCompanyAssignmentButton = (user: FoundationAdminUserItem, label = companyAssignmentActionLabel(mutations?.companyAssignment?.policy)) => {
    if (!mutations?.companyAssignment) {
      return null;
    }

    const isSelf = isSameId(user.id, currentUserId);
    const selfChangeDisabled = isSelf && !allowsSelfCompanyAssignment(mutations.companyAssignment.policy);
    const button = (
      <Button
        type="button"
        variant="secondary"
        size="sm"
        icon={<Building2 className="h-4 w-4" />}
        disabled={selfChangeDisabled}
        title={selfChangeDisabled ? "Changing your own company assignment is disabled in this workflow." : undefined}
        onClick={() => handleManageCompanies(user)}
      >
        {label}
      </Button>
    );

    if (selfChangeDisabled) {
      return button;
    }

    return (
      <PermissionGate
        required={mutations.companyAssignment.required}
        behavior="disable"
        disabledReason="Requires permission to assign Foundation user companies."
      >
        {button}
      </PermissionGate>
    );
  };

  const renderRequireTwoFactorButton = (user: FoundationAdminUserItem, label = "Require 2FA") => {
    if (!mutations?.requireTwoFactor || user.twoFactorRequired || user.isDeleted) {
      return null;
    }

    return (
      <PermissionGate
        required={mutations.requireTwoFactor.required}
        behavior="disable"
        disabledReason="Requires permission to require Foundation user two-factor enrollment."
      >
        <Button
          type="button"
          variant="secondary"
          size="sm"
          icon={<ShieldCheck className="h-4 w-4" />}
          isLoading={requiringTwoFactorUserId === user.id}
          onClick={() => void handleRequireTwoFactor(user)}
        >
          {label}
        </Button>
      </PermissionGate>
    );
  };

  const renderUserLifecycleRowButtons = (user: FoundationAdminUserItem) => {
    const trace = getUserActionTrace(user, currentUserId, mutations);
    const { isSelf, isDeleted, isActive, isLocked, isPendingInvitation } = trace;
    const selfProtectedTitle = "Changing your own account lifecycle is disabled in this workflow.";

    return (
      <>
        {mutations?.disable && !isDeleted && isActive ? (
          <PermissionGate
            required={mutations.disable.required}
            behavior="disable"
            disabledReason="Requires permission to update Foundation users."
          >
            <Button
              type="button"
              variant="danger"
              size="sm"
              icon={<PowerOff className="h-4 w-4" />}
              disabled={isSelf}
              title={isSelf ? selfProtectedTitle : undefined}
              onClick={() => handleLifecycleAction("disable", user)}
            >
              Disable
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.enable && !isDeleted && !isActive && !isPendingInvitation ? (
          <PermissionGate
            required={mutations.enable.required}
            behavior="disable"
            disabledReason="Requires permission to update Foundation users."
          >
            <Button
              type="button"
              variant="secondary"
              size="sm"
              icon={<Power className="h-4 w-4" />}
              onClick={() => handleLifecycleAction("enable", user)}
            >
              Enable
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.unlock && !isDeleted && isLocked ? (
          <PermissionGate
            required={mutations.unlock.required}
            behavior="disable"
            disabledReason="Requires permission to unlock Foundation users."
          >
            <Button
              type="button"
              variant="secondary"
              size="sm"
              icon={<LockOpen className="h-4 w-4" />}
              onClick={() => handleLifecycleAction("unlock", user)}
            >
              Unlock
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.softDelete && !isDeleted ? (
          <PermissionGate
            required={mutations.softDelete.required}
            behavior="disable"
            disabledReason="Requires permission to soft-delete Foundation users."
          >
            <Button
              type="button"
              variant="danger"
              size="sm"
              icon={<Trash2 className="h-4 w-4" />}
              disabled={isSelf}
              title={isSelf ? selfProtectedTitle : undefined}
              onClick={() => handleLifecycleAction("softDelete", user)}
            >
              Soft-delete
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.restore && isDeleted ? (
          <PermissionGate
            required={mutations.restore.required}
            behavior="disable"
            disabledReason="Requires permission to restore Foundation users."
          >
            <Button
              type="button"
              variant="secondary"
              size="sm"
              icon={<Undo2 className="h-4 w-4" />}
              onClick={() => handleLifecycleAction("restore", user)}
            >
              Restore
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.resetTwoFactor && !isDeleted ? (
          <PermissionGate
            required={mutations.resetTwoFactor.required}
            behavior="disable"
            disabledReason="Requires permission to reset Foundation user two-factor setup."
          >
            <Button
              type="button"
              variant="secondary"
              size="sm"
              icon={<KeyRound className="h-4 w-4" />}
              disabled={isSelf}
              title={isSelf ? selfProtectedTitle : undefined}
              onClick={() => handleLifecycleAction("resetTwoFactor", user)}
            >
              Reset 2FA
            </Button>
          </PermissionGate>
        ) : null}
      </>
    );
  };

  const renderInvitationRowButtons = (user: FoundationAdminUserItem) => {
    if (!isPendingInvitation(user)) {
      return null;
    }

    return (
      <>
        {mutations?.resendActivation ? (
          <PermissionGate required={mutations.resendActivation.required}>
            <Button
              type="button"
              variant="secondary"
              size="sm"
              icon={<Send className="h-4 w-4" />}
              onClick={() => handleInvitationAction("resendActivation", user)}
            >
              Resend activation
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.cancelInvitation ? (
          <PermissionGate required={mutations.cancelInvitation.required}>
            <Button
              type="button"
              variant="danger"
              size="sm"
              icon={<Ban className="h-4 w-4" />}
              onClick={() => handleInvitationAction("cancelInvitation", user)}
            >
              Cancel invitation
            </Button>
          </PermissionGate>
        ) : null}
      </>
    );
  };

  const columns: BasicTableColumn<FoundationAdminUserItem>[] = [
    { key: "user", header: "User name", sortable: true, sortField: "userName", render: (user) => formatAdminNullable(user.userName) },
    {
      key: "name",
      header: "Display name / email",
      sortable: true,
      sortField: "displayName",
      render: (user) => (
        <div>
          <p className="font-medium text-[var(--foundation-color-text)]">{formatAdminNullable(user.displayName)}</p>
          <p className="text-xs text-[var(--foundation-color-text-subtle)]">{formatAdminNullable(user.email)}</p>
        </div>
      )
    },
    { key: "roles", header: "Roles", render: (user) => joinLabels(user.roles) },
    {
      key: "company",
      header: "Company",
      sortable: true,
      sortField: "defaultCompanyName",
      render: (user) => formatAdminNullable(user.defaultCompanyName ?? companyLabels(user)[0])
    },
    {
      key: "status",
      header: "Status",
      sortable: true,
      sortField: "lifecycleStatus",
      render: (user) => <StatusBadge label={adminStatusLabel(user)} severity={adminStatusSeverity(user)} />
    },
    { key: "twoFactor", header: "2FA", sortable: true, sortField: "twoFactorRequired", render: (user) => <TwoFactorStatusBadges user={user} /> },
    { key: "created", header: "Created", sortable: true, sortField: "createdAtUtc", render: (user) => formatAdminDateTime(user.createdAtUtc, dateTime) },
    {
      key: "actions",
      header: "Actions",
      render: (user) => {
        const trace = getUserActionTrace(user, currentUserId, mutations);

        return (
          <div
            className="flex flex-wrap gap-2"
            data-testid="foundation-users-admin-row-action-trace"
            data-row-label={formatAdminActionTraceLabel(user.userName, user.email, user.displayName)}
            data-mutation-keys={userActionMutationKeys}
            data-has-disable-mutation={formatAdminActionTraceBoolean(trace.hasDisableMutation)}
            data-has-unlock-mutation={formatAdminActionTraceBoolean(trace.hasUnlockMutation)}
            data-has-soft-delete-mutation={formatAdminActionTraceBoolean(trace.hasSoftDeleteMutation)}
            data-has-reset-two-factor-mutation={formatAdminActionTraceBoolean(trace.hasResetTwoFactorMutation)}
            data-has-resend-activation-mutation={formatAdminActionTraceBoolean(trace.hasResendActivationMutation)}
            data-has-cancel-invitation-mutation={formatAdminActionTraceBoolean(trace.hasCancelInvitationMutation)}
            data-is-self={formatAdminActionTraceBoolean(trace.isSelf)}
            data-is-deleted={formatAdminActionTraceBoolean(trace.isDeleted)}
            data-is-active={formatAdminActionTraceBoolean(trace.isActive)}
            data-is-locked={formatAdminActionTraceBoolean(trace.isLocked)}
            data-is-pending-invitation={formatAdminActionTraceBoolean(trace.isPendingInvitation)}
            data-can-see-disable={formatAdminActionTraceBoolean(trace.canSeeDisable)}
            data-can-see-unlock={formatAdminActionTraceBoolean(trace.canSeeUnlock)}
            data-can-see-soft-delete={formatAdminActionTraceBoolean(trace.canSeeSoftDelete)}
            data-can-see-reset-two-factor={formatAdminActionTraceBoolean(trace.canSeeResetTwoFactor)}
            data-can-see-enable={formatAdminActionTraceBoolean(trace.canSeeEnable)}
            data-can-see-restore={formatAdminActionTraceBoolean(trace.canSeeRestore)}
            data-can-see-resend-activation={formatAdminActionTraceBoolean(trace.canSeeResendActivation)}
            data-can-see-cancel-invitation={formatAdminActionTraceBoolean(trace.canSeeCancelInvitation)}
          >
            <Button type="button" variant="secondary" size="sm" onClick={() => onSelect(user)}>
              View
            </Button>
            {mutations?.update && !user.isDeleted ? (
              <PermissionGate
                required={mutations.update.required}
                behavior="disable"
                disabledReason="Requires permission to update Foundation users."
              >
                <Button
                  type="button"
                  variant="secondary"
                  size="sm"
                  icon={<Pencil className="h-4 w-4" />}
                  onClick={() => handleEdit(user)}
                >
                  Edit
                </Button>
              </PermissionGate>
            ) : null}
            {renderRoleAssignmentButton(user)}
            {renderCompanyAssignmentButton(user)}
            {renderRequireTwoFactorButton(user)}
            {renderInvitationRowButtons(user)}
            {renderUserLifecycleRowButtons(user)}
          </div>
        );
      }
    }
  ];

  return (
    <>
      <div
        hidden
        aria-hidden="true"
        data-testid="foundation-users-admin-action-trace"
        data-mutation-keys={userActionMutationKeys}
        data-has-disable-mutation={formatAdminActionTraceBoolean(Boolean(mutations?.disable))}
        data-has-unlock-mutation={formatAdminActionTraceBoolean(Boolean(mutations?.unlock))}
        data-has-soft-delete-mutation={formatAdminActionTraceBoolean(Boolean(mutations?.softDelete))}
        data-has-reset-two-factor-mutation={formatAdminActionTraceBoolean(Boolean(mutations?.resetTwoFactor))}
        data-has-invite-mutation={formatAdminActionTraceBoolean(Boolean(mutations?.invite))}
        data-has-resend-activation-mutation={formatAdminActionTraceBoolean(Boolean(mutations?.resendActivation))}
        data-has-cancel-invitation-mutation={formatAdminActionTraceBoolean(Boolean(mutations?.cancelInvitation))}
      />
      <div className="grid gap-4 xl:grid-cols-[minmax(0,1.4fr)_minmax(360px,0.8fr)]">
        <Card title="Users" description="Foundation identity users with guarded profile create and edit workflows.">
          {successMessage ? <Alert className="mb-4" severity="success" message={successMessage} /> : null}
          {actionError ? <Alert className="mb-4" severity="error" message={actionError} /> : null}

          {mutations?.create || mutations?.invite || mutations?.requireTwoFactorForAll ? (
            <div className="mb-4 flex flex-wrap justify-end gap-2">
              {mutations?.requireTwoFactorForAll ? (
                <PermissionGate
                  required={mutations.requireTwoFactorForAll.required}
                  behavior="disable"
                  disabledReason="Requires permission to require 2FA for all Foundation users."
                >
                  <Button
                    type="button"
                    variant="secondary"
                    icon={<ShieldCheck className="h-4 w-4" />}
                    data-testid="foundation-users-admin-require-2fa-all-open"
                    onClick={openRequireTwoFactorAll}
                  >
                    Require 2FA for all
                  </Button>
                </PermissionGate>
              ) : null}
              {mutations?.invite ? (
                <PermissionGate required={mutations.invite.required}>
                  <Button
                    type="button"
                    icon={<MailPlus className="h-4 w-4" />}
                    data-testid="foundation-users-admin-invite-open"
                    onClick={() => {
                      setActionError(null);
                      setSuccessMessage(null);
                      setIsInviteOpen(true);
                    }}
                  >
                    Invite user
                  </Button>
                </PermissionGate>
              ) : null}
              {mutations?.create ? (
                <PermissionGate
                  required={mutations.create.required}
                  behavior="disable"
                  disabledReason="Requires permission to create Foundation users."
                >
                  <Button
                    type="button"
                    variant="secondary"
                    icon={<Plus className="h-4 w-4" />}
                    onClick={() => {
                      setActionError(null);
                      setSuccessMessage(null);
                      setIsCreateOpen(true);
                    }}
                  >
                    Create user
                  </Button>
                </PermissionGate>
              ) : null}
            </div>
          ) : null}

          {queryControls ?? (
            <AdminListControls
              searchText={searchText}
              includeDeleted={includeDeleted}
              includeDeletedHelpText="Shows soft-deleted users so Restore is available."
              isLoading={isLoading}
              onSearchTextChange={onSearchTextChange}
              onIncludeDeletedChange={onIncludeDeletedChange}
              onRefresh={onRefresh}
            />
          )}
          {error ? <EmptyState title={isForbidden ? "Users are not allowed" : "Users could not be loaded"} description={error} /> : isLoading ? (
            <LoadingState label="Loading users" />
          ) : (
            <BasicTable
              columns={columns}
              rows={items}
              getRowKey={(user, index) => user.id || user.userName || String(index)}
              emptyTitle="No users found"
              sortField={sortField}
              sortDirection={sortDirection}
              onSortChange={onSortChange}
            />
          )}
          <AdminPagination
            skip={skip}
            take={take}
            totalCount={totalCount}
            isLoading={isLoading}
            onNextPage={onNextPage}
            onPreviousPage={onPreviousPage}
          />
        </Card>

        <UserDetail
          user={selectedItem}
          accountAssistance={accountAssistance}
          mutations={mutations}
          currentUserId={currentUserId}
          requiringTwoFactorUserId={requiringTwoFactorUserId}
          onEdit={handleEdit}
          onManageRoles={handleManageRoles}
          onManageCompanies={handleManageCompanies}
          onRequireTwoFactor={handleRequireTwoFactor}
          onLifecycleAction={handleLifecycleAction}
          onInvitationAction={handleInvitationAction}
        />
      </div>

      {mutations?.create && isCreateOpen ? (
        <CreateUserModal
          onClose={() => setIsCreateOpen(false)}
          onSubmit={mutations.create.onSubmit}
          companyAssignment={mutations.companyAssignment}
          twoFactorPolicy={twoFactorPolicy}
          onSuccess={(user) => handleMutationSuccess(user, "User created.")}
        />
      ) : null}

      {mutations?.invite && isInviteOpen ? (
        <InviteUserModal
          invite={mutations.invite}
          twoFactorPolicy={twoFactorPolicy}
          onClose={() => setIsInviteOpen(false)}
          onSuccess={(user) => handleMutationSuccess(user, "Activation instructions sent.")}
        />
      ) : null}

      {mutations?.update && editUser ? (
        <EditUserModal
          user={editUser}
          onClose={() => setEditUser(null)}
          currentUserId={currentUserId}
          onRefresh={onRefresh}
          onSubmit={mutations.update.onSubmit}
          onSuccess={(user) => handleMutationSuccess(user, "User profile updated.")}
        />
      ) : null}

      {mutations?.roleAssignment && roleUser ? (
        <ManageUserRolesModal
          user={roleUser}
          currentUserId={currentUserId}
          roleAssignment={mutations.roleAssignment}
          onClose={() => setRoleUser(null)}
          onSubmit={mutations.roleAssignment.onSubmit}
          onSuccess={(user) => handleMutationSuccess(user, "User roles updated.")}
        />
      ) : null}

      {mutations?.companyAssignment && companyUser ? (
        <ManageUserCompaniesModal
          user={companyUser}
          currentUserId={currentUserId}
          companyAssignment={mutations.companyAssignment}
          onClose={() => setCompanyUser(null)}
          onSubmit={mutations.companyAssignment.onSubmit}
          onSuccess={(user) => handleMutationSuccess(user, "User company updated.")}
        />
      ) : null}

      {pendingLifecycleAction ? (
        <UserLifecycleActionModal
          mode={pendingLifecycleAction.mode}
          user={pendingLifecycleAction.user}
          onClose={() => setPendingLifecycleAction(null)}
          onSubmit={submitLifecycleAction}
          onSuccess={handleLifecycleModalSuccess}
        />
      ) : null}

      {pendingInvitationAction ? (
        <UserInvitationActionModal
          mode={pendingInvitationAction.mode}
          user={pendingInvitationAction.user}
          onClose={() => setPendingInvitationAction(null)}
          onSubmit={submitInvitationAction}
          onSuccess={handleInvitationModalSuccess}
        />
      ) : null}

      {requireTwoFactorAll ? (
        <RequireTwoFactorAllModal
          state={requireTwoFactorAll}
          onChange={(confirmation) =>
            setRequireTwoFactorAll((current) => current ? { ...current, confirmation, error: null } : current)
          }
          onClose={() => setRequireTwoFactorAll(null)}
          onSubmit={() => void submitRequireTwoFactorAll()}
        />
      ) : null}
    </>
  );
}

function UserDetail({
  user,
  accountAssistance,
  mutations,
  currentUserId,
  requiringTwoFactorUserId,
  onEdit,
  onManageRoles,
  onManageCompanies,
  onRequireTwoFactor,
  onLifecycleAction,
  onInvitationAction
}: {
  user: FoundationAdminUserItem | null;
  accountAssistance?: FoundationAdminAccountAssistanceConfig;
  mutations?: FoundationAdminUserMutationConfig;
  currentUserId?: string | null;
  requiringTwoFactorUserId?: string | null;
  onEdit: (user: FoundationAdminUserItem) => void;
  onManageRoles: (user: FoundationAdminUserItem) => void;
  onManageCompanies: (user: FoundationAdminUserItem) => void;
  onRequireTwoFactor: (user: FoundationAdminUserItem) => Promise<void>;
  onLifecycleAction: (mode: UserLifecycleAction, user: FoundationAdminUserItem) => void;
  onInvitationAction: (mode: UserInvitationAction, user: FoundationAdminUserItem) => void;
}) {
  const dateTime = useFoundationDateTime();

  if (!user) {
    return (
      <AdminDetailPanel
        title="User details"
        description="Select a user to inspect safe identity metadata."
        emptyTitle="No user selected"
        emptyDescription="Choose View from the users table."
        fields={[]}
      />
    );
  }

  const resolvedAccountAssistance = accountAssistance
    ? resolveAccountAssistanceConfig(accountAssistance, user, mutations, onLifecycleAction)
    : undefined;

  return (
    <AdminDetailPanel
      title="User details"
      description="Identity, role, company, 2FA, and lifecycle metadata."
      emptyTitle="No user selected"
      emptyDescription="Choose View from the users table."
      fields={[
        { label: "User name", value: formatAdminNullable(user.userName) },
        { label: "Display name", value: formatAdminNullable(user.displayName) },
        { label: "First name", value: formatAdminNullable(user.firstName) },
        { label: "Last name", value: formatAdminNullable(user.lastName) },
        { label: "Email", value: formatAdminNullable(user.email) },
        { label: "Email confirmed", value: formatAdminNullable(user.emailConfirmed) },
        { label: "Status", value: <StatusBadge label={adminStatusLabel(user)} severity={adminStatusSeverity(user)} /> },
        { label: "Roles", value: joinLabels(user.roles) },
        { label: "Companies", value: companyLabels(user).join(", ") || "-" },
        { label: "Default company", value: formatAdminNullable(user.defaultCompanyName) },
        { label: "Two-factor", value: <TwoFactorStatusBadges user={user} /> },
        { label: "2FA required since", value: formatAdminDateTime(user.twoFactorRequiredAtUtc, dateTime) },
        { label: "2FA enrolled since", value: formatAdminDateTime(user.twoFactorEnrollmentCompletedAtUtc, dateTime) },
        { label: "Locked", value: formatAdminNullable(user.isLocked) },
        { label: "Failed access", value: formatAdminNullable(user.accessFailedCount) },
        { label: "Lockout end", value: formatAdminDateTime(user.lockoutEndUtc, dateTime) },
        { label: "Invitation sent", value: formatAdminDateTime(user.invitationSentAtUtc, dateTime) },
        { label: "Activation expires", value: formatAdminDateTime(user.activationExpiresAtUtc, dateTime) },
        { label: "Invitation accepted", value: formatAdminDateTime(user.invitationAcceptedAtUtc, dateTime) },
        { label: "Activation revoked", value: formatAdminDateTime(user.activationRevokedAtUtc, dateTime) },
        { label: "Delivery message", value: formatAdminNullable(user.invitationDeliveryMessageId) },
        { label: "Created", value: formatAdminDateTime(user.createdAtUtc, dateTime) },
        { label: "Updated", value: formatAdminDateTime(user.updatedAtUtc, dateTime) }
      ]}
    >
      <UserDetailActions
        user={user}
        mutations={mutations}
        currentUserId={currentUserId}
        requiringTwoFactorUserId={requiringTwoFactorUserId}
        onEdit={onEdit}
        onManageRoles={onManageRoles}
        onManageCompanies={onManageCompanies}
        onRequireTwoFactor={onRequireTwoFactor}
        onLifecycleAction={onLifecycleAction}
        onInvitationAction={onInvitationAction}
      />
      {resolvedAccountAssistance ? <UserAccountAssistancePanel user={user} config={resolvedAccountAssistance} /> : null}
    </AdminDetailPanel>
  );
}

function resolveAccountAssistanceConfig(
  config: FoundationAdminAccountAssistanceConfig,
  user: FoundationAdminUserItem,
  mutations: FoundationAdminUserMutationConfig | undefined,
  onLifecycleAction: (mode: UserLifecycleAction, user: FoundationAdminUserItem) => void
): FoundationAdminAccountAssistanceConfig {
  if (!mutations?.unlock) {
    return config;
  }

  const unlockAction = resolveUnlockAssistanceAction(
    config.actions.find((action) => action.id === "unlock"),
    user,
    mutations,
    onLifecycleAction
  );
  const hasUnlockAction = config.actions.some((action) => action.id === "unlock");

  return {
    ...config,
    actions: hasUnlockAction
      ? config.actions.map((action) => (action.id === "unlock" ? unlockAction : action))
      : [...config.actions, unlockAction]
  };
}

function resolveUnlockAssistanceAction(
  action: FoundationAdminAccountAssistanceAction | undefined,
  user: FoundationAdminUserItem,
  mutations: FoundationAdminUserMutationConfig,
  onLifecycleAction: (mode: UserLifecycleAction, user: FoundationAdminUserItem) => void
): FoundationAdminAccountAssistanceAction {
  const isDeleted = user.isDeleted === true;
  const isLocked = isUserLocked(user);
  const baseAction: FoundationAdminAccountAssistanceAction = action ?? {
    id: "unlock",
    label: "Unlock account",
    statusLabel: "Not locked",
    statusSeverity: "neutral",
    description: "Release a temporary account lockout after identity verification.",
    disabledReason: "Account is not currently locked."
  };

  if (isLocked && !isDeleted) {
    return {
      ...baseAction,
      statusLabel: "Available",
      statusSeverity: "success",
      description: "Clears the current lockout and failed sign-in count after administrator confirmation.",
      disabledReason: undefined,
      actionLabel: "Unlock",
      required: mutations.unlock?.required,
      permissionDeniedReason: "Requires permission to unlock Foundation users.",
      onSelect: () => onLifecycleAction("unlock", user)
    };
  }

  return {
    ...baseAction,
    statusLabel: isDeleted ? "Unavailable" : "Not locked",
    statusSeverity: "neutral",
    description: "Unlock is available only while the account is locked and not deleted.",
    disabledReason: isDeleted ? "Deleted users cannot be unlocked." : "Account is not currently locked.",
    actionLabel: "Unavailable",
    required: mutations.unlock?.required,
    permissionDeniedReason: "Requires permission to unlock Foundation users.",
    onSelect: undefined
  };
}

function UserDetailActions({
  user,
  mutations,
  currentUserId,
  requiringTwoFactorUserId,
  onEdit,
  onManageRoles,
  onManageCompanies,
  onRequireTwoFactor,
  onLifecycleAction,
  onInvitationAction
}: {
  user: FoundationAdminUserItem;
  mutations?: FoundationAdminUserMutationConfig;
  currentUserId?: string | null;
  requiringTwoFactorUserId?: string | null;
  onEdit: (user: FoundationAdminUserItem) => void;
  onManageRoles: (user: FoundationAdminUserItem) => void;
  onManageCompanies: (user: FoundationAdminUserItem) => void;
  onRequireTwoFactor: (user: FoundationAdminUserItem) => Promise<void>;
  onLifecycleAction: (mode: UserLifecycleAction, user: FoundationAdminUserItem) => void;
  onInvitationAction: (mode: UserInvitationAction, user: FoundationAdminUserItem) => void;
}) {
  if (
    !mutations?.update &&
    !mutations?.roleAssignment &&
    !mutations?.companyAssignment &&
    !mutations?.disable &&
    !mutations?.enable &&
    !mutations?.unlock &&
    !mutations?.softDelete &&
    !mutations?.restore &&
    !mutations?.resetTwoFactor &&
    !mutations?.requireTwoFactor &&
    !mutations?.resendActivation &&
    !mutations?.cancelInvitation
  ) {
    return null;
  }

  const isSelf = isSameId(user.id, currentUserId);
  const isDeleted = user.isDeleted === true;
  const isActive = user.isActive !== false;
  const isLocked = isUserLocked(user);
  const pendingInvitation = isPendingInvitation(user);
  const selfProtectedTitle = "Changing your own account lifecycle is disabled in this workflow.";

  return (
    <div className="mb-4 grid gap-3">
      <div className="flex flex-wrap justify-end gap-2">
        {mutations?.update && !isDeleted ? (
          <PermissionGate
            required={mutations.update.required}
            behavior="disable"
            disabledReason="Requires permission to update Foundation users."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<Pencil className="h-4 w-4" />}
              onClick={() => onEdit(user)}
            >
              Edit profile
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.roleAssignment ? (
          isSelf ? (
            <Button
              type="button"
              variant="secondary"
              icon={<ShieldCheck className="h-4 w-4" />}
              disabled
              title="Changing your own roles is disabled in this workflow."
            >
              Manage roles
            </Button>
          ) : (
            <PermissionGate
              required={mutations.roleAssignment.required}
              behavior="disable"
              disabledReason="Requires permission to assign Foundation user roles."
            >
              <Button
                type="button"
                variant="secondary"
                icon={<ShieldCheck className="h-4 w-4" />}
                onClick={() => onManageRoles(user)}
              >
                Manage roles
              </Button>
            </PermissionGate>
          )
        ) : null}
        {mutations?.companyAssignment ? (
          isSelf && !allowsSelfCompanyAssignment(mutations.companyAssignment.policy) ? (
            <Button
              type="button"
              variant="secondary"
              icon={<Building2 className="h-4 w-4" />}
              disabled
              title="Changing your own company assignment is disabled in this workflow."
            >
              {companyAssignmentActionLabel(mutations.companyAssignment.policy)}
            </Button>
          ) : (
            <PermissionGate
              required={mutations.companyAssignment.required}
              behavior="disable"
              disabledReason="Requires permission to assign Foundation user companies."
            >
              <Button
                type="button"
                variant="secondary"
                icon={<Building2 className="h-4 w-4" />}
                onClick={() => onManageCompanies(user)}
              >
                {companyAssignmentActionLabel(mutations.companyAssignment.policy)}
              </Button>
            </PermissionGate>
          )
        ) : null}
        {mutations?.resendActivation && pendingInvitation ? (
          <PermissionGate required={mutations.resendActivation.required}>
            <Button
              type="button"
              variant="secondary"
              icon={<Send className="h-4 w-4" />}
              onClick={() => onInvitationAction("resendActivation", user)}
            >
              Resend activation
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.cancelInvitation && pendingInvitation ? (
          <PermissionGate required={mutations.cancelInvitation.required}>
            <Button
              type="button"
              variant="danger"
              icon={<Ban className="h-4 w-4" />}
              onClick={() => onInvitationAction("cancelInvitation", user)}
            >
              Cancel invitation
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.requireTwoFactor && !isDeleted && !user.twoFactorRequired ? (
          <PermissionGate
            required={mutations.requireTwoFactor.required}
            behavior="disable"
            disabledReason="Requires permission to require Foundation user two-factor enrollment."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<ShieldCheck className="h-4 w-4" />}
              isLoading={requiringTwoFactorUserId === user.id}
              onClick={() => void onRequireTwoFactor(user)}
            >
              Require 2FA
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.disable && !isDeleted && isActive ? (
          <PermissionGate
            required={mutations.disable.required}
            behavior="disable"
            disabledReason="Requires permission to update Foundation users."
          >
            <Button
              type="button"
              variant="danger"
              icon={<PowerOff className="h-4 w-4" />}
              disabled={isSelf}
              title={isSelf ? selfProtectedTitle : undefined}
              onClick={() => onLifecycleAction("disable", user)}
            >
              Disable user
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.enable && !isDeleted && !isActive && !pendingInvitation ? (
          <PermissionGate
            required={mutations.enable.required}
            behavior="disable"
            disabledReason="Requires permission to update Foundation users."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<Power className="h-4 w-4" />}
              onClick={() => onLifecycleAction("enable", user)}
            >
              Enable user
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.unlock && !isDeleted && isLocked ? (
          <PermissionGate
            required={mutations.unlock.required}
            behavior="disable"
            disabledReason="Requires permission to unlock Foundation users."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<LockOpen className="h-4 w-4" />}
              onClick={() => onLifecycleAction("unlock", user)}
            >
              Unlock account
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.softDelete && !isDeleted ? (
          <PermissionGate
            required={mutations.softDelete.required}
            behavior="disable"
            disabledReason="Requires permission to soft-delete Foundation users."
          >
            <Button
              type="button"
              variant="danger"
              icon={<Trash2 className="h-4 w-4" />}
              disabled={isSelf}
              title={isSelf ? selfProtectedTitle : undefined}
              onClick={() => onLifecycleAction("softDelete", user)}
            >
              Soft-delete user
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.restore && isDeleted ? (
          <PermissionGate
            required={mutations.restore.required}
            behavior="disable"
            disabledReason="Requires permission to restore Foundation users."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<Undo2 className="h-4 w-4" />}
              onClick={() => onLifecycleAction("restore", user)}
            >
              Restore user
            </Button>
          </PermissionGate>
        ) : null}
        {mutations?.resetTwoFactor && !isDeleted ? (
          <PermissionGate
            required={mutations.resetTwoFactor.required}
            behavior="disable"
            disabledReason="Requires permission to reset Foundation user two-factor setup."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<KeyRound className="h-4 w-4" />}
              disabled={isSelf}
              title={isSelf ? selfProtectedTitle : undefined}
              onClick={() => onLifecycleAction("resetTwoFactor", user)}
            >
              Reset 2FA
            </Button>
          </PermissionGate>
        ) : null}
      </div>
      <p className="text-xs text-[var(--foundation-color-text-subtle)]">
        User lifecycle changes are audited, never hard-delete accounts, and the API protects the current user and last
        active Admin account from lockout.
      </p>
    </div>
  );
}

function CreateUserModal({
  onClose,
  onSubmit,
  companyAssignment,
  twoFactorPolicy,
  onSuccess
}: {
  onClose: () => void;
  onSubmit: (input: FoundationAdminUserCreateInput) => Promise<FoundationAdminUserItem>;
  companyAssignment?: FoundationAdminUserMutationConfig["companyAssignment"];
  twoFactorPolicy?: FoundationAdminUserTwoFactorPolicy | null;
  onSuccess: (user: FoundationAdminUserItem) => void;
}) {
  const [values, setValues] = useState<CreateFormValues>(defaultCreateValues);
  const [companySelection, setCompanySelection] = useState<CompanySelectionValue>({ companyIds: [], defaultCompanyId: null });
  const [availableCompanies, setAvailableCompanies] = useState<FoundationAdminCompanyItem[]>([]);
  const [errors, setErrors] = useState<UserFormErrors>({});
  const [companyLoadError, setCompanyLoadError] = useState<string | null>(null);
  const [errorState, setErrorState] = useState<MutationErrorState | null>(null);
  const [isLoadingCompanies, setIsLoadingCompanies] = useState(Boolean(companyAssignment));
  const [isSaving, setIsSaving] = useState(false);
  const twoFactorRequired = resolveRequestedTwoFactorRequired(values.twoFactorRequired, twoFactorPolicy);

  useEffect(() => {
    if (!companyAssignment) {
      setIsLoadingCompanies(false);
      return;
    }

    let isMounted = true;

    setIsLoadingCompanies(true);
    setCompanyLoadError(null);

    companyAssignment
      .loadCompanies()
      .then((companies) => {
        if (!isMounted) {
          return;
        }

        setAvailableCompanies(companies.filter(isActiveCompany));
      })
      .catch((error) => {
        if (!isMounted) {
          return;
        }

        setCompanyLoadError(getApiErrorMessage(error));
      })
      .finally(() => {
        if (isMounted) {
          setIsLoadingCompanies(false);
        }
      });

    return () => {
      isMounted = false;
    };
  }, [companyAssignment]);

  const setTextField = (field: keyof CreateFormValues, value: string) => {
    setValues((current) => ({ ...current, [field]: value }));
    setErrors((current) => ({ ...current, [field]: undefined, form: undefined }));
    setErrorState(null);
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const validationErrors = validateCreate(values);
    const companyValidationError = companyAssignment
      ? validateCompanySelection(companySelection, companyAssignment.policy, availableCompanies)
      : null;

    if (companyValidationError) {
      validationErrors.companyIds = companyValidationError;
    }

    if (companyAssignment && (isLoadingCompanies || companyLoadError)) {
      validationErrors.companyIds = companyLoadError || "Companies must be loaded before creating a user.";
    }

    if (Object.keys(validationErrors).length) {
      setErrors(validationErrors);
      return;
    }

    setIsSaving(true);
    setErrorState(null);

    try {
      const user = await onSubmit({
        userName: values.userName.trim(),
        email: values.email.trim(),
        password: values.password,
        displayName: emptyToNull(values.displayName),
        firstName: emptyToNull(values.firstName),
        lastName: emptyToNull(values.lastName),
        isActive: values.isActive,
        roles: ["User"],
        companyIds: companySelection.companyIds,
        defaultCompanyId: companySelection.defaultCompanyId,
        twoFactorRequired
      });
      onSuccess(user);
    } catch (error) {
      const mutationError = toMutationError(error, "create");
      setErrorState(mutationError);
      setErrors(mutationError.fieldErrors);
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <Modal title="Create user" isOpen onClose={onClose}>
      <form className="grid gap-4" noValidate onSubmit={handleSubmit}>
        {errorState ? (
          <Alert
            severity={errorState.isConflict ? "warning" : "error"}
            title={errorState.isConflict ? "Refresh required" : "Create failed"}
            message={errorState.message}
          />
        ) : null}
        {companyAssignment ? (
          <CompanyAssignmentFields
            title="Company"
            companies={mergeCompanyOptions(availableCompanies, [])}
            selection={companySelection}
            policy={companyAssignment.policy}
            isLoading={isLoadingCompanies}
            loadError={companyLoadError}
            validationError={errors.companyIds || errors.defaultCompanyId}
            disabled={isSaving}
            onChange={(selection) => {
              setCompanySelection(selection);
              setErrors((current) => ({ ...current, companyIds: undefined, defaultCompanyId: undefined, form: undefined }));
              setErrorState(null);
            }}
          />
        ) : null}
        <div className="grid gap-3 sm:grid-cols-2">
          <TextInput
            label="User name"
            value={values.userName}
            error={errors.userName}
            required
            autoComplete="off"
            onChange={(event) => setTextField("userName", event.target.value)}
          />
          <TextInput
            label="Email"
            type="email"
            value={values.email}
            error={errors.email}
            required
            autoComplete="email"
            onChange={(event) => setTextField("email", event.target.value)}
          />
          <TextInput
            label="Display name"
            value={values.displayName}
            error={errors.displayName}
            autoComplete="name"
            onChange={(event) => setTextField("displayName", event.target.value)}
          />
          <TextInput
            label="First name"
            value={values.firstName}
            error={errors.firstName}
            autoComplete="given-name"
            onChange={(event) => setTextField("firstName", event.target.value)}
          />
          <TextInput
            label="Last name"
            value={values.lastName}
            error={errors.lastName}
            autoComplete="family-name"
            onChange={(event) => setTextField("lastName", event.target.value)}
          />
          <label className="flex h-10 items-center gap-2 self-end text-sm text-[var(--foundation-color-text-muted)]">
            <input
              checked={values.isActive}
              className="h-4 w-4 rounded border-[var(--foundation-color-control-border)]"
              type="checkbox"
              onChange={(event) => setValues((current) => ({ ...current, isActive: event.target.checked }))}
            />
            Active
          </label>
          <TwoFactorRequiredField
            checked={twoFactorRequired}
            disabled={isSaving || isTwoFactorRequiredByPolicy(twoFactorPolicy)}
            policyRequired={isTwoFactorRequiredByPolicy(twoFactorPolicy)}
            onChange={(checked) => {
              setValues((current) => ({ ...current, twoFactorRequired: checked }));
              setErrors((current) => ({ ...current, twoFactorRequired: undefined, form: undefined }));
              setErrorState(null);
            }}
          />
        </div>
        <div className="grid gap-3 sm:grid-cols-2">
          <PasswordInput
            label="Temporary password"
            value={values.password}
            error={errors.password}
            autoComplete="new-password"
            required
            onChange={(event) => setTextField("password", event.target.value)}
          />
          <PasswordInput
            label="Confirm password"
            value={values.confirmPassword}
            error={errors.confirmPassword}
            autoComplete="new-password"
            required
            onChange={(event) => setTextField("confirmPassword", event.target.value)}
          />
        </div>
        <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]">
          <p>Default role: User</p>
          <p className="mt-1 text-xs text-[var(--foundation-color-text-subtle)]">New accounts are inactive until explicitly activated.</p>
        </div>
        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" isLoading={isSaving} disabled={companyAssignment ? isLoadingCompanies || Boolean(companyLoadError) : false}>
            Create user
          </Button>
        </div>
      </form>
    </Modal>
  );
}

function InviteUserModal({
  invite,
  twoFactorPolicy,
  onClose,
  onSuccess
}: {
  invite: NonNullable<FoundationAdminUserMutationConfig["invite"]>;
  twoFactorPolicy?: FoundationAdminUserTwoFactorPolicy | null;
  onClose: () => void;
  onSuccess: (user: FoundationAdminUserItem) => void;
}) {
  const [values, setValues] = useState<InviteFormValues>(defaultInviteValues);
  const [selectedRoleNames, setSelectedRoleNames] = useState<string[]>(["User"]);
  const [availableRoles, setAvailableRoles] = useState<FoundationAdminRoleItem[]>([]);
  const [companySelection, setCompanySelection] = useState<CompanySelectionValue>({ companyIds: [], defaultCompanyId: null });
  const [availableCompanies, setAvailableCompanies] = useState<FoundationAdminCompanyItem[]>([]);
  const [confirmation, setConfirmation] = useState("");
  const [errors, setErrors] = useState<UserFormErrors>({});
  const [roleLoadError, setRoleLoadError] = useState<string | null>(null);
  const [companyLoadError, setCompanyLoadError] = useState<string | null>(null);
  const [errorState, setErrorState] = useState<MutationErrorState | null>(null);
  const [isLoadingRoles, setIsLoadingRoles] = useState(Boolean(invite.loadRoles));
  const [isLoadingCompanies, setIsLoadingCompanies] = useState(Boolean(invite.loadCompanies));
  const [isSaving, setIsSaving] = useState(false);
  const twoFactorRequired = resolveRequestedTwoFactorRequired(values.twoFactorRequired, twoFactorPolicy);

  useEffect(() => {
    if (!invite.loadRoles) {
      setIsLoadingRoles(false);
      return;
    }

    let isMounted = true;
    setIsLoadingRoles(true);
    setRoleLoadError(null);

    invite.loadRoles()
      .then((roles) => {
        if (isMounted) {
          setAvailableRoles(roles);
        }
      })
      .catch((error) => {
        if (isMounted) {
          setRoleLoadError(getApiErrorMessage(error));
        }
      })
      .finally(() => {
        if (isMounted) {
          setIsLoadingRoles(false);
        }
      });

    return () => {
      isMounted = false;
    };
  }, [invite]);

  useEffect(() => {
    if (!invite.loadCompanies) {
      setIsLoadingCompanies(false);
      return;
    }

    let isMounted = true;
    setIsLoadingCompanies(true);
    setCompanyLoadError(null);

    invite.loadCompanies()
      .then((companies) => {
        if (isMounted) {
          setAvailableCompanies(companies.filter(isActiveCompany));
        }
      })
      .catch((error) => {
        if (isMounted) {
          setCompanyLoadError(getApiErrorMessage(error));
        }
      })
      .finally(() => {
        if (isMounted) {
          setIsLoadingCompanies(false);
        }
      });

    return () => {
      isMounted = false;
    };
  }, [invite]);

  const setTextField = (field: keyof InviteFormValues, value: string) => {
    setValues((current) => ({ ...current, [field]: value }));
    setErrors((current) => ({ ...current, [field]: undefined, form: undefined }));
    setErrorState(null);
  };

  const toggleRole = (roleName: string, checked: boolean) => {
    setSelectedRoleNames((current) =>
      checked
        ? normalizeRoleNames([...current, roleName])
        : current.filter((item) => !isSameRoleName(item, roleName))
    );
    setErrors((current) => ({ ...current, roleNames: undefined, form: undefined }));
    setErrorState(null);
  };

  const roleOptions = invite.loadRoles
    ? mergeRoleOptions(availableRoles, selectedRoleNames)
    : mergeRoleOptions(
        [{ id: "User", name: "User", displayName: "User", isActive: true, isDeleted: false }],
        selectedRoleNames
      );
  const needsConfirmation = hasElevatedRoleChange(["User"], selectedRoleNames);
  const confirmationMatches = !needsConfirmation || confirmation.trim() === roleConfirmationPhrase;

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const validationErrors = validateInvite(values);
    const companyValidationError = invite.loadCompanies
      ? validateCompanySelection(companySelection, invite.companyPolicy, availableCompanies)
      : null;

    if (selectedRoleNames.length === 0) {
      validationErrors.roleNames = "At least one role must be assigned.";
    }

    if (!confirmationMatches) {
      validationErrors.confirmation = `Type ${roleConfirmationPhrase} to confirm.`;
    }

    if (roleLoadError || isLoadingRoles) {
      validationErrors.roleNames = roleLoadError || "Roles must be loaded before inviting a user.";
    }

    if (companyValidationError) {
      validationErrors.companyIds = companyValidationError;
    }

    if (invite.loadCompanies && (isLoadingCompanies || companyLoadError)) {
      validationErrors.companyIds = companyLoadError || "Companies must be loaded before inviting a user.";
    }

    if (Object.keys(validationErrors).length) {
      setErrors(validationErrors);
      return;
    }

    setIsSaving(true);
    setErrorState(null);

    try {
      const user = await invite.onSubmit({
        userName: values.userName.trim(),
        email: values.email.trim(),
        displayName: emptyToNull(values.displayName),
        firstName: emptyToNull(values.firstName),
        lastName: emptyToNull(values.lastName),
        roles: selectedRoleNames,
        companyIds: companySelection.companyIds,
        defaultCompanyId: companySelection.defaultCompanyId,
        twoFactorRequired
      });
      onSuccess(user);
    } catch (error) {
      const mutationError = toMutationError(error, "invite");
      setErrorState(mutationError);
      setErrors(mutationError.fieldErrors);
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <Modal title="Invite user" isOpen onClose={onClose}>
      <form className="grid gap-4" noValidate onSubmit={handleSubmit}>
        <Alert
          severity="info"
          title="Passwordless invitation"
          message="The invited user receives activation instructions through the configured delivery channel. No activation link is shown here."
        />
        {errorState ? (
          <Alert
            severity={errorState.isConflict ? "warning" : "error"}
            title={errorState.isConflict ? "Refresh required" : "Invite failed"}
            message={errorState.message}
          />
        ) : null}
        <div className="grid gap-3 sm:grid-cols-2">
          <TextInput
            label="User name"
            value={values.userName}
            error={errors.userName}
            required
            autoComplete="off"
            data-testid="foundation-users-admin-invite-user-name"
            onChange={(event) => setTextField("userName", event.target.value)}
          />
          <TextInput
            label="Email"
            type="email"
            value={values.email}
            error={errors.email}
            required
            autoComplete="email"
            data-testid="foundation-users-admin-invite-email"
            onChange={(event) => setTextField("email", event.target.value)}
          />
          <TextInput
            label="Display name"
            value={values.displayName}
            error={errors.displayName}
            autoComplete="name"
            onChange={(event) => setTextField("displayName", event.target.value)}
          />
          <TextInput
            label="First name"
            value={values.firstName}
            error={errors.firstName}
            autoComplete="given-name"
            onChange={(event) => setTextField("firstName", event.target.value)}
          />
          <TextInput
            label="Last name"
            value={values.lastName}
            error={errors.lastName}
            autoComplete="family-name"
            onChange={(event) => setTextField("lastName", event.target.value)}
          />
          <TwoFactorRequiredField
            checked={twoFactorRequired}
            disabled={isSaving || isTwoFactorRequiredByPolicy(twoFactorPolicy)}
            policyRequired={isTwoFactorRequiredByPolicy(twoFactorPolicy)}
            onChange={(checked) => {
              setValues((current) => ({ ...current, twoFactorRequired: checked }));
              setErrors((current) => ({ ...current, twoFactorRequired: undefined, form: undefined }));
              setErrorState(null);
            }}
          />
        </div>

        <div className="grid gap-2">
          <div className="flex items-center justify-between gap-3">
            <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Roles</h3>
            {isLoadingRoles ? <span className="text-xs text-[var(--foundation-color-text-subtle)]">Loading</span> : null}
          </div>
          {roleLoadError ? (
            <Alert severity="error" title="Roles could not be loaded" message={roleLoadError} />
          ) : isLoadingRoles ? (
            <LoadingState label="Loading roles" />
          ) : roleOptions.length ? (
            <fieldset className="grid gap-2" disabled={isSaving}>
              {roleOptions.map((role) => {
                const checked = selectedRoleNames.some((selected) => isSameRoleName(selected, role.name));
                return (
                  <label
                    className="flex items-start gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]"
                    key={role.name}
                  >
                    <input
                      checked={checked}
                      className="mt-1 h-4 w-4 rounded border-[var(--foundation-color-control-border)]"
                      disabled={role.isUnavailable}
                      type="checkbox"
                      onChange={(event) => toggleRole(role.name, event.target.checked)}
                    />
                    <span className="min-w-0 flex-1">
                      <span className="flex flex-wrap items-center gap-2">
                        <span className="font-medium text-[var(--foundation-color-text)]">{role.displayName}</span>
                        {role.isSystemRole ? <StatusBadge label="System" severity="info" /> : null}
                        {isElevatedRoleName(role.name) ? <StatusBadge label="Elevated" severity="warning" /> : null}
                        {role.isUnavailable ? <StatusBadge label="Unavailable" severity="warning" /> : null}
                      </span>
                    </span>
                  </label>
                );
              })}
            </fieldset>
          ) : (
            <EmptyState title="No active roles found" description="Refresh roles before inviting a user." />
          )}
          {errors.roleNames ? <Alert severity="error" message={errors.roleNames} /> : null}
        </div>

        {needsConfirmation ? (
          <div className="grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-warning-border)] bg-[var(--foundation-color-warning-soft)] p-3">
            <Alert
              severity="warning"
              title="Confirmation required"
              message={`Adding Admin or Operator requires typing ${roleConfirmationPhrase}.`}
            />
            <TextInput
              label={`Type ${roleConfirmationPhrase} to confirm`}
              value={confirmation}
              error={errors.confirmation}
              autoComplete="off"
              onChange={(event) => {
                setConfirmation(event.target.value);
                setErrors((current) => ({ ...current, confirmation: undefined, form: undefined }));
              }}
            />
          </div>
        ) : null}

        {invite.loadCompanies ? (
          <CompanyAssignmentFields
            title="Company"
            companies={mergeCompanyOptions(availableCompanies, [])}
            selection={companySelection}
            policy={invite.companyPolicy}
            isLoading={isLoadingCompanies}
            loadError={companyLoadError}
            validationError={errors.companyIds || errors.defaultCompanyId}
            disabled={isSaving}
            onChange={(selection) => {
              setCompanySelection(selection);
              setErrors((current) => ({ ...current, companyIds: undefined, defaultCompanyId: undefined, form: undefined }));
              setErrorState(null);
            }}
          />
        ) : null}

        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button
            type="submit"
            isLoading={isSaving}
            disabled={
              isLoadingRoles ||
              Boolean(roleLoadError) ||
              Boolean(invite.loadCompanies && (isLoadingCompanies || companyLoadError))
            }
            data-testid="foundation-users-admin-invite-submit"
          >
            Send invitation
          </Button>
        </div>
      </form>
    </Modal>
  );
}

function EditUserModal({
  user,
  onClose,
  currentUserId,
  onRefresh,
  onSubmit,
  onSuccess
}: {
  user: FoundationAdminUserItem;
  onClose: () => void;
  currentUserId?: string | null;
  onRefresh: () => void;
  onSubmit: (
    user: FoundationAdminUserItem,
    input: FoundationAdminUserProfileUpdateInput
  ) => Promise<FoundationAdminUserItem>;
  onSuccess: (user: FoundationAdminUserItem) => void;
}) {
  const [values, setValues] = useState<EditFormValues>(() => toEditValues(user));
  const [errors, setErrors] = useState<UserFormErrors>({});
  const [errorState, setErrorState] = useState<MutationErrorState | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const isSelf = isSameId(user.id, currentUserId);

  const setTextField = (field: keyof EditFormValues, value: string) => {
    setValues((current) => ({ ...current, [field]: value }));
    setErrors((current) => ({ ...current, [field]: undefined, form: undefined }));
    setErrorState(null);
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const validationErrors = validateEdit(values, user);

    if (Object.keys(validationErrors).length) {
      setErrors(validationErrors);
      return;
    }

    if (isSelf && user.isActive !== false && !values.isActive) {
      setErrors({
        form: "Disabling your own account is disabled in this Foundation user-management workflow."
      });
      return;
    }

    setIsSaving(true);
    setErrorState(null);

    try {
      const updated = await onSubmit(user, {
        concurrencyStamp: user.concurrencyStamp ?? "",
        email: values.email.trim(),
        displayName: emptyToNull(values.displayName),
        firstName: emptyToNull(values.firstName),
        lastName: emptyToNull(values.lastName),
        isActive: values.isActive
      });
      onSuccess(updated);
    } catch (error) {
      const mutationError = toMutationError(error, "update");
      setErrorState(mutationError);
      setErrors(mutationError.fieldErrors);
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <Modal title="Edit user profile" isOpen onClose={onClose}>
      <form className="grid gap-4" noValidate onSubmit={handleSubmit}>
        {errorState ? (
          <div className="grid gap-3">
            <Alert
              severity={errorState.isConflict ? "warning" : "error"}
              title={errorState.isConflict ? "Refresh required" : "Update failed"}
              message={errorState.message}
            />
            {errorState.isConflict ? (
              <div>
                <Button type="button" variant="secondary" size="sm" onClick={onRefresh}>
                  Refresh users
                </Button>
              </div>
            ) : null}
          </div>
        ) : null}
        {errors.form ? <Alert severity="error" message={errors.form} /> : null}
        <TextInput label="User name" value={formatAdminNullable(user.userName)} disabled readOnly />
        <div className="grid gap-3 sm:grid-cols-2">
          <TextInput
            label="Email"
            type="email"
            value={values.email}
            error={errors.email}
            required
            autoComplete="email"
            onChange={(event) => setTextField("email", event.target.value)}
          />
          <TextInput
            label="Display name"
            value={values.displayName}
            error={errors.displayName}
            autoComplete="name"
            onChange={(event) => setTextField("displayName", event.target.value)}
          />
          <TextInput
            label="First name"
            value={values.firstName}
            error={errors.firstName}
            autoComplete="given-name"
            onChange={(event) => setTextField("firstName", event.target.value)}
          />
          <TextInput
            label="Last name"
            value={values.lastName}
            error={errors.lastName}
            autoComplete="family-name"
            onChange={(event) => setTextField("lastName", event.target.value)}
          />
          <label className="flex h-10 items-center gap-2 self-end text-sm text-[var(--foundation-color-text-muted)]">
            <input
              checked={values.isActive}
              className="h-4 w-4 rounded border-[var(--foundation-color-control-border)]"
              disabled={isSelf}
              title={isSelf ? "Disabling your own account is disabled in this workflow." : undefined}
              type="checkbox"
              onChange={(event) => setValues((current) => ({ ...current, isActive: event.target.checked }))}
            />
            Active
          </label>
        </div>
        <div className="sticky bottom-0 -mx-5 -mb-5 flex flex-wrap justify-end gap-2 border-t border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] px-5 py-4">
          <Button type="button" variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" isLoading={isSaving}>
            Save profile
          </Button>
        </div>
      </form>
    </Modal>
  );
}

function UserLifecycleActionModal({
  mode,
  user,
  onClose,
  onSubmit,
  onSuccess
}: {
  mode: UserLifecycleAction;
  user: FoundationAdminUserItem;
  onClose: () => void;
  onSubmit: () => Promise<FoundationAdminUserItem | void>;
  onSuccess: (result: FoundationAdminUserItem | void) => void;
}) {
  const [confirmation, setConfirmation] = useState("");
  const [errorState, setErrorState] = useState<MutationErrorState | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const config = userLifecycleActionConfig[mode];
  const requiresConcurrency = mode === "disable" || mode === "enable";

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();

    if (confirmation.trim() !== config.phrase) {
      setErrorState({
        message: `Type ${config.phrase} to confirm.`,
        fieldErrors: { confirmation: `Type ${config.phrase} to confirm.` },
        isConflict: false
      });
      return;
    }

    if (requiresConcurrency && !user.concurrencyStamp) {
      setErrorState({
        message: "This user is missing a concurrency token. Refresh and try again.",
        fieldErrors: {},
        isConflict: true
      });
      return;
    }

    setIsSaving(true);
    setErrorState(null);

    try {
      const result = await onSubmit();
      onSuccess(result);
    } catch (error) {
      setErrorState(toMutationError(error, mode));
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <Modal title={config.title} isOpen onClose={onClose}>
      <form className="grid gap-4" noValidate onSubmit={handleSubmit}>
        {errorState ? (
          <Alert
            severity={errorState.isConflict ? "warning" : "error"}
            title={errorState.isConflict ? "Refresh required" : `${config.actionLabel} failed`}
            message={errorState.message}
          />
        ) : null}
        <Alert severity={config.severity} title={config.title} message={config.description} />
        <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]">
          <p className="font-medium text-[var(--foundation-color-text)]">{formatUserLabel(user)}</p>
          <p className="mt-1 text-xs">Type {config.phrase} to confirm this account action.</p>
        </div>
        <TextInput
          label="Confirmation"
          value={confirmation}
          error={errorState?.fieldErrors.confirmation}
          autoComplete="off"
          onChange={(event) => {
            setConfirmation(event.target.value);
            setErrorState(null);
          }}
        />
        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button
            type="submit"
            variant={mode === "disable" || mode === "softDelete" ? "danger" : "primary"}
            isLoading={isSaving}
          >
            {config.actionLabel}
          </Button>
        </div>
      </form>
    </Modal>
  );
}

function UserInvitationActionModal({
  mode,
  user,
  onClose,
  onSubmit,
  onSuccess
}: {
  mode: UserInvitationAction;
  user: FoundationAdminUserItem;
  onClose: () => void;
  onSubmit: () => Promise<FoundationAdminUserItem | void>;
  onSuccess: (result: FoundationAdminUserItem | void) => void;
}) {
  const [confirmation, setConfirmation] = useState("");
  const [errorState, setErrorState] = useState<MutationErrorState | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const config = userInvitationActionConfig[mode];

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();

    if (confirmation.trim() !== config.phrase) {
      setErrorState({
        message: `Type ${config.phrase} to confirm.`,
        fieldErrors: { confirmation: `Type ${config.phrase} to confirm.` },
        isConflict: false
      });
      return;
    }

    setIsSaving(true);
    setErrorState(null);

    try {
      const result = await onSubmit();
      onSuccess(result);
    } catch (error) {
      setErrorState(toMutationError(error, mode));
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <Modal title={config.title} isOpen onClose={onClose}>
      <form className="grid gap-4" noValidate onSubmit={handleSubmit}>
        {errorState ? (
          <Alert
            severity={errorState.isConflict ? "warning" : "error"}
            title={errorState.isConflict ? "Refresh required" : `${config.actionLabel} failed`}
            message={errorState.message}
          />
        ) : null}
        <Alert severity={config.severity} title={config.title} message={config.description} />
        <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]">
          <p className="font-medium text-[var(--foundation-color-text)]">{formatUserLabel(user)}</p>
          <p className="mt-1 text-xs">Type {config.phrase} to confirm this invitation action.</p>
        </div>
        <TextInput
          label="Confirmation"
          value={confirmation}
          error={errorState?.fieldErrors.confirmation}
          autoComplete="off"
          onChange={(event) => {
            setConfirmation(event.target.value);
            setErrorState(null);
          }}
        />
        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" variant={mode === "cancelInvitation" ? "danger" : "primary"} isLoading={isSaving}>
            {config.actionLabel}
          </Button>
        </div>
      </form>
    </Modal>
  );
}

function RequireTwoFactorAllModal({
  state,
  onChange,
  onClose,
  onSubmit
}: {
  state: RequireTwoFactorAllState;
  onChange: (confirmation: string) => void;
  onClose: () => void;
  onSubmit: () => void;
}) {
  return (
    <Modal title="Require 2FA for all users" isOpen onClose={onClose}>
      <div className="grid gap-4">
        {state.error ? <Alert severity="error" message={state.error} /> : null}
        <Alert
          severity="warning"
          title="Require authenticator enrollment"
          message="Eligible active users will be marked as required to enroll authenticator 2FA. Deleted and inactive users are skipped."
        />
        {state.result ? (
          <div className="grid gap-2 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]">
            <RequireTwoFactorAllResult label="Eligible users" value={state.result.eligibleUserCount} />
            <RequireTwoFactorAllResult label="Updated" value={state.result.updatedUserCount} />
            <RequireTwoFactorAllResult label="Already required" value={state.result.alreadyRequiredUserCount} />
            <RequireTwoFactorAllResult label="Skipped inactive" value={state.result.skippedInactiveUserCount} />
            <RequireTwoFactorAllResult label="Skipped deleted" value={state.result.skippedDeletedUserCount} />
          </div>
        ) : (
          <>
            <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]">
              <p className="text-xs">Type {requireTwoFactorAllPhrase} to confirm this policy action.</p>
            </div>
            <TextInput
              label="Confirmation"
              value={state.confirmation}
              autoComplete="off"
              onChange={(event) => onChange(event.target.value)}
              data-testid="foundation-users-admin-require-2fa-all-confirmation"
            />
          </>
        )}
        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>
            {state.result ? "Close" : "Cancel"}
          </Button>
          {!state.result ? (
            <Button
              type="button"
              variant="danger"
              isLoading={state.isSubmitting}
              onClick={onSubmit}
              data-testid="foundation-users-admin-require-2fa-all-submit"
            >
              Require 2FA for all
            </Button>
          ) : null}
        </div>
      </div>
    </Modal>
  );
}

function RequireTwoFactorAllResult({ label, value }: { label: string; value: number }) {
  return (
    <div className="flex items-center justify-between gap-3">
      <span>{label}</span>
      <span className="font-semibold text-[var(--foundation-color-text)]">{value}</span>
    </div>
  );
}

function ManageUserRolesModal({
  user,
  currentUserId,
  roleAssignment,
  onClose,
  onSubmit,
  onSuccess
}: {
  user: FoundationAdminUserItem;
  currentUserId?: string | null;
  roleAssignment: NonNullable<FoundationAdminUserMutationConfig["roleAssignment"]>;
  onClose: () => void;
  onSubmit: (
    user: FoundationAdminUserItem,
    input: FoundationAdminUserRoleAssignmentInput
  ) => Promise<FoundationAdminUserItem>;
  onSuccess: (user: FoundationAdminUserItem) => void;
}) {
  const [availableRoles, setAvailableRoles] = useState<FoundationAdminRoleItem[]>([]);
  const [selectedRoleNames, setSelectedRoleNames] = useState<string[]>(() => normalizeRoleNames(user.roles));
  const [confirmation, setConfirmation] = useState("");
  const [roleError, setRoleError] = useState<string | null>(null);
  const [errorState, setErrorState] = useState<MutationErrorState | null>(null);
  const [isLoadingRoles, setIsLoadingRoles] = useState(true);
  const [isSaving, setIsSaving] = useState(false);

  useEffect(() => {
    let isMounted = true;

    setIsLoadingRoles(true);
    setRoleError(null);

    roleAssignment
      .loadRoles()
      .then((roles) => {
        if (!isMounted) {
          return;
        }

        setAvailableRoles(roles);
      })
      .catch((error) => {
        if (!isMounted) {
          return;
        }

        setRoleError(getApiErrorMessage(error));
      })
      .finally(() => {
        if (isMounted) {
          setIsLoadingRoles(false);
        }
      });

    return () => {
      isMounted = false;
    };
  }, [roleAssignment]);

  const isSelf = isSameId(user.id, currentUserId);
  const roleOptions = mergeRoleOptions(availableRoles, selectedRoleNames);
  const hasChanges = !hasSameRoleSet(user.roles, selectedRoleNames);
  const needsConfirmation = hasElevatedRoleChange(user.roles, selectedRoleNames);
  const confirmationMatches = !needsConfirmation || confirmation.trim() === roleConfirmationPhrase;
  const emptyRoleSelection = selectedRoleNames.length === 0;
  const canSave =
    !isSelf &&
    !isLoadingRoles &&
    !isSaving &&
    !roleError &&
    !emptyRoleSelection &&
    hasChanges &&
    confirmationMatches;

  const toggleRole = (roleName: string, checked: boolean) => {
    setSelectedRoleNames((current) => {
      if (checked) {
        return normalizeRoleNames([...current, roleName]);
      }

      return current.filter((item) => !isSameRoleName(item, roleName));
    });
    setErrorState(null);
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();

    if (isSelf) {
      setErrorState({
        message: "Changing your own roles is disabled in this Foundation user-management workflow.",
        fieldErrors: {},
        isConflict: false
      });
      return;
    }

    if (emptyRoleSelection) {
      setErrorState({
        message: "At least one role must be assigned.",
        fieldErrors: { roleNames: "At least one role must be assigned." },
        isConflict: false
      });
      return;
    }

    if (roleError || isLoadingRoles || !hasChanges || !confirmationMatches) {
      return;
    }

    setIsSaving(true);
    setErrorState(null);

    try {
      const updated = await onSubmit(user, { roleNames: selectedRoleNames });
      onSuccess(updated);
    } catch (error) {
      const mutationError = toMutationError(error, "assignRoles");
      setErrorState(mutationError);
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <Modal title="Manage roles" isOpen onClose={onClose}>
      <form className="grid gap-4" noValidate onSubmit={handleSubmit}>
        <Alert
          severity="info"
          title="Audited access change"
          message="Roles control access. Role changes are recorded in the Foundation identity audit trail."
        />
        {isSelf ? (
          <Alert
            severity="warning"
            title="Current user protected"
            message="Changing your own roles is disabled in this workflow."
          />
        ) : null}
        {errorState ? (
          <Alert
            severity={errorState.isConflict ? "warning" : "error"}
            title={errorState.isConflict ? "Refresh required" : "Role update failed"}
            message={errorState.message}
          />
        ) : null}
        <div className="grid gap-3 sm:grid-cols-2">
          <TextInput label="User name" value={formatAdminNullable(user.userName)} disabled readOnly />
          <TextInput label="Email" value={formatAdminNullable(user.email)} disabled readOnly />
        </div>
        <div>
          <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Current roles</h3>
          <div className="mt-2 flex flex-wrap gap-2">
            {normalizeRoleNames(user.roles).map((role) => (
              <StatusBadge label={role} severity={isElevatedRoleName(role) ? "warning" : "neutral"} key={role} />
            ))}
          </div>
        </div>
        <div className="grid gap-2">
          <div className="flex items-center justify-between gap-3">
            <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Available roles</h3>
            {isLoadingRoles ? <span className="text-xs text-[var(--foundation-color-text-subtle)]">Loading</span> : null}
          </div>
          {roleError ? (
            <Alert severity="error" title="Roles could not be loaded" message={roleError} />
          ) : isLoadingRoles ? (
            <LoadingState label="Loading roles" />
          ) : roleOptions.length ? (
            <fieldset className="grid gap-2" disabled={isSaving || isSelf}>
              {roleOptions.map((role) => {
                const checked = selectedRoleNames.some((selected) => isSameRoleName(selected, role.name));
                return (
                  <label
                    className="flex items-start gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]"
                    key={role.name}
                  >
                    <input
                      checked={checked}
                      className="mt-1 h-4 w-4 rounded border-[var(--foundation-color-control-border)]"
                      disabled={role.isUnavailable}
                      type="checkbox"
                      onChange={(event) => toggleRole(role.name, event.target.checked)}
                    />
                    <span className="min-w-0 flex-1">
                      <span className="flex flex-wrap items-center gap-2">
                        <span className="font-medium text-[var(--foundation-color-text)]">{role.displayName}</span>
                        {role.isSystemRole ? <StatusBadge label="System" severity="info" /> : null}
                        {isElevatedRoleName(role.name) ? <StatusBadge label="Elevated" severity="warning" /> : null}
                        {role.isUnavailable ? <StatusBadge label="Unavailable" severity="warning" /> : null}
                      </span>
                      {role.description ? (
                        <span className="mt-1 block text-xs text-[var(--foundation-color-text-subtle)]">
                          {role.description}
                        </span>
                      ) : null}
                    </span>
                  </label>
                );
              })}
            </fieldset>
          ) : (
            <EmptyState title="No active roles found" description="Refresh roles before assigning user access." />
          )}
        </div>
        {emptyRoleSelection ? <Alert severity="error" message="At least one role must be assigned." /> : null}
        {needsConfirmation ? (
          <div className="grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-warning-border)] bg-[var(--foundation-color-warning-soft)] p-3">
            <Alert
              severity="warning"
              title="Confirmation required"
              message={`Adding or removing Admin or Operator requires typing ${roleConfirmationPhrase}.`}
            />
            <TextInput
              label={`Type ${roleConfirmationPhrase} to confirm`}
              value={confirmation}
              autoComplete="off"
              onChange={(event) => setConfirmation(event.target.value)}
            />
          </div>
        ) : null}
        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" isLoading={isSaving} disabled={!canSave}>
            Save roles
          </Button>
        </div>
      </form>
    </Modal>
  );
}

function ManageUserCompaniesModal({
  user,
  currentUserId,
  companyAssignment,
  onClose,
  onSubmit,
  onSuccess
}: {
  user: FoundationAdminUserItem;
  currentUserId?: string | null;
  companyAssignment: NonNullable<FoundationAdminUserMutationConfig["companyAssignment"]>;
  onClose: () => void;
  onSubmit: (
    user: FoundationAdminUserItem,
    input: FoundationAdminUserCompanyAssignmentInput
  ) => Promise<FoundationAdminUserItem>;
  onSuccess: (user: FoundationAdminUserItem) => void;
}) {
  const [availableCompanies, setAvailableCompanies] = useState<FoundationAdminCompanyItem[]>([]);
  const [selection, setSelection] = useState<CompanySelectionValue>(() => toCompanySelection(user));
  const [companyError, setCompanyError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [errorState, setErrorState] = useState<MutationErrorState | null>(null);
  const [isLoadingCompanies, setIsLoadingCompanies] = useState(true);
  const [isSaving, setIsSaving] = useState(false);

  useEffect(() => {
    let isMounted = true;

    setIsLoadingCompanies(true);
    setCompanyError(null);

    companyAssignment
      .loadCompanies()
      .then((companies) => {
        if (!isMounted) {
          return;
        }

        setAvailableCompanies(companies.filter(isActiveCompany));
      })
      .catch((error) => {
        if (!isMounted) {
          return;
        }

        setCompanyError(getApiErrorMessage(error));
      })
      .finally(() => {
        if (isMounted) {
          setIsLoadingCompanies(false);
        }
      });

    return () => {
      isMounted = false;
    };
  }, [companyAssignment]);

  const isSelf = isSameId(user.id, currentUserId);
  const selfChangeDisabled = isSelf && !allowsSelfCompanyAssignment(companyAssignment.policy);
  const companyOptions = mergeCompanyOptions(availableCompanies, user.companies);
  const validationError = validateCompanySelection(selection, companyAssignment.policy, availableCompanies);
  const hasChanges = !hasSameCompanySelection(toCompanySelection(user), selection);
  const canSave =
    !selfChangeDisabled &&
    !isLoadingCompanies &&
    !isSaving &&
    !companyError &&
    !validationError &&
    hasChanges;

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();

    if (selfChangeDisabled) {
      setFormError("Changing your own company assignment is disabled in this Foundation user-management workflow.");
      return;
    }

    if (companyError || isLoadingCompanies || !hasChanges) {
      return;
    }

    if (validationError) {
      setFormError(validationError);
      return;
    }

    setIsSaving(true);
    setFormError(null);
    setErrorState(null);

    try {
      const updated = await onSubmit(user, {
        companyIds: selection.companyIds,
        defaultCompanyId: selection.defaultCompanyId
      });
      onSuccess(updated);
    } catch (error) {
      const mutationError = toMutationError(error, "assignCompanies");
      setErrorState(mutationError);
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <Modal title={companyAssignmentActionLabel(companyAssignment.policy)} isOpen onClose={onClose}>
      <form className="grid gap-4" noValidate onSubmit={handleSubmit}>
        <Alert
          severity="info"
          title="Audited company context change"
          message="Company assignment sets default company context for identity, reporting, and provenance. It does not create data isolation by itself."
        />
        {selfChangeDisabled ? (
          <Alert
            severity="warning"
            title="Current user protected"
            message="Changing your own company assignment is disabled in this workflow."
          />
        ) : null}
        {errorState ? (
          <Alert
            severity={errorState.isConflict ? "warning" : "error"}
            title={errorState.isConflict ? "Refresh required" : "Company update failed"}
            message={errorState.message}
          />
        ) : null}
        {formError ? <Alert severity="error" message={formError} /> : null}
        <div className="grid gap-3 sm:grid-cols-2">
          <TextInput label="User name" value={formatAdminNullable(user.userName)} disabled readOnly />
          <TextInput label="Email" value={formatAdminNullable(user.email)} disabled readOnly />
        </div>
        <div>
          <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Current companies</h3>
          <div className="mt-2 flex flex-wrap gap-2">
            {companyLabels(user).length ? (
              companyLabels(user).map((company) => (
                <StatusBadge
                  label={company}
                  severity={isSameCompanyLabel(company, user.defaultCompanyName) ? "info" : "neutral"}
                  key={company}
                />
              ))
            ) : (
              <span className="text-sm text-[var(--foundation-color-text-subtle)]">-</span>
            )}
          </div>
        </div>
        <CompanyAssignmentFields
          title="Available companies"
          companies={companyOptions}
          selection={selection}
          policy={companyAssignment.policy}
          isLoading={isLoadingCompanies}
          loadError={companyError}
          validationError={validationError ?? undefined}
          disabled={isSaving || selfChangeDisabled}
          onChange={(nextSelection) => {
            setSelection(nextSelection);
            setFormError(null);
            setErrorState(null);
          }}
        />
        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" isLoading={isSaving} disabled={!canSave}>
            Save company
          </Button>
        </div>
      </form>
    </Modal>
  );
}

function TwoFactorRequiredField({
  checked,
  disabled,
  policyRequired,
  onChange
}: {
  checked: boolean;
  disabled: boolean;
  policyRequired: boolean;
  onChange: (checked: boolean) => void;
}) {
  return (
    <label className="flex min-h-10 items-center gap-2 self-end text-sm text-[var(--foundation-color-text-muted)]">
      <input
        checked={checked}
        className="h-4 w-4 rounded border-[var(--foundation-color-control-border)]"
        type="checkbox"
        disabled={disabled}
        onChange={(event) => onChange(event.target.checked)}
        data-testid="foundation-users-admin-two-factor-required"
      />
      <span>
        Require 2FA
        {policyRequired ? (
          <span className="ml-1 text-xs text-[var(--foundation-color-text-subtle)]">(policy)</span>
        ) : null}
      </span>
    </label>
  );
}

function TwoFactorStatusBadges({ user }: { user: FoundationAdminUserItem }) {
  return (
    <div className="flex flex-wrap gap-1.5">
      <StatusBadge
        label={user.twoFactorRequired ? "Required" : "Not required"}
        severity={user.twoFactorRequired ? "warning" : "neutral"}
      />
      <StatusBadge
        label={user.twoFactorEnabled ? "Enrolled" : "Not enrolled"}
        severity={user.twoFactorEnabled ? "success" : user.twoFactorRequired ? "error" : "neutral"}
      />
    </div>
  );
}

function CompanyAssignmentFields({
  title,
  companies,
  selection,
  policy,
  isLoading,
  loadError,
  validationError,
  disabled,
  onChange
}: {
  title: string;
  companies: CompanyOption[];
  selection: CompanySelectionValue;
  policy?: FoundationAdminUserCompanyAssignmentPolicy | null;
  isLoading: boolean;
  loadError?: string | null;
  validationError?: string | null;
  disabled?: boolean;
  onChange: (selection: CompanySelectionValue) => void;
}) {
  if (loadError) {
    return <Alert severity="error" title="Companies could not be loaded" message={loadError} />;
  }

  if (isLoading) {
    return <LoadingState label="Loading companies" />;
  }

  if (!companies.length) {
    return <EmptyState title="No active companies found" description="Refresh companies before assigning company context." />;
  }

  const isSingleCompany = isSingleCompanyPolicy(policy);

  return (
    <div className="grid gap-2">
      <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">{title}</h3>
      {isSingleCompany ? (
        <SelectInput
          label="Company"
          value={selection.companyIds[0] ?? ""}
          options={[
            { value: "", label: "Select a company" },
            ...companies.map((company) => ({
              value: company.id,
              label: formatCompanyOption(company)
            }))
          ]}
          required={getMinAssignedCompanies(policy) > 0}
          disabled={disabled}
          onChange={(event) => {
            const value = event.target.value;
            onChange({ companyIds: value ? [value] : [], defaultCompanyId: value || null });
          }}
        />
      ) : (
        <>
          <fieldset className="grid gap-2" disabled={disabled}>
            {companies.map((company) => {
              const checked = selection.companyIds.some((companyId) => isSameId(companyId, company.id));
              return (
                <label
                  className="flex items-start gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]"
                  key={company.id}
                >
                  <input
                    checked={checked}
                    className="mt-1 h-4 w-4 rounded border-[var(--foundation-color-control-border)]"
                    type="checkbox"
                    onChange={(event) => {
                      const nextCompanyIds = event.target.checked
                        ? normalizeCompanyIds([...selection.companyIds, company.id])
                        : selection.companyIds.filter((companyId) => !isSameId(companyId, company.id));
                      const nextDefault = nextCompanyIds.some((companyId) => isSameId(companyId, selection.defaultCompanyId))
                        ? selection.defaultCompanyId
                        : nextCompanyIds[0] ?? null;

                      onChange({ companyIds: nextCompanyIds, defaultCompanyId: nextDefault });
                    }}
                  />
                  <span className="min-w-0 flex-1">
                    <span className="font-medium text-[var(--foundation-color-text)]">{formatCompanyOption(company)}</span>
                    {company.externalCode ? (
                      <span className="mt-1 block text-xs text-[var(--foundation-color-text-subtle)]">
                        External code: {company.externalCode}
                      </span>
                    ) : null}
                  </span>
                </label>
              );
            })}
          </fieldset>
          {selection.companyIds.length ? (
            <SelectInput
              label="Default company"
              value={selection.defaultCompanyId ?? ""}
              options={[
                { value: "", label: "Select a default company" },
                ...companies
                  .filter((company) => selection.companyIds.some((companyId) => isSameId(companyId, company.id)))
                  .map((company) => ({ value: company.id, label: formatCompanyOption(company) }))
              ]}
              required={requiresDefaultCompany(policy)}
              disabled={disabled}
              onChange={(event) => {
                onChange({ ...selection, defaultCompanyId: event.target.value || null });
              }}
            />
          ) : null}
        </>
      )}
      {validationError ? <Alert severity="error" message={validationError} /> : null}
    </div>
  );
}

function validateCreate(values: CreateFormValues): UserFormErrors {
  const errors: UserFormErrors = {};

  if (!values.userName.trim()) {
    errors.userName = "User name is required.";
  }

  if (!values.email.trim()) {
    errors.email = "Email is required.";
  }

  if (!values.password) {
    errors.password = "Temporary password is required.";
  } else if (values.password.length < 12) {
    errors.password = "Temporary password must be at least 12 characters.";
  } else if (values.password.includes("$")) {
    errors.password = "Temporary password contains a disallowed character.";
  }

  if (!values.confirmPassword) {
    errors.confirmPassword = "Confirm the temporary password.";
  } else if (values.confirmPassword !== values.password) {
    errors.confirmPassword = "Passwords must match.";
  }

  return errors;
}

function validateInvite(values: InviteFormValues): UserFormErrors {
  const errors: UserFormErrors = {};

  if (!values.userName.trim()) {
    errors.userName = "User name is required.";
  }

  if (!values.email.trim()) {
    errors.email = "Email is required.";
  }

  return errors;
}

function validateEdit(values: EditFormValues, user: FoundationAdminUserItem): UserFormErrors {
  const errors: UserFormErrors = {};

  if (!user.concurrencyStamp) {
    errors.form = "This user is missing a concurrency token. Refresh and try again.";
  }

  if (!values.email.trim()) {
    errors.email = "Email is required.";
  }

  return errors;
}

function toEditValues(user: FoundationAdminUserItem): EditFormValues {
  return {
    email: user.email ?? "",
    displayName: user.displayName ?? "",
    firstName: user.firstName ?? "",
    lastName: user.lastName ?? "",
    isActive: user.isActive !== false
  };
}

function toLifecycleUpdateInput(
  user: FoundationAdminUserItem,
  isActive: boolean
): FoundationAdminUserLifecycleUpdateInput {
  return {
    concurrencyStamp: user.concurrencyStamp ?? "",
    isActive
  };
}

function resolveRequestedTwoFactorRequired(
  requested: boolean,
  policy?: FoundationAdminUserTwoFactorPolicy | null
) {
  return isTwoFactorRequiredByPolicy(policy) || requested;
}

function isTwoFactorRequiredByPolicy(policy?: FoundationAdminUserTwoFactorPolicy | null) {
  return policy?.requireForAllUsers === true;
}

function formatRequireTwoFactorAllResult(result: FoundationAdminRequireTwoFactorForUsersResult) {
  return `2FA required for ${result.updatedUserCount} user(s); ${result.alreadyRequiredUserCount} already required, ${result.skippedInactiveUserCount} inactive skipped, ${result.skippedDeletedUserCount} deleted skipped.`;
}

function formatUserLabel(user: FoundationAdminUserItem) {
  const displayName = user.displayName || user.userName || user.email || user.id;
  const email = user.email && user.email !== displayName ? ` (${user.email})` : "";
  return `${displayName}${email}`;
}

function getUserActionTrace(
  user: FoundationAdminUserItem,
  currentUserId: string | null,
  mutations?: FoundationAdminUserMutationConfig
) {
  const isSelf = isSameId(user.id, currentUserId);
  const isDeleted = user.isDeleted === true;
  const isActive = user.isActive !== false;
  const isLocked = isUserLocked(user);
  const pendingInvitation = isPendingInvitation(user);
  const hasDisableMutation = Boolean(mutations?.disable);
  const hasUnlockMutation = Boolean(mutations?.unlock);
  const hasSoftDeleteMutation = Boolean(mutations?.softDelete);
  const hasResetTwoFactorMutation = Boolean(mutations?.resetTwoFactor);
  const hasEnableMutation = Boolean(mutations?.enable);
  const hasRestoreMutation = Boolean(mutations?.restore);
  const hasResendActivationMutation = Boolean(mutations?.resendActivation);
  const hasCancelInvitationMutation = Boolean(mutations?.cancelInvitation);

  return {
    hasDisableMutation,
    hasUnlockMutation,
    hasSoftDeleteMutation,
    hasResetTwoFactorMutation,
    hasResendActivationMutation,
    hasCancelInvitationMutation,
    isSelf,
    isDeleted,
    isActive,
    isLocked,
    isPendingInvitation: pendingInvitation,
    canSeeDisable: hasDisableMutation && !isDeleted && isActive,
    canSeeUnlock: hasUnlockMutation && !isDeleted && isLocked,
    canSeeSoftDelete: hasSoftDeleteMutation && !isDeleted,
    canSeeResetTwoFactor: hasResetTwoFactorMutation && !isDeleted,
    canSeeEnable: hasEnableMutation && !isDeleted && !isActive && !pendingInvitation,
    canSeeRestore: hasRestoreMutation && isDeleted,
    canSeeResendActivation: hasResendActivationMutation && pendingInvitation,
    canSeeCancelInvitation: hasCancelInvitationMutation && pendingInvitation
  };
}

function isUserLocked(user: FoundationAdminUserItem) {
  return user.isLocked === true || normalizeUserLifecycleStatus(user.lifecycleStatus) === "Locked";
}

function isPendingInvitation(user: FoundationAdminUserItem) {
  if (normalizeUserLifecycleStatus(user.lifecycleStatus) === "Invited") {
    return true;
  }

  return (
    user.isActive === false &&
    user.emailConfirmed === false &&
    !user.invitationAcceptedAtUtc &&
    !user.activationRevokedAtUtc &&
    Boolean(user.invitationSentAtUtc || user.activationExpiresAtUtc)
  );
}

function normalizeUserLifecycleStatus(value?: string | number | null) {
  if (value === null || value === undefined) {
    return "";
  }

  if (typeof value === "number") {
    if (value === 1) {
      return "Invited";
    }

    if (value === 4) {
      return "Locked";
    }

    return String(value);
  }

  const lowered = value.trim().toLocaleLowerCase();
  if (lowered === "invited") {
    return "Invited";
  }

  return lowered === "locked" ? "Locked" : value.trim();
}

function normalizeRoleNames(roleNames?: string[] | null) {
  return (
    roleNames
      ?.map((role) => role?.trim())
      .filter((role): role is string => Boolean(role))
      .filter((role, index, roles) => roles.findIndex((candidate) => isSameRoleName(candidate, role)) === index) ?? []
  );
}

function mergeRoleOptions(roles: FoundationAdminRoleItem[], selectedRoleNames: string[]): RoleOption[] {
  const activeRoles = roles
    .filter((role) => role.name && role.isActive !== false && role.isDeleted !== true)
    .map<RoleOption>((role) => ({
      name: role.name!,
      displayName: role.displayName || role.name!,
      description: role.description,
      isSystemRole: role.isSystemRole
    }));

  const missingSelectedRoles = selectedRoleNames
    .filter((roleName) => !activeRoles.some((role) => isSameRoleName(role.name, roleName)))
    .map<RoleOption>((roleName) => ({
      name: roleName,
      displayName: roleName,
      description: "This assigned role was not returned by the active role list.",
      isUnavailable: true
    }));

  return [...activeRoles, ...missingSelectedRoles].sort((left, right) => left.displayName.localeCompare(right.displayName));
}

function hasSameRoleSet(left?: string[] | null, right?: string[] | null) {
  const leftRoles = normalizeRoleNames(left);
  const rightRoles = normalizeRoleNames(right);

  return leftRoles.length === rightRoles.length && leftRoles.every((role) => rightRoles.some((candidate) => isSameRoleName(candidate, role)));
}

function hasElevatedRoleChange(previous?: string[] | null, next?: string[] | null) {
  const previousElevated = elevatedRoleNames.filter((role) => previous?.some((candidate) => isSameRoleName(candidate, role)));
  const nextElevated = elevatedRoleNames.filter((role) => next?.some((candidate) => isSameRoleName(candidate, role)));
  return !hasSameRoleSet(previousElevated, nextElevated);
}

function isElevatedRoleName(roleName: string) {
  return elevatedRoleNames.some((role) => isSameRoleName(role, roleName));
}

function toCompanySelection(user: FoundationAdminUserItem): CompanySelectionValue {
  const companyIds = normalizeCompanyIds(user.companies?.map((company) => company.id ?? "") ?? []);
  const defaultCompanyId =
    user.defaultCompanyId ||
    user.companies?.find((company) => company.isDefault)?.id ||
    (companyIds.length === 1 ? companyIds[0] : null);

  return {
    companyIds,
    defaultCompanyId: defaultCompanyId && companyIds.some((companyId) => isSameId(companyId, defaultCompanyId))
      ? defaultCompanyId
      : null
  };
}

function normalizeCompanyIds(companyIds?: Array<string | null | undefined> | null) {
  return (
    companyIds
      ?.map((companyId) => companyId?.trim())
      .filter((companyId): companyId is string => Boolean(companyId))
      .filter((companyId, index, ids) => ids.findIndex((candidate) => isSameId(candidate, companyId)) === index) ?? []
  );
}

function mergeCompanyOptions(
  companies: FoundationAdminCompanyItem[],
  assignedCompanies?: FoundationAdminCompanyAssignment[] | null
): CompanyOption[] {
  const activeCompanies = companies
    .filter(isActiveCompany)
    .map<CompanyOption>((company) => ({
      id: company.id,
      name: company.name || company.id,
      displayName: company.displayName || company.name || company.id,
      externalCode: company.externalCode
    }));

  const missingAssignedCompanies =
    assignedCompanies
      ?.filter((company) => company.id && !activeCompanies.some((candidate) => isSameId(candidate.id, company.id)))
      .map<CompanyOption>((company) => ({
        id: company.id!,
        name: company.name || company.id!,
        displayName: company.displayName || company.name || company.id!,
        isUnavailable: true
      })) ?? [];

  return [...activeCompanies, ...missingAssignedCompanies].sort((left, right) =>
    formatCompanyOption(left).localeCompare(formatCompanyOption(right))
  );
}

function validateCompanySelection(
  selection: CompanySelectionValue,
  policy: FoundationAdminUserCompanyAssignmentPolicy | null | undefined,
  activeCompanies: FoundationAdminCompanyItem[]
) {
  const companyIds = normalizeCompanyIds(selection.companyIds);
  const min = getMinAssignedCompanies(policy);
  const max = getMaxAssignedCompanies(policy);

  if (companyIds.length < min || (max !== null && companyIds.length > max)) {
    return companyCountPolicyMessage(min, max);
  }

  if (requiresDefaultCompany(policy) && !selection.defaultCompanyId) {
    return "A default company is required.";
  }

  if (
    selection.defaultCompanyId &&
    defaultCompanyMustBeAssigned(policy) &&
    !companyIds.some((companyId) => isSameId(companyId, selection.defaultCompanyId))
  ) {
    return "Default company must be one of the assigned companies.";
  }

  const activeCompanyIds = activeCompanies.filter(isActiveCompany).map((company) => company.id);
  if (companyIds.some((companyId) => !activeCompanyIds.some((activeCompanyId) => isSameId(activeCompanyId, companyId)))) {
    return "Select an active company from the loaded company list.";
  }

  return null;
}

function hasSameCompanySelection(left: CompanySelectionValue, right: CompanySelectionValue) {
  const leftCompanyIds = normalizeCompanyIds(left.companyIds);
  const rightCompanyIds = normalizeCompanyIds(right.companyIds);

  return (
    leftCompanyIds.length === rightCompanyIds.length &&
    leftCompanyIds.every((companyId) => rightCompanyIds.some((candidate) => isSameId(candidate, companyId))) &&
    normalizeOptionalId(left.defaultCompanyId) === normalizeOptionalId(right.defaultCompanyId)
  );
}

function isActiveCompany(company: FoundationAdminCompanyItem) {
  return Boolean(company.id) && company.isActive !== false && company.isDeleted !== true && company.isAssignable !== false && !isGroupCompanyKind(company.kind);
}

function isGroupCompanyKind(kind: FoundationAdminCompanyItem["kind"] | number | string | null | undefined) {
  return kind === 2 || kind === "Group";
}

function formatCompanyOption(company: CompanyOption) {
  const label = company.displayName || company.name || company.id;
  const code = company.externalCode ? ` (${company.externalCode})` : "";
  const status = company.isUnavailable ? " - unavailable" : "";
  return `${label}${code}${status}`;
}

function getMinAssignedCompanies(policy?: FoundationAdminUserCompanyAssignmentPolicy | null) {
  return Math.max(0, policy?.minAssignedCompanies ?? 0);
}

function getMaxAssignedCompanies(policy?: FoundationAdminUserCompanyAssignmentPolicy | null) {
  return policy?.maxAssignedCompanies === null || policy?.maxAssignedCompanies === undefined
    ? null
    : Math.max(0, policy.maxAssignedCompanies);
}

function requiresDefaultCompany(policy?: FoundationAdminUserCompanyAssignmentPolicy | null) {
  return policy?.requireDefaultCompany === true;
}

function defaultCompanyMustBeAssigned(policy?: FoundationAdminUserCompanyAssignmentPolicy | null) {
  return policy?.defaultCompanyMustBeAssigned !== false;
}

function allowsSelfCompanyAssignment(policy?: FoundationAdminUserCompanyAssignmentPolicy | null) {
  return policy?.allowSelfCompanyAssignment === true;
}

function isSingleCompanyPolicy(policy?: FoundationAdminUserCompanyAssignmentPolicy | null) {
  return getMaxAssignedCompanies(policy) === 1;
}

function companyAssignmentActionLabel(policy?: FoundationAdminUserCompanyAssignmentPolicy | null) {
  return isSingleCompanyPolicy(policy) ? "Manage company" : "Manage companies";
}

function companyCountPolicyMessage(min: number, max: number | null) {
  if (max !== null && min === max) {
    return min === 1 ? "Exactly one company must be assigned." : `Exactly ${min} companies must be assigned.`;
  }

  if (max !== null && min > 0) {
    return `Between ${min} and ${max} companies must be assigned.`;
  }

  if (min > 0) {
    return min === 1 ? "At least one company must be assigned." : `At least ${min} companies must be assigned.`;
  }

  return max === 1 ? "At most one company may be assigned." : `At most ${max} companies may be assigned.`;
}

function isSameCompanyLabel(left?: string | null, right?: string | null) {
  return Boolean(left && right && left.toLocaleLowerCase() === right.toLocaleLowerCase());
}

function isSameRoleName(left?: string | null, right?: string | null) {
  return left?.toLocaleLowerCase() === right?.toLocaleLowerCase();
}

function isSameId(left?: string | null, right?: string | null) {
  return Boolean(left && right && left.toLocaleLowerCase() === right.toLocaleLowerCase());
}

function normalizeOptionalId(value?: string | null) {
  return value?.trim().toLocaleLowerCase() ?? "";
}

function mutationActionLabel(mode: MutationMode) {
  switch (mode) {
    case "create":
      return "create Foundation users";
    case "invite":
      return "invite Foundation users";
    case "update":
      return "update Foundation users";
    case "disable":
      return "disable Foundation users";
    case "enable":
      return "enable Foundation users";
    case "unlock":
      return "unlock Foundation users";
    case "softDelete":
      return "soft-delete Foundation users";
    case "restore":
      return "restore Foundation users";
    case "resetTwoFactor":
      return "reset Foundation user two-factor setup";
    case "requireTwoFactor":
      return "require Foundation user two-factor enrollment";
    case "requireTwoFactorForAll":
      return "require two-factor enrollment for all Foundation users";
    case "resendActivation":
      return "resend Foundation user activation messages";
    case "cancelInvitation":
      return "cancel Foundation user invitations";
    case "assignRoles":
      return "assign Foundation user roles";
    case "assignCompanies":
      return "assign Foundation user companies";
  }
}

function toMutationError(error: unknown, mode: MutationMode): MutationErrorState {
  const actionLabel = mutationActionLabel(mode);

  if (error instanceof ApiError) {
    const fieldErrors = mapProblemFieldErrors(error.problem?.errors);
    const controlledMessage = error.problem?.detail || error.problem?.title || error.message;

    if (error.status === 400) {
      return {
        message: controlledMessage || "Check the highlighted fields and try again.",
        fieldErrors,
        isConflict: false
      };
    }

    if (error.status === 401) {
      return {
        message: controlledMessage || "Your session is no longer authorized. Sign in and try again.",
        fieldErrors,
        isConflict: false
      };
    }

    if (error.status === 403) {
      return {
        message: controlledMessage || `You do not have permission to ${actionLabel}.`,
        fieldErrors,
        isConflict: false
      };
    }

    if (error.status === 404) {
      return {
        message: controlledMessage || "This user no longer exists. Refresh and try again.",
        fieldErrors,
        isConflict: false
      };
    }

    if (error.status === 409) {
      return {
        message: "This user changed since you opened it. Refresh and try again.",
        fieldErrors,
        isConflict: true
      };
    }

    if (error.status >= 500) {
      return {
        message: controlledMessage || "The Foundation API could not save this user.",
        fieldErrors,
        isConflict: false
      };
    }

    return {
      message: controlledMessage || getApiErrorMessage(error),
      fieldErrors,
      isConflict: false
    };
  }

  return {
    message: getApiErrorMessage(error),
    fieldErrors: {},
    isConflict: false
  };
}

function mapProblemFieldErrors(errors?: Record<string, string[]>): UserFormErrors {
  if (!errors) {
    return {};
  }

  return Object.entries(errors).reduce<UserFormErrors>((mapped, [field, messages]) => {
    const key = normalizeFieldName(field);
    const message = messages.filter(Boolean).join(" ");

    if (key && message) {
      mapped[key] = message;
    } else if (message) {
      mapped.form = mapped.form ? `${mapped.form} ${message}` : message;
    }

    return mapped;
  }, {});
}

function normalizeFieldName(field: string): UserFormField | null {
  const normalized = field.split(".").pop()?.replace(/[^a-z0-9]/gi, "").toLowerCase();

  switch (normalized) {
    case "username":
      return "userName";
    case "email":
      return "email";
    case "displayname":
      return "displayName";
    case "firstname":
      return "firstName";
    case "lastname":
      return "lastName";
    case "password":
      return "password";
    case "confirmpassword":
      return "confirmPassword";
    case "concurrencystamp":
      return "concurrencyStamp";
    case "rolenames":
      return "roleNames";
    case "companyid":
    case "companyids":
      return "companyIds";
    case "defaultcompanyid":
      return "defaultCompanyId";
    case "twofactorrequired":
      return "twoFactorRequired";
    default:
      return null;
  }
}

function emptyToNull(value: string) {
  const trimmed = value.trim();
  return trimmed ? trimmed : null;
}

function companyLabels(user: FoundationAdminUserItem) {
  return (
    user.companies
      ?.map((company) => company.displayName || company.name || company.id || "")
      .filter(Boolean) ?? []
  );
}
