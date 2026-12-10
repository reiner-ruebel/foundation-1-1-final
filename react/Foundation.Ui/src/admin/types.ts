import type { ReactNode } from "react";
import type { PermissionRequirement } from "../auth/permissionModel";

export type FoundationAdminStatus = {
  isActive?: boolean | null;
  isDeleted?: boolean | null;
  lifecycleStatus?: string | number | null;
};

export type FoundationAdminUserItem = FoundationAdminStatus & {
  id: string;
  userName?: string | null;
  displayName?: string | null;
  email?: string | null;
  firstName?: string | null;
  lastName?: string | null;
  roles?: string[];
  companies?: FoundationAdminCompanyAssignment[];
  defaultCompanyId?: string | null;
  defaultCompanyName?: string | null;
  twoFactorEnabled?: boolean | null;
  twoFactorRequired?: boolean | null;
  twoFactorRequiredAtUtc?: string | null;
  twoFactorEnrollmentCompletedAtUtc?: string | null;
  emailConfirmed?: boolean | null;
  isLocked?: boolean | null;
  lockoutEndUtc?: string | null;
  accessFailedCount?: number | null;
  concurrencyStamp?: string | null;
  createdAtUtc?: string | null;
  updatedAtUtc?: string | null;
  invitationSentAtUtc?: string | null;
  invitationAcceptedAtUtc?: string | null;
  activationExpiresAtUtc?: string | null;
  activationRevokedAtUtc?: string | null;
  invitationDeliveryMessageId?: string | null;
};

export type FoundationAdminCompanyAssignment = {
  id?: string | null;
  name?: string | null;
  displayName?: string | null;
  isDefault?: boolean | null;
};

export type FoundationAdminRoleItem = FoundationAdminStatus & {
  id: string;
  name?: string | null;
  displayName?: string | null;
  description?: string | null;
  permissions?: string[];
  userCount?: number | null;
  permissionCount?: number | null;
  isSystemRole?: boolean | null;
  concurrencyStamp?: string | null;
  createdAtUtc?: string | null;
  updatedAtUtc?: string | null;
};

export type FoundationAdminRoleDetailResolver = (
  role: FoundationAdminRoleItem
) => Promise<FoundationAdminRoleItem>;

export type FoundationAdminRoleDisplayMode = "cards" | "table";

export type FoundationAdminRoleLifecycleFilter = "active" | "inactive" | "deleted";

export type FoundationAdminRoleTypeFilter = "all" | "system" | "custom";

export type FoundationAdminRoleActionTrace = {
  canSeePermissionAssignment: boolean;
  canSeeRestore: boolean;
  canSeeSoftDelete: boolean;
  hasPermissionAssignmentMutation: boolean;
  hasRestoreMutation: boolean;
  hasSoftDeleteMutation: boolean;
  isDeleted: boolean;
  isSystemRole: boolean;
};

export type FoundationAdminRoleCatalogueRenderProps = {
  actions: {
    clearFilters: () => void;
    createRole: () => void;
    editRole: (role: FoundationAdminRoleItem) => Promise<FoundationAdminRoleItem | null>;
    managePermissions: (role: FoundationAdminRoleItem) => Promise<FoundationAdminRoleItem | null>;
    refresh: () => void;
    restoreRole: (role: FoundationAdminRoleItem) => Promise<FoundationAdminRoleItem | null>;
    selectRole: (role: FoundationAdminRoleItem) => void;
    setDisplayMode: (value: FoundationAdminRoleDisplayMode) => void;
    setLifecycleStatus: (value: FoundationAdminRoleLifecycleFilter) => void;
    setPageIndex: (pageIndex: number) => void;
    setRoleType: (value: FoundationAdminRoleTypeFilter) => void;
    setSearchText: (value: string) => void;
    setSort: (field: string, direction?: "asc" | "desc" | null) => void;
    softDeleteRole: (role: FoundationAdminRoleItem) => Promise<FoundationAdminRoleItem | null>;
    viewRole: (role: FoundationAdminRoleItem) => Promise<FoundationAdminRoleItem | null>;
  };
  displayMode: FoundationAdminRoleDisplayMode;
  error: string | null;
  formatters: {
    description: (value: string | null | undefined) => string;
    label: (role: FoundationAdminRoleItem) => string;
    nullable: (value?: string | number | boolean | null) => string;
    roleCount: (value: number | null | undefined) => string;
  };
  getActionTrace: (role: FoundationAdminRoleItem) => FoundationAdminRoleActionTrace;
  getUserCountHref: (role: FoundationAdminRoleItem) => string | null;
  hasRoleFilters: boolean;
  isLoading: boolean;
  isResolvingDetail: boolean;
  resolvingRoleId: string | null;
  detailResolutionError: string | null;
  items: FoundationAdminRoleItem[];
  lifecycleStatus: FoundationAdminRoleLifecycleFilter;
  mutations?: FoundationAdminRoleMutationConfig;
  navigation?: FoundationAdminRoleNavigationConfig;
  roleActionMutationKeys: string;
  roleType: FoundationAdminRoleTypeFilter;
  searchText: string;
  selectedItem: FoundationAdminRoleItem | null;
  skip: number;
  sortDirection: "asc" | "desc";
  sortField: string;
  take: number;
  totalCount: number;
  visualConfig?: FoundationAdminRoleVisualConfig;
};

export type FoundationAdminRoleVisualTone = "blue" | "green" | "amber" | "violet" | "rose" | "slate";

export type FoundationAdminRoleVisualMarker = {
  icon?: ReactNode;
  label?: string;
  tone?: FoundationAdminRoleVisualTone;
};

export type FoundationAdminRoleVisualConfig = {
  getMarker?: (role: FoundationAdminRoleItem) => FoundationAdminRoleVisualMarker | null | undefined;
};

export type FoundationAdminRoleNavigationConfig = {
  getUserCountHref?: (role: FoundationAdminRoleItem) => string | null | undefined;
};

/** Explicitly retains, clears, or replaces an optional value during a partial update. */
export type FoundationOptionalFieldUpdate<TValue> =
  | { intent: "keep" }
  | { intent: "clear" }
  | { intent: "set"; value: TValue };

export type FoundationAdminRoleCreateInput = {
  name: string;
  description?: string | null;
  isActive: boolean;
};

export type FoundationAdminRoleUpdateInput = {
  concurrencyStamp: string;
  name: string;
  description: FoundationOptionalFieldUpdate<string>;
  isActive: boolean;
};

export type FoundationAdminRoleFormMode = "create" | "update";

export type FoundationAdminRoleFormField = "name" | "description" | "isActive" | "form";

export type FoundationAdminRoleFormValues = {
  name: string;
  description: string;
  isActive: boolean;
};

export type FoundationAdminRoleFormErrors = Partial<Record<FoundationAdminRoleFormField, string>>;

export type FoundationAdminRoleWorkflowMutationError = {
  message: string;
  isConflict: boolean;
};

/** Presentation-only state for a role create/update workflow. Validation and mutation rules stay in Foundation UI. */
export type FoundationAdminRoleFormWorkflowProps = {
  mode: FoundationAdminRoleFormMode;
  open: boolean;
  title: string;
  description: string;
  roleLabel?: string;
  values: FoundationAdminRoleFormValues;
  fieldErrors: FoundationAdminRoleFormErrors;
  mutationError: FoundationAdminRoleWorkflowMutationError | null;
  isDirty: boolean;
  isSubmitting: boolean;
  isNameLocked: boolean;
  nameHint?: string;
  isActiveLocked: boolean;
  activeHint?: string;
  restrictionNotice?: string;
  focusTarget: FoundationAdminRoleFormField | null;
  focusRequestId: number;
  onNameChange: (value: string) => void;
  onDescriptionChange: (value: string) => void;
  onActiveChange: (value: boolean) => void;
  onSubmit: () => void;
  onRequestClose: () => void;
  onRefresh?: () => void;
};

export type FoundationAdminRoleLifecycleMode = "softDelete" | "restore";

/** Presentation-only state for a role lifecycle workflow. Confirmation and mutation rules stay in Foundation UI. */
export type FoundationAdminRoleLifecycleWorkflowProps = {
  mode: FoundationAdminRoleLifecycleMode;
  open: boolean;
  title: string;
  description: string;
  roleLabel: string;
  consequence: string;
  confirmationPhrase: string;
  confirmationValue: string;
  confirmationError?: string;
  mutationError: FoundationAdminRoleWorkflowMutationError | null;
  isSubmitting: boolean;
  canSubmit: boolean;
  onConfirmationValueChange: (value: string) => void;
  onConfirm: () => void;
  onRequestClose: () => void;
};

export type FoundationAdminRoleWorkflowRenderers = {
  renderForm?: (props: FoundationAdminRoleFormWorkflowProps) => ReactNode;
  renderLifecycle?: (props: FoundationAdminRoleLifecycleWorkflowProps) => ReactNode;
  renderPermissionAssignment?: (props: FoundationAdminRolePermissionWorkflowProps) => ReactNode;
};

export type FoundationPermissionDefinitionItem = {
  id?: string | null;
  name: string;
  displayName?: string | null;
  description?: string | null;
  group?: string | null;
  isSystemPermission?: boolean | null;
  isActive?: boolean | null;
  isDeleted?: boolean | null;
};

export type FoundationAdminRolePermissionAssignmentInput = {
  permissionNames: string[];
};

export type FoundationAdminRolePermissionNode = {
  id: string;
  kind: "group" | "area" | "permission";
  label: string;
  count?: number;
  key?: string;
  description?: string;
  isHighImpact?: boolean;
  isUnavailable?: boolean;
  unavailableReason?: string;
  selectable?: boolean;
  children?: FoundationAdminRolePermissionNode[];
};

export type FoundationAdminRolePermissionChangeItem = {
  key: string;
  label?: string;
  text: string;
};

export type FoundationAdminRolePermissionWorkflowError = {
  message: string;
  isConflict: boolean;
  isForbidden: boolean;
};

/** Presentation-only state for role permission assignment. All rules and mutation decisions stay in Foundation UI. */
export type FoundationAdminRolePermissionWorkflowProps = {
  open: boolean;
  roleLabel: string;
  permissionCount: number;
  treeItems: FoundationAdminRolePermissionNode[];
  currentPermissionNames: string[];
  selectedPermissionNames: string[];
  expandedNodeIds: string[];
  searchQuery: string;
  selectedCount: number;
  addedCount: number;
  removedCount: number;
  addedItems: FoundationAdminRolePermissionChangeItem[];
  removedItems: FoundationAdminRolePermissionChangeItem[];
  highImpactChanges: string[];
  isClearAll: boolean;
  adminGuardError: string | null;
  loadError: FoundationAdminRolePermissionWorkflowError | null;
  mutationError: FoundationAdminRolePermissionWorkflowError | null;
  isLoading: boolean;
  isSubmitting: boolean;
  canSave: boolean;
  requiresCriticalConfirmation: boolean;
  confirmationOpen: boolean;
  confirmationPhrase: string;
  confirmationValue: string;
  onCheckedPermissionNamesChange: (permissionNames: string[]) => void;
  onExpandedNodeIdsChange: (nodeIds: string[]) => void;
  onSearchQueryChange: (query: string) => void;
  onRetryLoad: () => void;
  onRequestSave: () => void;
  onConfirmationOpenChange: (open: boolean) => void;
  onConfirmationValueChange: (value: string) => void;
  onConfirmSave: () => void;
  onRequestClose: () => void;
};

export type FoundationAdminRolePermissionAssignmentConfig = {
  required?: PermissionRequirement | null;
  loadPermissions: () => Promise<FoundationPermissionDefinitionItem[]>;
  onSubmit: (
    role: FoundationAdminRoleItem,
    input: FoundationAdminRolePermissionAssignmentInput
  ) => Promise<FoundationAdminRoleItem>;
};

export type FoundationAdminRoleMutationConfig = {
  create?: {
    required?: PermissionRequirement | null;
    onSubmit: (input: FoundationAdminRoleCreateInput) => Promise<FoundationAdminRoleItem>;
  };
  update?: {
    required?: PermissionRequirement | null;
    onSubmit: (role: FoundationAdminRoleItem, input: FoundationAdminRoleUpdateInput) => Promise<FoundationAdminRoleItem>;
  };
  softDelete?: {
    required?: PermissionRequirement | null;
    onSubmit: (role: FoundationAdminRoleItem) => Promise<void>;
  };
  restore?: {
    required?: PermissionRequirement | null;
    onSubmit: (role: FoundationAdminRoleItem) => Promise<void>;
  };
  permissionAssignment?: FoundationAdminRolePermissionAssignmentConfig;
  onSuccess?: (role?: FoundationAdminRoleItem | null) => void;
};

export type FoundationAdminCompanyNodeKind = "Company" | "Group";
export type FoundationAdminCompanyKindValue = FoundationAdminCompanyNodeKind | 1 | 2;

export type FoundationAdminCompanyItem = FoundationAdminStatus & {
  id: string;
  name?: string | null;
  displayName?: string | null;
  externalCode?: string | null;
  kind?: FoundationAdminCompanyKindValue | null;
  isAssignable?: boolean | null;
  parentCompanyId?: string | null;
  parentCompanyName?: string | null;
  childCount?: number | null;
  assignedUserCount?: number | null;
  branchCompanyCount?: number | null;
  branchAssignedUserCount?: number | null;
  descendantCompanyCount?: number | null;
  descendantGroupCount?: number | null;
  concurrencyStamp?: string | null;
  createdAtUtc?: string | null;
  updatedAtUtc?: string | null;
};

export type FoundationAdminCompanyTreeNodeItem = FoundationAdminCompanyItem & {
  depth?: number | null;
  childCount?: number | null;
  assignedUserCount?: number | null;
  branchCompanyCount?: number | null;
  branchAssignedUserCount?: number | null;
  descendantCompanyCount?: number | null;
  descendantGroupCount?: number | null;
  isSearchMatch?: boolean | null;
  hasSearchMatch?: boolean | null;
  children?: FoundationAdminCompanyTreeNodeItem[];
};

export type FoundationCompanyMetadataTarget = Pick<
  FoundationAdminCompanyItem,
  "id" | "isActive" | "isDeleted"
>;

export type FoundationCompanyMetadataValueType = "String" | "Boolean" | "Integer" | "Decimal" | "Enum" | "Json";

export type FoundationCompanyMetadataValueSource = "ExplicitCompanyValue" | "DefinitionDefault" | "Unavailable";

export type FoundationCompanyMetadataDefinitionDto = {
  appId: string;
  key: string;
  namespace?: string | null;
  category?: string | null;
  displayName: string;
  description?: string | null;
  valueType: FoundationCompanyMetadataValueType;
  defaultValueJson?: string | null;
  allowedValues: string[];
  minimumInteger?: number | null;
  maximumInteger?: number | null;
  minimumDecimal?: number | null;
  maximumDecimal?: number | null;
  decimalScale?: number | null;
  isRequired: boolean;
  isSensitive: boolean;
  isVisibleInAdmin: boolean;
  isEditableInAdmin: boolean;
  sortOrder: number;
  schemaVersion: number;
};

export type FoundationResolvedCompanyMetadataDto = {
  definition: FoundationCompanyMetadataDefinitionDto;
  companyId: string;
  effectiveValueJson?: string | null;
  source: FoundationCompanyMetadataValueSource;
  hasExplicitValue: boolean;
  explicitValueJson?: string | null;
  explicitValueId?: string | null;
  updatedByUserId?: string | null;
  createdAtUtc?: string | null;
  updatedAtUtc?: string | null;
  concurrencyStamp?: string | null;
  isAvailable: boolean;
};

export type FoundationCompanyMetadataValueUpdateInput = {
  companyId: string;
  appId: string;
  key: string;
  valueJson?: string | null;
  expectedValueType?: FoundationCompanyMetadataValueType | null;
  concurrencyStamp?: string | null;
};

export type FoundationCompanyMetadataValueClearInput = {
  companyId: string;
  appId: string;
  key: string;
  concurrencyStamp?: string | null;
};

export type FoundationAdminCompanyMetadataConfig = {
  appId: string;
  getDefinitions: (appId: string) => Promise<FoundationCompanyMetadataDefinitionDto[]>;
  listValues: (companyId: string, appId: string) => Promise<FoundationResolvedCompanyMetadataDto[]>;
  setValue: (input: FoundationCompanyMetadataValueUpdateInput) => Promise<FoundationResolvedCompanyMetadataDto>;
  clearValue: (input: FoundationCompanyMetadataValueClearInput) => Promise<FoundationResolvedCompanyMetadataDto>;
};

export type FoundationAdminCompanyCreateInput = {
  name: string;
  kind?: FoundationAdminCompanyNodeKind;
  parentCompanyId?: string | null;
  displayName?: string | null;
  externalCode?: string | null;
  isActive: boolean;
};

export type FoundationAdminCompanyTreeConfig = {
  nodes: FoundationAdminCompanyTreeNodeItem[];
  selectedNodeId?: string | null;
  isLoading: boolean;
  error?: string | null;
  includeDeleted: boolean;
  includeInactive: boolean;
  onRefresh: () => void;
  onSelect: (company: FoundationAdminCompanyItem) => void;
};

export type FoundationAdminCompanyUpdateInput = {
  concurrencyStamp: string;
  name: string;
  displayName?: string | null;
  externalCode?: string | null;
  isActive: boolean;
};

export type FoundationAdminCompanyMutationConfig = {
  create?: {
    required?: PermissionRequirement | null;
    onSubmit: (input: FoundationAdminCompanyCreateInput) => Promise<FoundationAdminCompanyItem>;
  };
  update?: {
    required?: PermissionRequirement | null;
    onSubmit: (
      company: FoundationAdminCompanyItem,
      input: FoundationAdminCompanyUpdateInput
    ) => Promise<FoundationAdminCompanyItem>;
  };
  softDelete?: {
    required?: PermissionRequirement | null;
    onSubmit: (company: FoundationAdminCompanyItem) => Promise<void>;
  };
  restore?: {
    required?: PermissionRequirement | null;
    onSubmit: (company: FoundationAdminCompanyItem) => Promise<void>;
  };
  onSuccess?: (company?: FoundationAdminCompanyItem | null) => void;
};

export type FoundationAdminPanelCommonProps<TItem> = {
  items: TItem[];
  selectedItem: TItem | null;
  totalCount: number;
  skip: number;
  take: number;
  searchText: string;
  includeDeleted: boolean;
  isLoading: boolean;
  isForbidden?: boolean;
  error?: string | null;
  queryControls?: ReactNode;
  sortField?: string | null;
  sortDirection?: "asc" | "desc" | null;
  onSearchTextChange: (value: string) => void;
  onIncludeDeletedChange: (value: boolean) => void;
  onRefresh: () => void;
  onSelect: (item: TItem) => void;
  onPageIndexChange?: (pageIndex: number) => void;
  onSortChange?: (field: string, direction?: "asc" | "desc" | null) => void;
  onNextPage: () => void;
  onPreviousPage: () => void;
};

export type FoundationAdminDetailField = {
  label: string;
  value: ReactNode;
};

export type FoundationAdminAccountAssistanceAction = {
  id: string;
  label: string;
  statusLabel: string;
  statusSeverity?: "neutral" | "info" | "success" | "warning" | "error";
  description: string;
  disabledReason?: string;
  actionLabel?: string;
  required?: PermissionRequirement | null;
  permissionDeniedReason?: string;
  onSelect?: (user: FoundationAdminUserItem) => void;
};

export type FoundationAdminAccountAssistanceConfig = {
  required?: PermissionRequirement | null;
  note?: string;
  actions: FoundationAdminAccountAssistanceAction[];
};

export type FoundationAdminUserProfileUpdateInput = {
  concurrencyStamp: string;
  email: string;
  displayName?: string | null;
  firstName?: string | null;
  lastName?: string | null;
  isActive: boolean;
};

export type FoundationAdminUserLifecycleUpdateInput = {
  concurrencyStamp: string;
  isActive: boolean;
};

export type FoundationAdminUserCreateInput = {
  userName: string;
  email: string;
  password: string;
  displayName?: string | null;
  firstName?: string | null;
  lastName?: string | null;
  isActive: boolean;
  roles: string[];
  companyIds: string[];
  defaultCompanyId?: string | null;
  twoFactorRequired?: boolean | null;
};

export type FoundationAdminUserInviteInput = {
  userName: string;
  email: string;
  displayName?: string | null;
  firstName?: string | null;
  lastName?: string | null;
  roles: string[];
  companyIds: string[];
  defaultCompanyId?: string | null;
  twoFactorRequired?: boolean | null;
};

export type FoundationAdminUserRoleAssignmentInput = {
  roleNames: string[];
};

export type FoundationAdminUserCompanyAssignmentInput = {
  companyIds: string[];
  defaultCompanyId?: string | null;
};

export type FoundationAdminUserCompanyAssignmentPolicy = {
  minAssignedCompanies?: number | null;
  maxAssignedCompanies?: number | null;
  requireDefaultCompany?: boolean | null;
  defaultCompanyMustBeAssigned?: boolean | null;
  allowSelfCompanyAssignment?: boolean | null;
};

export type FoundationAdminUserTwoFactorPolicy = {
  requireForAllUsers?: boolean | null;
};

export type FoundationAdminRequireTwoFactorForUsersResult = {
  eligibleUserCount: number;
  updatedUserCount: number;
  alreadyRequiredUserCount: number;
  skippedInactiveUserCount: number;
  skippedDeletedUserCount: number;
};

export type FoundationAdminUserMutationConfig = {
  create?: {
    required?: PermissionRequirement | null;
    onSubmit: (input: FoundationAdminUserCreateInput) => Promise<FoundationAdminUserItem>;
  };
  invite?: {
    required?: PermissionRequirement | null;
    loadRoles?: () => Promise<FoundationAdminRoleItem[]>;
    loadCompanies?: () => Promise<FoundationAdminCompanyItem[]>;
    companyPolicy?: FoundationAdminUserCompanyAssignmentPolicy | null;
    onSubmit: (input: FoundationAdminUserInviteInput) => Promise<FoundationAdminUserItem>;
  };
  resendActivation?: {
    required?: PermissionRequirement | null;
    onSubmit: (user: FoundationAdminUserItem) => Promise<FoundationAdminUserItem>;
  };
  cancelInvitation?: {
    required?: PermissionRequirement | null;
    onSubmit: (user: FoundationAdminUserItem) => Promise<FoundationAdminUserItem>;
  };
  update?: {
    required?: PermissionRequirement | null;
    onSubmit: (
      user: FoundationAdminUserItem,
      input: FoundationAdminUserProfileUpdateInput
    ) => Promise<FoundationAdminUserItem>;
  };
  disable?: {
    required?: PermissionRequirement | null;
    onSubmit: (
      user: FoundationAdminUserItem,
      input: FoundationAdminUserLifecycleUpdateInput
    ) => Promise<FoundationAdminUserItem>;
  };
  enable?: {
    required?: PermissionRequirement | null;
    onSubmit: (
      user: FoundationAdminUserItem,
      input: FoundationAdminUserLifecycleUpdateInput
    ) => Promise<FoundationAdminUserItem>;
  };
  softDelete?: {
    required?: PermissionRequirement | null;
    onSubmit: (user: FoundationAdminUserItem) => Promise<void>;
  };
  restore?: {
    required?: PermissionRequirement | null;
    onSubmit: (user: FoundationAdminUserItem) => Promise<void>;
  };
  resetTwoFactor?: {
    required?: PermissionRequirement | null;
    onSubmit: (user: FoundationAdminUserItem) => Promise<void>;
  };
  unlock?: {
    required?: PermissionRequirement | null;
    onSubmit: (user: FoundationAdminUserItem) => Promise<FoundationAdminUserItem>;
  };
  requireTwoFactor?: {
    required?: PermissionRequirement | null;
    onSubmit: (user: FoundationAdminUserItem) => Promise<FoundationAdminUserItem>;
  };
  requireTwoFactorForAll?: {
    required?: PermissionRequirement | null;
    onSubmit: () => Promise<FoundationAdminRequireTwoFactorForUsersResult>;
  };
  roleAssignment?: {
    required?: PermissionRequirement | null;
    loadRoles: () => Promise<FoundationAdminRoleItem[]>;
    onSubmit: (
      user: FoundationAdminUserItem,
      input: FoundationAdminUserRoleAssignmentInput
    ) => Promise<FoundationAdminUserItem>;
  };
  companyAssignment?: {
    required?: PermissionRequirement | null;
    loadCompanies: () => Promise<FoundationAdminCompanyItem[]>;
    policy?: FoundationAdminUserCompanyAssignmentPolicy | null;
    onSubmit: (
      user: FoundationAdminUserItem,
      input: FoundationAdminUserCompanyAssignmentInput
    ) => Promise<FoundationAdminUserItem>;
  };
  onSuccess?: (user?: FoundationAdminUserItem | null) => void;
};
