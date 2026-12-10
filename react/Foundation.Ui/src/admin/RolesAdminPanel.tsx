import { Eye, KeyRound, LayoutGrid, Pencil, Plus, RefreshCw, Search, Shield, Table2, Trash2, Undo2, X } from "lucide-react";
import { useEffect, useId, useMemo, useRef, useState, type FormEvent, type ReactNode } from "react";
import { ApiError, getApiErrorMessage } from "../api/apiErrors";
import { PermissionGate } from "../auth/PermissionGate";
import type { PermissionRequirement } from "../auth/permissionModel";
import { Alert } from "../components/Alert";
import { BasicTable, type BasicTableColumn } from "../components/BasicTable";
import { Button } from "../components/Button";
import { Card } from "../components/Card";
import { DisplayModeSelector } from "../components/DisplayModeSelector";
import { EmptyState } from "../components/EmptyState";
import { EntityCard, EntityCardCollection } from "../components/EntityCardCollection";
import { LoadingState } from "../components/LoadingState";
import { Modal } from "../components/Modal";
import { SelectInput } from "../components/SelectInput";
import { StatusBadge } from "../components/StatusBadge";
import { TextInput } from "../components/TextInput";
import { useFoundationDateTime } from "../dateTime/FoundationDateTime";
import { AdminDetailPanel } from "./AdminDetailPanel";
import { AdminPagination } from "./AdminPagination";
import {
  adminStatusLabel,
  adminStatusSeverity,
  formatAdminDateTime,
  formatAdminNullable
} from "./adminFormatters";
import {
  formatAdminActionTraceBoolean,
  formatAdminActionTraceLabel,
  formatAdminActionTraceMutationKeys
} from "./adminActionTrace";
import type {
  FoundationAdminPanelCommonProps,
  FoundationAdminRoleDisplayMode,
  FoundationAdminRoleDetailResolver,
  FoundationAdminRoleCreateInput,
  FoundationAdminRoleFormErrors,
  FoundationAdminRoleFormField,
  FoundationAdminRoleFormValues,
  FoundationAdminRoleFormWorkflowProps,
  FoundationAdminRoleActionTrace,
  FoundationAdminRoleCatalogueRenderProps,
  FoundationAdminRoleItem,
  FoundationAdminRoleLifecycleFilter,
  FoundationAdminRoleLifecycleWorkflowProps,
  FoundationAdminRoleMutationConfig,
  FoundationAdminRoleNavigationConfig,
  FoundationAdminRolePermissionChangeItem,
  FoundationAdminRolePermissionAssignmentInput,
  FoundationAdminRolePermissionNode,
  FoundationAdminRolePermissionWorkflowError,
  FoundationAdminRolePermissionWorkflowProps,
  FoundationAdminRoleTypeFilter,
  FoundationAdminRoleUpdateInput,
  FoundationAdminRoleVisualConfig,
  FoundationAdminRoleVisualMarker,
  FoundationAdminRoleVisualTone,
  FoundationAdminRoleWorkflowRenderers,
  FoundationPermissionDefinitionItem
} from "./types";

type RolesAdminPanelProps = FoundationAdminPanelCommonProps<FoundationAdminRoleItem> & {
  displayMode?: FoundationAdminRoleDisplayMode | null;
  renderCatalogue?: (props: FoundationAdminRoleCatalogueRenderProps) => ReactNode;
  successFeedbackMode?: "inline" | "external";
  surfaceVariant?: "default" | "admin";
  lifecycleStatus?: FoundationAdminRoleLifecycleFilter | null;
  mutations?: FoundationAdminRoleMutationConfig;
  navigation?: FoundationAdminRoleNavigationConfig;
  roleType?: FoundationAdminRoleTypeFilter | null;
  visualConfig?: FoundationAdminRoleVisualConfig;
  onDisplayModeChange?: (value: FoundationAdminRoleDisplayMode) => void;
  onLifecycleStatusChange?: (value: FoundationAdminRoleLifecycleFilter) => void;
  onRoleTypeChange?: (value: FoundationAdminRoleTypeFilter) => void;
  onSuccessMessage?: (message: string) => void;
  resolveRoleDetail?: FoundationAdminRoleDetailResolver;
  workflowRenderers?: FoundationAdminRoleWorkflowRenderers;
};

type RoleMutationMode = "create" | "update" | "softDelete" | "restore" | "permissions";

type RoleMutationErrorState = {
  message: string;
  fieldErrors: FoundationAdminRoleFormErrors;
  isConflict: boolean;
};

const defaultRoleManageRequirement: PermissionRequirement = {
  mode: "permission",
  anyOf: ["foundation.roles.manage", "foundation.identity.manage"]
};

const highRiskPermissionNames = new Set([
  "foundation.identity.manage",
  "foundation.roles.manage",
  "foundation.permissions.manage",
  "foundation.users.assignPermissions",
  "foundation.users.assignRoles",
  "foundation.users.assignCompanies",
  "foundation.companies.manage",
  "foundation.users.create",
  "foundation.users.update",
  "foundation.users.disable",
  "foundation.users.restore",
  "foundation.users.resetTwoFactor"
]);

const permissionConfirmationPhrase = "UPDATE PERMISSIONS";

const roleDisplayModeOptions = [
  { value: "cards", label: "Cards", icon: <LayoutGrid className="h-4 w-4" aria-hidden="true" /> },
  { value: "table", label: "Table", icon: <Table2 className="h-4 w-4" aria-hidden="true" /> }
] satisfies Array<{ value: FoundationAdminRoleDisplayMode; label: string; icon: ReactNode }>;

const roleLifecycleOptions = [
  { value: "active", label: "Active" },
  { value: "inactive", label: "Inactive" },
  { value: "deleted", label: "Deleted" }
] satisfies Array<{ value: FoundationAdminRoleLifecycleFilter; label: string }>;

const roleTypeOptions = [
  { value: "all", label: "All roles" },
  { value: "system", label: "System" },
  { value: "custom", label: "Custom" }
] satisfies Array<{ value: FoundationAdminRoleTypeFilter; label: string }>;

const roleSortOptions = [
  { value: "Name:asc", label: "Role name" },
  { value: "CreatedAtUtc:desc", label: "Newest created" },
  { value: "UserCount:desc", label: "Most users" },
  { value: "PermissionCount:desc", label: "Most permissions" },
  { value: "IsSystemRole:desc", label: "System roles first" },
  { value: "Status:asc", label: "Status" }
];

const roleMarkerToneClasses: Record<FoundationAdminRoleVisualTone, string> = {
  amber: "bg-[var(--foundation-color-warning-soft)] text-[var(--foundation-color-warning-text)]",
  blue: "bg-[var(--foundation-color-info-soft)] text-[var(--foundation-color-info-text)]",
  green: "bg-[var(--foundation-color-success-soft)] text-[var(--foundation-color-success-text)]",
  rose: "bg-[var(--foundation-color-error-soft)] text-[var(--foundation-color-error-text)]",
  slate: "bg-[var(--foundation-color-neutral-soft)] text-[var(--foundation-color-neutral-text)]",
  violet: "bg-[var(--foundation-color-primary-soft)] text-[var(--foundation-color-primary)]"
};

export function RolesAdminPanel(props: RolesAdminPanelProps) {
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
    error,
    displayMode: controlledDisplayMode,
    renderCatalogue,
    successFeedbackMode = "inline",
    surfaceVariant = "default",
    lifecycleStatus: controlledLifecycleStatus,
    roleType: controlledRoleType,
    sortField,
    sortDirection,
    visualConfig,
    onSearchTextChange,
    onIncludeDeletedChange,
    onDisplayModeChange,
    onLifecycleStatusChange,
    onRoleTypeChange,
    onRefresh,
    onSelect,
    onPageIndexChange,
    onSortChange,
    onNextPage,
    onPreviousPage,
    mutations,
    navigation,
    onSuccessMessage,
    resolveRoleDetail,
    workflowRenderers
  } = props;

  const [localDisplayMode, setLocalDisplayMode] = useState<FoundationAdminRoleDisplayMode>("cards");
  const [localLifecycleStatus, setLocalLifecycleStatus] = useState<FoundationAdminRoleLifecycleFilter>(
    includeDeleted ? "deleted" : "active"
  );
  const [localRoleType, setLocalRoleType] = useState<FoundationAdminRoleTypeFilter>("all");
  const [isCreateOpen, setIsCreateOpen] = useState(false);
  const [editRole, setEditRole] = useState<FoundationAdminRoleItem | null>(null);
  const [softDeleteRole, setSoftDeleteRole] = useState<FoundationAdminRoleItem | null>(null);
  const [restoreRole, setRestoreRole] = useState<FoundationAdminRoleItem | null>(null);
  const [permissionRole, setPermissionRole] = useState<FoundationAdminRoleItem | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);
  const [resolvingRoleId, setResolvingRoleId] = useState<string | null>(null);
  const [detailResolutionError, setDetailResolutionError] = useState<string | null>(null);
  const detailRequestRef = useRef(0);
  const detailResolvingRoleRef = useRef<string | null>(null);

  useEffect(() => () => {
    detailRequestRef.current += 1;
    detailResolvingRoleRef.current = null;
  }, []);
  const roleActionMutationKeys = formatAdminActionTraceMutationKeys([
    ["create", mutations?.create],
    ["update", mutations?.update],
    ["softDelete", mutations?.softDelete],
    ["restore", mutations?.restore],
    ["permissionAssignment", mutations?.permissionAssignment]
  ]);
  const displayMode = normalizeRoleDisplayMode(controlledDisplayMode ?? localDisplayMode);
  const lifecycleStatus = normalizeRoleLifecycleStatus(controlledLifecycleStatus ?? localLifecycleStatus);
  const roleType = normalizeRoleTypeFilter(controlledRoleType ?? localRoleType);
  const effectiveSortField = sortField ?? "Name";
  const effectiveSortDirection = sortDirection ?? "asc";
  const isAdminSurface = surfaceVariant === "admin";
  const layoutClassName = isAdminSurface
    ? "grid gap-5 2xl:grid-cols-[minmax(0,1.65fr)_minmax(23rem,0.9fr)]"
    : displayMode === "table" ? "grid gap-4" : "grid gap-4 xl:grid-cols-2";

  const setDisplayMode = (next: FoundationAdminRoleDisplayMode) => {
    setLocalDisplayMode(next);
    onDisplayModeChange?.(next);
  };

  const setLifecycleStatus = (next: FoundationAdminRoleLifecycleFilter) => {
    setLocalLifecycleStatus(next);
    onLifecycleStatusChange?.(next);
    onIncludeDeletedChange(next === "deleted");
  };

  const setRoleType = (next: FoundationAdminRoleTypeFilter) => {
    setLocalRoleType(next);
    onRoleTypeChange?.(next);
  };

  const setSort = (field: string, direction: "asc" | "desc" | null = effectiveSortDirection) => {
    onSortChange?.(field, direction ?? "asc");
  };

  const clearRoleFilters = () => {
    onSearchTextChange("");
    setLifecycleStatus("active");
    setRoleType("all");
    setSort("Name", "asc");
  };

  const hasRoleFilters =
    Boolean(searchText.trim()) ||
    lifecycleStatus !== "active" ||
    roleType !== "all" ||
    effectiveSortField !== "Name" ||
    effectiveSortDirection !== "asc";

  const openCreateRole = () => {
    setSuccessMessage(null);
    setIsCreateOpen(true);
  };

  const resolveDetailedRole = async (role: FoundationAdminRoleItem) => {
    if (detailResolvingRoleRef.current === role.id) {
      return null;
    }

    if (!resolveRoleDetail) {
      onSelect(role);
      return role;
    }

    detailResolvingRoleRef.current = role.id;
    const requestId = ++detailRequestRef.current;
    setResolvingRoleId(role.id);
    setDetailResolutionError(null);
    try {
      const resolved = await resolveRoleDetail(role);
      if (requestId !== detailRequestRef.current) {
        return null;
      }

      onSelect(resolved);
      return resolved;
    } catch (detailError: unknown) {
      if (requestId === detailRequestRef.current) {
        setDetailResolutionError(getApiErrorMessage(detailError));
      }
      return null;
    } finally {
      if (requestId === detailRequestRef.current) {
        detailResolvingRoleRef.current = null;
        setResolvingRoleId(null);
      }
    }
  };

  const viewRole = (role: FoundationAdminRoleItem) => resolveDetailedRole(role);

  const editSelectedRole = async (role: FoundationAdminRoleItem) => {
    setSuccessMessage(null);
    const resolved = await resolveDetailedRole(role);
    if (resolved) {
      setEditRole(resolved);
    }
    return resolved;
  };

  const manageRolePermissions = async (role: FoundationAdminRoleItem) => {
    setSuccessMessage(null);
    const resolved = await resolveDetailedRole(role);
    if (resolved) {
      setPermissionRole(resolved);
    }
    return resolved;
  };

  const softDeleteSelectedRole = async (role: FoundationAdminRoleItem) => {
    setSuccessMessage(null);
    const resolved = await resolveDetailedRole(role);
    if (resolved) {
      setSoftDeleteRole(resolved);
    }
    return resolved;
  };

  const restoreSelectedRole = async (role: FoundationAdminRoleItem) => {
    setSuccessMessage(null);
    const resolved = await resolveDetailedRole(role);
    if (resolved) {
      setRestoreRole(resolved);
    }
    return resolved;
  };

  const announceSuccess = (message: string) => {
    if (successFeedbackMode === "inline") {
      setSuccessMessage(message);
    }

    onSuccessMessage?.(message);
  };

  const handleCreateSuccess = (role: FoundationAdminRoleItem) => {
    announceSuccess("Role created.");
    setIsCreateOpen(false);
    onSelect(role);
    onRefresh();
    mutations?.onSuccess?.(role);
  };

  const handleUpdateSuccess = (role: FoundationAdminRoleItem) => {
    announceSuccess("Role updated.");
    setEditRole(null);
    onSelect(role);
    onRefresh();
    mutations?.onSuccess?.(role);
  };

  const handleLifecycleSuccess = (message: string) => {
    announceSuccess(message);
    setSoftDeleteRole(null);
    setRestoreRole(null);
    onRefresh();
    mutations?.onSuccess?.(null);
  };

  const handlePermissionSuccess = (role: FoundationAdminRoleItem) => {
    announceSuccess("Role permissions updated.");
    setPermissionRole(null);
    onSelect(role);
    onRefresh();
    mutations?.onSuccess?.(role);
  };

  const columns: BasicTableColumn<FoundationAdminRoleItem>[] = [
    { key: "name", header: "Role name", sortable: true, sortField: "Name", render: (role) => formatAdminNullable(role.name) },
    { key: "description", header: "Description", render: (role) => formatAdminNullable(formatAdminProseForDisplay(role.description)) },
    {
      key: "users",
      header: "User count",
      sortable: true,
      sortField: "UserCount",
      render: (role) => <RoleUserCountValue role={role} navigation={navigation} />
    },
    {
      key: "permissions",
      header: "Permission count",
      sortable: true,
      sortField: "PermissionCount",
      render: (role) => formatRoleCount(role.permissionCount)
    },
    {
      key: "system",
      header: "System/Custom",
      sortable: true,
      sortField: "IsSystemRole",
      render: (role) => role.isSystemRole === true ? "System role" : "Custom role"
    },
    {
      key: "status",
      header: "Status",
      sortable: true,
      sortField: "Status",
      render: (role) => <StatusBadge label={adminStatusLabel(role)} severity={adminStatusSeverity(role)} />
    },
    { key: "created", header: "Created", sortable: true, sortField: "CreatedAtUtc", render: (role) => formatAdminDateTime(role.createdAtUtc, dateTime) },
    {
      key: "actions",
      header: "Actions",
      render: (role) => {
        const trace = getRoleActionTrace(role, mutations);

        return (
          <RoleActionsTrace
            className="flex flex-wrap gap-2"
            mutationKeys={roleActionMutationKeys}
            role={role}
            trace={trace}
          >
            <RoleActionsMenu
              mutations={mutations}
              role={role}
              onEdit={(selectedRole) => {
                void editSelectedRole(selectedRole);
              }}
              onManagePermissions={(selectedRole) => {
                void manageRolePermissions(selectedRole);
              }}
              onRestore={(selectedRole) => {
                void restoreSelectedRole(selectedRole);
              }}
              onSelect={(selectedRole) => void viewRole(selectedRole)}
              onSoftDelete={(selectedRole) => {
                void softDeleteSelectedRole(selectedRole);
              }}
            />
          </RoleActionsTrace>
        );
      }
    }
  ];
  const catalogueRenderProps: FoundationAdminRoleCatalogueRenderProps = {
    actions: {
      clearFilters: clearRoleFilters,
      createRole: openCreateRole,
      editRole: editSelectedRole,
      managePermissions: manageRolePermissions,
      refresh: onRefresh,
      restoreRole: restoreSelectedRole,
      selectRole: onSelect,
      setDisplayMode,
      setLifecycleStatus,
      setPageIndex: (pageIndex) => onPageIndexChange?.(pageIndex),
      setRoleType,
      setSearchText: onSearchTextChange,
      setSort,
      softDeleteRole: softDeleteSelectedRole,
      viewRole
    },
    displayMode,
    error: error ?? null,
    formatters: {
      description: formatAdminProseForDisplay,
      label: formatRoleLabel,
      nullable: formatAdminNullable,
      roleCount: formatRoleCount
    },
    getActionTrace: (role) => getRoleActionTrace(role, mutations),
    getUserCountHref: (role) => getRoleUserCountHref(role, navigation),
    hasRoleFilters,
    isLoading,
    isResolvingDetail: resolvingRoleId !== null,
    resolvingRoleId,
    detailResolutionError,
    items,
    lifecycleStatus,
    mutations,
    navigation,
    roleActionMutationKeys,
    roleType,
    searchText,
    selectedItem,
    skip,
    sortDirection: effectiveSortDirection,
    sortField: effectiveSortField,
    take,
    totalCount,
    visualConfig
  };

  return (
    <>
      <div
        hidden
        aria-hidden="true"
        data-testid="foundation-roles-admin-action-trace"
        data-mutation-keys={roleActionMutationKeys}
        data-has-permission-assignment-mutation={formatAdminActionTraceBoolean(Boolean(mutations?.permissionAssignment))}
        data-has-soft-delete-mutation={formatAdminActionTraceBoolean(Boolean(mutations?.softDelete))}
      />
      {detailResolutionError ? (
        <Alert
          severity="error"
          title="Role details could not be loaded"
          message={`${detailResolutionError} The requested workflow was not opened.`}
        />
      ) : null}
      {renderCatalogue ? renderCatalogue(catalogueRenderProps) : (
        <div className={layoutClassName}>
        <Card
          actions={mutations?.create ? (
            <PermissionGate
              required={getRoleManageRequirement(mutations.create.required)}
              behavior="disable"
              disabledReason="Requires foundation.roles.manage."
            >
              <Button
                type="button"
                icon={<Plus className="h-4 w-4" />}
                onClick={openCreateRole}
              >
                Create role
              </Button>
            </PermissionGate>
          ) : null}
          className={isAdminSurface ? "overflow-hidden" : undefined}
          title="Role catalogue"
          description="Search, filter, sort, and maintain roles through card and table views."
        >
          {successFeedbackMode === "inline" && successMessage ? (
            <Alert className="mb-4" severity="success" message={successMessage} />
          ) : null}

          <RoleCollectionControls
            canClearFilters={hasRoleFilters}
            displayMode={displayMode}
            isLoading={isLoading}
            lifecycleStatus={lifecycleStatus}
            surfaceVariant={surfaceVariant}
            roleType={roleType}
            searchText={searchText}
            sortDirection={effectiveSortDirection}
            sortField={effectiveSortField}
            onClearFilters={clearRoleFilters}
            onDisplayModeChange={setDisplayMode}
            onLifecycleStatusChange={setLifecycleStatus}
            onRefresh={onRefresh}
            onRoleTypeChange={setRoleType}
            onSearchTextChange={onSearchTextChange}
            onSortChange={setSort}
          />
          {error ? <EmptyState title="Roles could not be loaded" description={error} /> : isLoading ? (
            <LoadingState label="Loading roles" />
          ) : displayMode === "table" ? (
            <BasicTable
              columns={columns}
              rows={items}
              getRowKey={(role, index) => role.id || role.name || String(index)}
              emptyDescription="Adjust search, status, type, or refresh roles."
              emptyTitle="No roles found"
              sortField={effectiveSortField}
              sortDirection={effectiveSortDirection}
              onSortChange={(field) => setSort(field, nextSortDirection(effectiveSortField, effectiveSortDirection, field))}
            />
          ) : (
            <EntityCardCollection
              aria-label="Role cards"
              emptyDescription="Adjust search, status, type, or refresh roles."
              emptyTitle="No roles found"
              getItemKey={(role, index) => role.id || role.name || String(index)}
              items={items}
              renderItem={(role) => (
                <RoleCard
                  isSelected={selectedItem?.id === role.id}
                  mutationKeys={roleActionMutationKeys}
                  mutations={mutations}
                  navigation={navigation}
                  role={role}
                  visualMarker={visualConfig?.getMarker?.(role)}
                  onEdit={editSelectedRole}
                  onManagePermissions={manageRolePermissions}
                  onRestore={restoreSelectedRole}
                  onSelect={onSelect}
                  onSoftDelete={softDeleteSelectedRole}
                />
              )}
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

        <RoleDetail
          role={selectedItem}
          mutations={mutations}
          navigation={navigation}
          onEdit={editSelectedRole}
          onSoftDelete={softDeleteSelectedRole}
          onRestore={restoreSelectedRole}
          onManagePermissions={manageRolePermissions}
        />
        </div>
      )}

      {isCreateOpen && mutations?.create ? (
        <RoleFormWorkflow
          mode="create"
          onClose={() => setIsCreateOpen(false)}
          onSubmit={mutations.create.onSubmit}
          onSuccess={handleCreateSuccess}
          renderWorkflow={workflowRenderers?.renderForm}
        />
      ) : null}

      {editRole && mutations?.update ? (
        <RoleFormWorkflow
          mode="update"
          role={editRole}
          onClose={() => setEditRole(null)}
          onRefresh={onRefresh}
          onSubmit={(input) => mutations.update!.onSubmit(editRole, input)}
          onSuccess={handleUpdateSuccess}
          renderWorkflow={workflowRenderers?.renderForm}
        />
      ) : null}

      {softDeleteRole && mutations?.softDelete ? (
        <RoleLifecycleWorkflow
          mode="softDelete"
          role={softDeleteRole}
          onClose={() => setSoftDeleteRole(null)}
          onSubmit={() => mutations.softDelete!.onSubmit(softDeleteRole)}
          onSuccess={() => handleLifecycleSuccess("Role soft-deleted.")}
          renderWorkflow={workflowRenderers?.renderLifecycle}
        />
      ) : null}

      {restoreRole && mutations?.restore ? (
        <RoleLifecycleWorkflow
          mode="restore"
          role={restoreRole}
          onClose={() => setRestoreRole(null)}
          onSubmit={() => mutations.restore!.onSubmit(restoreRole)}
          onSuccess={() => handleLifecycleSuccess("Role restored.")}
          renderWorkflow={workflowRenderers?.renderLifecycle}
        />
      ) : null}

      {permissionRole && mutations?.permissionAssignment ? (
        <RolePermissionAssignmentWorkflow
          role={permissionRole}
          config={mutations.permissionAssignment}
          onClose={() => setPermissionRole(null)}
          onSubmit={(input) => mutations.permissionAssignment!.onSubmit(permissionRole, input)}
          onSuccess={handlePermissionSuccess}
          renderWorkflow={workflowRenderers?.renderPermissionAssignment}
        />
      ) : null}
    </>
  );
}

function RoleCollectionControls({
  canClearFilters,
  displayMode,
  isLoading,
  lifecycleStatus,
  surfaceVariant,
  roleType,
  searchText,
  sortDirection,
  sortField,
  onClearFilters,
  onDisplayModeChange,
  onLifecycleStatusChange,
  onRefresh,
  onRoleTypeChange,
  onSearchTextChange,
  onSortChange
}: {
  canClearFilters: boolean;
  displayMode: FoundationAdminRoleDisplayMode;
  isLoading: boolean;
  lifecycleStatus: FoundationAdminRoleLifecycleFilter;
  surfaceVariant: "default" | "admin";
  roleType: FoundationAdminRoleTypeFilter;
  searchText: string;
  sortDirection: "asc" | "desc";
  sortField: string;
  onClearFilters: () => void;
  onDisplayModeChange: (value: FoundationAdminRoleDisplayMode) => void;
  onLifecycleStatusChange: (value: FoundationAdminRoleLifecycleFilter) => void;
  onRefresh: () => void;
  onRoleTypeChange: (value: FoundationAdminRoleTypeFilter) => void;
  onSearchTextChange: (value: string) => void;
  onSortChange: (field: string, direction: "asc" | "desc") => void;
}) {
  const sortValue = toRoleSortControlValue(sortField, sortDirection);

  if (surfaceVariant === "admin") {
    return (
      <div
        className="mb-4 grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-neutral-border)] bg-[var(--foundation-color-surface-muted)] p-3"
        data-testid="admin-roles-toolbar"
      >
        <div className="flex min-w-0 flex-wrap items-center justify-between gap-3">
          <div className="min-w-[16rem] flex-1 sm:max-w-sm">
            <TextInput
              hideLabel
              id="admin-roles-search"
              label="Search roles"
              name="admin-roles-search"
              prefix={<Search className="h-4 w-4" aria-hidden="true" />}
              value={searchText}
              onChange={(event) => onSearchTextChange(event.target.value)}
              placeholder="Search roles"
              type="search"
            />
          </div>
          <DisplayModeSelector
            aria-label="Choose roles display mode"
            disabled={isLoading}
            onValueChange={(value) => onDisplayModeChange(normalizeRoleDisplayMode(value))}
            options={roleDisplayModeOptions}
            value={displayMode}
          />
        </div>
        <div className="flex min-w-0 flex-wrap items-end justify-between gap-3">
          <div className="flex min-w-0 flex-wrap items-end gap-3">
            <SelectInput
              label="Status"
              value={lifecycleStatus}
              options={roleLifecycleOptions}
              density="compact"
              onChange={(event) => onLifecycleStatusChange(normalizeRoleLifecycleStatus(event.target.value))}
            />
            <SelectInput
              label="Type"
              value={roleType}
              options={roleTypeOptions}
              density="compact"
              onChange={(event) => onRoleTypeChange(normalizeRoleTypeFilter(event.target.value))}
            />
            <SelectInput
              label="Sort by"
              value={sortValue}
              options={roleSortOptions}
              density="compact"
              disabled={displayMode !== "cards"}
              onChange={(event) => {
                const next = parseRoleSortControlValue(event.target.value);
                onSortChange(next.field, next.direction);
              }}
            />
            {canClearFilters ? (
              <Button type="button" variant="ghost" size="sm" icon={<X className="h-4 w-4" aria-hidden="true" />} onClick={onClearFilters}>
                Clear role filters
              </Button>
            ) : null}
          </div>
          <Button type="button" variant="secondary" size="sm" icon={<RefreshCw className="h-4 w-4" aria-hidden="true" />} isLoading={isLoading} onClick={onRefresh}>
            Refresh
          </Button>
        </div>
      </div>
    );
  }

  return (
    <>
      <div className="mb-4 flex flex-wrap items-start justify-between gap-3">
        <DisplayModeSelector
          aria-label="Choose roles display mode"
          disabled={isLoading}
          onValueChange={(value) => onDisplayModeChange(normalizeRoleDisplayMode(value))}
          options={roleDisplayModeOptions}
          value={displayMode}
        />
      </div>
      <div className="mb-4 grid gap-3 md:grid-cols-2 xl:grid-cols-5 xl:items-end">
      <TextInput
        label="Search"
        value={searchText}
        onChange={(event) => onSearchTextChange(event.target.value)}
        placeholder="Search roles"
      />
      <SelectInput
        label="Status"
        value={lifecycleStatus}
        options={roleLifecycleOptions}
        density="compact"
        onChange={(event) => onLifecycleStatusChange(normalizeRoleLifecycleStatus(event.target.value))}
      />
      <SelectInput
        label="Type"
        value={roleType}
        options={roleTypeOptions}
        density="compact"
        onChange={(event) => onRoleTypeChange(normalizeRoleTypeFilter(event.target.value))}
      />
      <SelectInput
        label="Sort by"
        value={sortValue}
        options={roleSortOptions}
        density="compact"
        disabled={displayMode !== "cards"}
        onChange={(event) => {
          const next = parseRoleSortControlValue(event.target.value);
          onSortChange(next.field, next.direction);
        }}
      />
      <Button type="button" variant="secondary" isLoading={isLoading} onClick={onRefresh}>
        Refresh
      </Button>
      </div>
    </>
  );
}

function RoleCard({
  isSelected,
  mutationKeys,
  mutations,
  navigation,
  role,
  visualMarker,
  onEdit,
  onManagePermissions,
  onRestore,
  onSelect,
  onSoftDelete
}: {
  isSelected: boolean;
  mutationKeys: string;
  mutations?: FoundationAdminRoleMutationConfig;
  navigation?: FoundationAdminRoleNavigationConfig;
  role: FoundationAdminRoleItem;
  visualMarker?: FoundationAdminRoleVisualMarker | null;
  onEdit: (role: FoundationAdminRoleItem) => void;
  onManagePermissions: (role: FoundationAdminRoleItem) => void;
  onRestore: (role: FoundationAdminRoleItem) => void;
  onSelect: (role: FoundationAdminRoleItem) => void;
  onSoftDelete: (role: FoundationAdminRoleItem) => void;
}) {
  const trace = getRoleActionTrace(role, mutations);
  const roleLabel = formatRoleLabel(role);

  return (
    <EntityCard
      actions={
        <RoleActionsTrace mutationKeys={mutationKeys} role={role} trace={trace}>
          <RoleActionsMenu
            mutations={mutations}
            role={role}
            onEdit={onEdit}
            onManagePermissions={onManagePermissions}
            onRestore={onRestore}
            onSelect={onSelect}
            onSoftDelete={onSoftDelete}
          />
        </RoleActionsTrace>
      }
      marker={<RoleMarker role={role} visualMarker={visualMarker} />}
      meta={
        <>
          <StatusBadge
            label={role.isSystemRole === true ? "System role" : "Custom role"}
            severity={role.isSystemRole === true ? "info" : "neutral"}
          />
          <StatusBadge label={adminStatusLabel(role)} severity={adminStatusSeverity(role)} />
        </>
      }
      onClick={() => onSelect(role)}
      selected={isSelected}
      subdued={role.isDeleted === true}
      title={roleLabel}
    >
      <p className="line-clamp-2 min-h-10 text-sm leading-5 text-[var(--foundation-color-text-muted)]">
        {formatAdminProseForDisplay(role.description) || "No description provided."}
      </p>
      <dl className="mt-4 grid grid-cols-2 gap-3 text-sm">
        <div className="rounded-[var(--foundation-radius-panel)] bg-[var(--foundation-color-surface-muted)] p-3">
          <dt className="text-xs font-medium text-[var(--foundation-color-text-subtle)]">Users</dt>
          <dd className="mt-1 text-lg font-semibold text-[var(--foundation-color-text)]">
            <RoleUserCountValue role={role} navigation={navigation} />
          </dd>
        </div>
        <div className="rounded-[var(--foundation-radius-panel)] bg-[var(--foundation-color-surface-muted)] p-3">
          <dt className="text-xs font-medium text-[var(--foundation-color-text-subtle)]">Permissions</dt>
          <dd className="mt-1 text-lg font-semibold text-[var(--foundation-color-text)]">{formatRoleCount(role.permissionCount)}</dd>
        </div>
      </dl>
    </EntityCard>
  );
}

function RoleMarker({
  role,
  visualMarker
}: {
  role: FoundationAdminRoleItem;
  visualMarker?: FoundationAdminRoleVisualMarker | null;
}) {
  const tone = visualMarker?.tone ?? (role.isSystemRole === true ? "blue" : "slate");

  return (
    <span
      aria-label={visualMarker?.label ?? `${role.isSystemRole === true ? "System" : "Custom"} role marker`}
      className={`flex h-11 w-11 items-center justify-center rounded-[var(--foundation-radius-panel)] ${roleMarkerToneClasses[tone]}`}
      role="img"
    >
      {visualMarker?.icon ?? <Shield className="h-5 w-5" aria-hidden="true" />}
    </span>
  );
}

function RoleUserCountValue({
  role,
  navigation
}: {
  role: FoundationAdminRoleItem;
  navigation?: FoundationAdminRoleNavigationConfig;
}) {
  const count = formatRoleCount(role.userCount);
  const href = getRoleUserCountHref(role, navigation);

  if (!href) {
    return <>{count}</>;
  }

  return (
    <a
      aria-label={`View users assigned to ${formatRoleLabel(role)}`}
      className="font-semibold text-[var(--foundation-color-primary)] underline-offset-2 hover:underline focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--foundation-color-primary)]"
      href={href}
      onClick={(event) => event.stopPropagation()}
      onKeyDown={(event) => event.stopPropagation()}
    >
      {count}
    </a>
  );
}

function RoleActionsTrace({
  children,
  className,
  mutationKeys,
  role,
  trace
}: {
  children: ReactNode;
  className?: string;
  mutationKeys: string;
  role: FoundationAdminRoleItem;
  trace: ReturnType<typeof getRoleActionTrace>;
}) {
  return (
    <div
      className={className}
      data-testid="foundation-roles-admin-row-action-trace"
      data-row-label={formatAdminActionTraceLabel(role.name, role.displayName)}
      data-mutation-keys={mutationKeys}
      data-has-permission-assignment-mutation={formatAdminActionTraceBoolean(trace.hasPermissionAssignmentMutation)}
      data-has-soft-delete-mutation={formatAdminActionTraceBoolean(trace.hasSoftDeleteMutation)}
      data-is-deleted={formatAdminActionTraceBoolean(trace.isDeleted)}
      data-is-system-role={formatAdminActionTraceBoolean(trace.isSystemRole)}
      data-can-see-permission-assignment={formatAdminActionTraceBoolean(trace.canSeePermissionAssignment)}
      data-can-see-soft-delete={formatAdminActionTraceBoolean(trace.canSeeSoftDelete)}
      data-can-see-restore={formatAdminActionTraceBoolean(trace.canSeeRestore)}
      onClick={(event) => event.stopPropagation()}
    >
      {children}
    </div>
  );
}

function RoleActionsMenu({
  mutations,
  role,
  onEdit,
  onManagePermissions,
  onRestore,
  onSelect,
  onSoftDelete
}: {
  mutations?: FoundationAdminRoleMutationConfig;
  role: FoundationAdminRoleItem;
  onEdit: (role: FoundationAdminRoleItem) => void;
  onManagePermissions: (role: FoundationAdminRoleItem) => void;
  onRestore: (role: FoundationAdminRoleItem) => void;
  onSelect: (role: FoundationAdminRoleItem) => void;
  onSoftDelete: (role: FoundationAdminRoleItem) => void;
}) {
  const [isOpen, setIsOpen] = useState(false);
  const label = formatRoleLabel(role);
  const canAssignPermissions = role.isActive !== false && role.isDeleted !== true;

  return (
    <div className="relative inline-flex">
      <Button
        aria-expanded={isOpen}
        aria-haspopup="menu"
        aria-label={`Open actions for ${label}`}
        className="h-8 w-8 border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] p-0"
        onClick={(event) => {
          event.stopPropagation();
          setIsOpen((current) => !current);
        }}
        type="button"
        variant="secondary"
      >
        <span aria-hidden="true" className="font-semibold leading-none">
          ...
        </span>
      </Button>
      {isOpen ? (
        <div
          className="absolute right-0 top-full z-20 mt-2 w-64 overflow-hidden rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] p-1 shadow-[0_18px_38px_rgba(15,23,42,0.12),0_4px_10px_rgba(15,23,42,0.06)]"
          role="menu"
        >
          <RoleMenuButton icon={<Eye className="h-4 w-4" />} label="View" onClick={() => {
            onSelect(role);
            setIsOpen(false);
          }} />
          {mutations?.update && !role.isDeleted ? (
            <PermissionGate
              required={getRoleManageRequirement(mutations.update.required)}
              behavior="disable"
              disabledReason="Requires foundation.roles.manage."
            >
              <RoleMenuButton icon={<Pencil className="h-4 w-4" />} label="Edit" onClick={() => {
                onEdit(role);
                setIsOpen(false);
              }} />
            </PermissionGate>
          ) : null}
          {mutations?.permissionAssignment ? (
            <PermissionGate
              required={getRoleManageRequirement(mutations.permissionAssignment.required)}
              behavior="disable"
              disabledReason="Requires foundation.roles.manage."
            >
              <RoleMenuButton
                disabled={!canAssignPermissions}
                icon={<KeyRound className="h-4 w-4" />}
                label="Manage permissions"
                title={!canAssignPermissions ? "Inactive or deleted roles cannot be assigned permissions." : undefined}
                onClick={() => {
                  onManagePermissions(role);
                  setIsOpen(false);
                }}
              />
            </PermissionGate>
          ) : null}
          {mutations?.softDelete && !role.isDeleted ? (
            <PermissionGate
              required={getRoleManageRequirement(mutations.softDelete.required)}
              behavior="disable"
              disabledReason="Requires foundation.roles.manage."
            >
              <RoleMenuButton
                destructive
                disabled={role.isSystemRole === true}
                icon={<Trash2 className="h-4 w-4" />}
                label="Soft-delete"
                title={role.isSystemRole === true ? "System roles cannot be soft-deleted." : undefined}
                onClick={() => {
                  onSoftDelete(role);
                  setIsOpen(false);
                }}
              />
            </PermissionGate>
          ) : null}
          {mutations?.restore && role.isDeleted ? (
            <PermissionGate
              required={getRoleManageRequirement(mutations.restore.required)}
              behavior="disable"
              disabledReason="Requires foundation.roles.manage."
            >
              <RoleMenuButton icon={<Undo2 className="h-4 w-4" />} label="Restore" onClick={() => {
                onRestore(role);
                setIsOpen(false);
              }} />
            </PermissionGate>
          ) : null}
        </div>
      ) : null}
    </div>
  );
}

function RoleMenuButton({
  destructive = false,
  disabled,
  icon,
  label,
  onClick,
  title
}: {
  destructive?: boolean;
  disabled?: boolean;
  icon: ReactNode;
  label: string;
  onClick: () => void;
  title?: string;
}) {
  return (
    <Button
      className="w-full justify-start px-3"
      disabled={disabled}
      icon={icon}
      onClick={(event) => {
        event.stopPropagation();
        onClick();
      }}
      role="menuitem"
      size="sm"
      title={title}
      type="button"
      variant={destructive ? "danger" : "ghost"}
    >
      {label}
    </Button>
  );
}

function RoleDetail({
  role,
  mutations,
  navigation,
  onEdit,
  onSoftDelete,
  onRestore,
  onManagePermissions
}: {
  role: FoundationAdminRoleItem | null;
  mutations?: FoundationAdminRoleMutationConfig;
  navigation?: FoundationAdminRoleNavigationConfig;
  onEdit: (role: FoundationAdminRoleItem) => void;
  onSoftDelete: (role: FoundationAdminRoleItem) => void;
  onRestore: (role: FoundationAdminRoleItem) => void;
  onManagePermissions: (role: FoundationAdminRoleItem) => void;
}) {
  const dateTime = useFoundationDateTime();

  if (!role) {
    return (
      <AdminDetailPanel
        title="Role details"
        description="Select a role to inspect safe role metadata."
        emptyTitle="No role selected"
        emptyDescription="Choose a role from the roles collection."
        fields={[]}
      />
    );
  }

  return (
    <AdminDetailPanel
      title="Role details"
      description="Role metadata and returned permissions."
      emptyTitle="No role selected"
      emptyDescription="Choose a role from the roles collection."
      fields={[
        { label: "Name", value: formatAdminNullable(role.name) },
        { label: "Description", value: formatAdminNullable(formatAdminProseForDisplay(role.description)) },
        { label: "Status", value: <StatusBadge label={adminStatusLabel(role)} severity={adminStatusSeverity(role)} /> },
        { label: "System role", value: formatBooleanLabel(role.isSystemRole) },
        { label: "User count", value: <RoleUserCountValue role={role} navigation={navigation} /> },
        { label: "Permission count", value: formatRoleCount(role.permissionCount) },
        { label: "Created", value: formatAdminDateTime(role.createdAtUtc, dateTime) },
        { label: "Updated", value: formatAdminDateTime(role.updatedAtUtc, dateTime) }
      ]}
    >
      <RoleDetailActions
        role={role}
        mutations={mutations}
        onEdit={onEdit}
        onSoftDelete={onSoftDelete}
        onRestore={onRestore}
        onManagePermissions={onManagePermissions}
      />
      <div className="grid gap-2">
        <div>
          <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Permissions</h3>
          <p className="mt-1 text-sm text-[var(--foundation-color-text-subtle)]">
            Returned role permissions affect every user assigned to this role.
          </p>
        </div>
        {role.permissions?.length ? (
          <div className="flex flex-wrap gap-2">
            {role.permissions.map((permission) => (
              <StatusBadge label={permission} severity="neutral" key={permission} />
            ))}
          </div>
        ) : (
          <p className="text-sm text-[var(--foundation-color-text-subtle)]">No permissions returned for this role.</p>
        )}
      </div>
    </AdminDetailPanel>
  );
}

function RoleDetailActions({
  role,
  mutations,
  onEdit,
  onSoftDelete,
  onRestore,
  onManagePermissions
}: {
  role: FoundationAdminRoleItem;
  mutations?: FoundationAdminRoleMutationConfig;
  onEdit: (role: FoundationAdminRoleItem) => void;
  onSoftDelete: (role: FoundationAdminRoleItem) => void;
  onRestore: (role: FoundationAdminRoleItem) => void;
  onManagePermissions: (role: FoundationAdminRoleItem) => void;
}) {
  if (!mutations?.update && !mutations?.softDelete && !mutations?.restore && !mutations?.permissionAssignment) {
    return null;
  }

  const isSystemRole = role.isSystemRole === true;
  const canAssignPermissions = role.isActive !== false && role.isDeleted !== true;

  return (
    <div className="mb-4 grid gap-3">
      <div className="flex flex-wrap gap-2">
        {mutations.permissionAssignment ? (
          <PermissionGate
            required={getRoleManageRequirement(mutations.permissionAssignment.required)}
            behavior="disable"
            disabledReason="Requires foundation.roles.manage."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<KeyRound className="h-4 w-4" />}
              disabled={!canAssignPermissions}
              title={!canAssignPermissions ? "Inactive or deleted roles cannot be assigned permissions." : undefined}
              onClick={() => onManagePermissions(role)}
            >
              Manage permissions
            </Button>
          </PermissionGate>
        ) : null}
        {mutations.update && !role.isDeleted ? (
          <PermissionGate
            required={getRoleManageRequirement(mutations.update.required)}
            behavior="disable"
            disabledReason="Requires foundation.roles.manage."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<Pencil className="h-4 w-4" />}
              onClick={() => onEdit(role)}
            >
              Edit role
            </Button>
          </PermissionGate>
        ) : null}
        {mutations.softDelete && !role.isDeleted ? (
          <PermissionGate
            required={getRoleManageRequirement(mutations.softDelete.required)}
            behavior="disable"
            disabledReason="Requires foundation.roles.manage."
          >
            <Button
              type="button"
              variant="danger"
              icon={<Trash2 className="h-4 w-4" />}
              disabled={isSystemRole}
              title={isSystemRole ? "System roles cannot be soft-deleted." : undefined}
              onClick={() => onSoftDelete(role)}
            >
              Soft-delete
            </Button>
          </PermissionGate>
        ) : null}
        {mutations.restore && role.isDeleted ? (
          <PermissionGate
            required={getRoleManageRequirement(mutations.restore.required)}
            behavior="disable"
            disabledReason="Requires foundation.roles.manage."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<Undo2 className="h-4 w-4" />}
              onClick={() => onRestore(role)}
            >
              Restore
            </Button>
          </PermissionGate>
        ) : null}
      </div>
      <p className="text-xs text-[var(--foundation-color-text-subtle)]">
        Role lifecycle changes never hard-delete roles. System roles cannot be renamed or soft-deleted; the Admin role
        cannot be disabled or lose role-permission management capability in this workflow.
      </p>
    </div>
  );
}

type RoleFormWorkflowProps =
  | {
      mode: "create";
      role?: never;
      onClose: () => void;
      onRefresh?: never;
      onSubmit: (input: FoundationAdminRoleCreateInput) => Promise<FoundationAdminRoleItem>;
      onSuccess: (role: FoundationAdminRoleItem) => void;
      renderWorkflow?: (props: FoundationAdminRoleFormWorkflowProps) => ReactNode;
    }
  | {
      mode: "update";
      role: FoundationAdminRoleItem;
      onClose: () => void;
      onRefresh: () => void;
      onSubmit: (input: FoundationAdminRoleUpdateInput) => Promise<FoundationAdminRoleItem>;
      onSuccess: (role: FoundationAdminRoleItem) => void;
      renderWorkflow?: (props: FoundationAdminRoleFormWorkflowProps) => ReactNode;
    };

function RoleFormWorkflow(props: RoleFormWorkflowProps) {
  const { mode, role, onClose, onSuccess } = props;
  const [values, setValues] = useState<FoundationAdminRoleFormValues>(() => toRoleFormValues(role));
  const [initialSnapshot] = useState(() => createRoleFormSnapshot(toRoleFormValues(role)));
  const [errors, setErrors] = useState<FoundationAdminRoleFormErrors>({});
  const [errorState, setErrorState] = useState<RoleMutationErrorState | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const [focusTarget, setFocusTarget] = useState<FoundationAdminRoleFormField | null>(null);
  const [focusRequestId, setFocusRequestId] = useState(0);
  const mutationAdmissionRef = useRef<"idle" | "pending" | "succeeded">("idle");
  const mountedRef = useRef(true);
  const isCreate = mode === "create";
  const isSystemRole = !isCreate && role?.isSystemRole === true;
  const isAdminRole = !isCreate && isAdminRoleName(role);
  const isDirty = createRoleFormSnapshot(values) !== initialSnapshot;

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  const requestErrorFocus = (nextErrors: FoundationAdminRoleFormErrors, fallback: FoundationAdminRoleFormField = "form") => {
    const target = getFirstRoleFormErrorField(nextErrors) ?? fallback;
    setFocusTarget(target);
    setFocusRequestId((current) => current + 1);
  };

  const setTextField = (field: "name" | "description", value: string) => {
    if (mutationAdmissionRef.current !== "idle") {
      return;
    }

    if (field === "name" && isSystemRole) {
      return;
    }
    setValues((current) => ({ ...current, [field]: value }));
    setErrors((current) => ({ ...current, [field]: undefined, form: undefined }));
    setErrorState(null);
  };

  const handleSubmit = async () => {
    if (mutationAdmissionRef.current !== "idle") {
      return;
    }

    const validationErrors = validateRoleForm(values, role);
    if (Object.keys(validationErrors).length) {
      setErrors(validationErrors);
      requestErrorFocus(validationErrors);
      return;
    }

    mutationAdmissionRef.current = "pending";
    setIsSaving(true);
    setErrorState(null);

    try {
      const normalizedDescription = emptyToNull(values.description);
      const baseInput = {
        name: values.name.trim(),
        isActive: values.isActive
      };
      const saved = isCreate
        ? await props.onSubmit({ ...baseInput, description: normalizedDescription })
        : await props.onSubmit({
            ...baseInput,
            description: resolveOptionalTextUpdate(role?.description, normalizedDescription),
            concurrencyStamp: role?.concurrencyStamp ?? ""
          });
      mutationAdmissionRef.current = "succeeded";
      if (mountedRef.current) {
        onSuccess(saved);
      }
    } catch (error) {
      mutationAdmissionRef.current = "idle";
      if (mountedRef.current) {
        const mutationError = toRoleMutationError(error, mode);
        setErrorState(mutationError);
        setErrors(mutationError.fieldErrors);
        requestErrorFocus(mutationError.fieldErrors);
        setIsSaving(false);
      }
    }
  };

  const workflowProps: FoundationAdminRoleFormWorkflowProps = {
    mode,
    open: true,
    title: isCreate ? "Create role" : "Edit role",
    description: isCreate
      ? "Create a role with its initial lifecycle state. Permissions are assigned separately."
      : "Update role properties. Permissions remain read-only in this workflow.",
    roleLabel: role ? formatRoleLabel(role) : undefined,
    values,
    fieldErrors: errors,
    mutationError: errorState ? { message: errorState.message, isConflict: errorState.isConflict } : null,
    isDirty,
    isSubmitting: isSaving,
    isNameLocked: isSystemRole,
    nameHint: isSystemRole ? "System role names cannot be changed." : undefined,
    isActiveLocked: isAdminRole,
    activeHint: isAdminRole ? "The Admin role cannot be disabled in this workflow." : undefined,
    restrictionNotice: !isCreate
      ? "Role permissions remain read-only here. System role names are locked, and the Admin role cannot be disabled."
      : undefined,
    focusTarget,
    focusRequestId,
    onNameChange: (value) => setTextField("name", value),
    onDescriptionChange: (value) => setTextField("description", value),
    onActiveChange: (value) => {
      if (mutationAdmissionRef.current !== "idle") {
        return;
      }

      if (isAdminRole && !value) {
        const nextErrors = {
          isActive: "The Admin role cannot be disabled in this workflow.",
          form: "The Admin role cannot be disabled in this workflow."
        } satisfies FoundationAdminRoleFormErrors;
        setErrors(nextErrors);
        requestErrorFocus(nextErrors);
        return;
      }

      setValues((current) => ({ ...current, isActive: value }));
      setErrors((current) => ({ ...current, isActive: undefined, form: undefined }));
      setErrorState(null);
    },
    onSubmit: () => void handleSubmit(),
    onRequestClose: () => {
      if (mutationAdmissionRef.current === "idle") {
        onClose();
      }
    },
    onRefresh: mode === "update" ? () => {
      if (mutationAdmissionRef.current === "idle") {
        props.onRefresh();
      }
    } : undefined
  };

  return props.renderWorkflow?.(workflowProps) ?? <RoleFormModal {...workflowProps} />;
}

function RoleFormModal(props: FoundationAdminRoleFormWorkflowProps) {
  const {
    mode,
    title,
    values,
    fieldErrors: errors,
    mutationError,
    isDirty,
    isSubmitting,
    isNameLocked,
    nameHint,
    isActiveLocked,
    activeHint,
    restrictionNotice,
    focusTarget,
    focusRequestId,
    onNameChange,
    onDescriptionChange,
    onActiveChange,
    onRequestClose,
    onSubmit,
    onRefresh
  } = props;
  const isCreate = mode === "create";
  const [closeConfirmationOpen, setCloseConfirmationOpen] = useState(false);
  const fallbackAdmissionRef = useRef(false);
  const idScope = useId().replace(/:/g, "");
  const fieldIds: Record<FoundationAdminRoleFormField, string> = {
    name: `foundation-role-${idScope}-name`,
    description: `foundation-role-${idScope}-description`,
    isActive: `foundation-role-${idScope}-active`,
    form: `foundation-role-${idScope}-summary`
  };

  useEffect(() => {
    if (!focusTarget || focusRequestId <= 0) {
      return;
    }

    document.getElementById(fieldIds[focusTarget])?.focus();
  }, [focusRequestId, focusTarget]);

  useEffect(() => {
    if (!isSubmitting && focusRequestId > 0) {
      fallbackAdmissionRef.current = false;
    }
  }, [focusRequestId, isSubmitting]);

  const requestClose = () => {
    if (isSubmitting || fallbackAdmissionRef.current) {
      return;
    }
    if (isDirty) {
      setCloseConfirmationOpen(true);
      return;
    }
    onRequestClose();
  };

  return (
    <>
      <Modal title={title} isOpen onClose={requestClose}>
        <form className="grid gap-4" noValidate onSubmit={(event) => {
          event.preventDefault();
          if (fallbackAdmissionRef.current) return;
          if (Object.keys(validateRoleForm(values)).length === 0) fallbackAdmissionRef.current = true;
          onSubmit();
        }}>
          <div id={fieldIds.form} tabIndex={-1} className="outline-none">
            {mutationError ? (
              <div className="grid gap-3">
                <Alert
                  severity={mutationError.isConflict ? "warning" : "error"}
                  title={mutationError.isConflict ? "Refresh required" : isCreate ? "Create failed" : "Update failed"}
                  message={mutationError.message}
                />
                {mutationError.isConflict && !isCreate && onRefresh ? (
                  <div>
                    <Button type="button" variant="secondary" size="sm" onClick={onRefresh}>
                      Refresh roles
                    </Button>
                  </div>
                ) : null}
              </div>
            ) : null}
            {errors.form ? <Alert severity="error" message={errors.form} /> : null}
          </div>

          <div className="grid gap-3 sm:grid-cols-2">
            <TextInput
              id={fieldIds.name}
              label="Name"
              value={values.name}
              error={errors.name}
              required
              autoComplete="off"
              disabled={isSubmitting || isNameLocked}
              hint={nameHint}
              onChange={(event) => onNameChange(event.target.value)}
            />
            <TextInput
              id={fieldIds.description}
              label="Description"
              value={values.description}
              error={errors.description}
              autoComplete="off"
              disabled={isSubmitting}
              onChange={(event) => onDescriptionChange(event.target.value)}
            />
            <label htmlFor={fieldIds.isActive} className="flex h-10 items-center gap-2 self-end text-sm text-[var(--foundation-color-text-muted)]">
              <input
                id={fieldIds.isActive}
                checked={values.isActive}
                className="h-4 w-4 rounded border-[var(--foundation-color-control-border)]"
                disabled={isSubmitting || isActiveLocked}
                type="checkbox"
                title={activeHint}
                onChange={(event) => onActiveChange(event.target.checked)}
              />
              Active
              {errors.isActive ? <span className="text-xs text-[var(--foundation-color-error-text)]">{errors.isActive}</span> : null}
            </label>
          </div>

          {!isCreate ? (
            <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-xs text-[var(--foundation-color-text-subtle)]">{restrictionNotice}</div>
          ) : null}

          <div className="flex flex-wrap justify-end gap-2">
            <Button type="button" variant="secondary" disabled={isSubmitting} onClick={requestClose}>
              Cancel
            </Button>
            <Button type="submit" isLoading={isSubmitting} disabled={isSubmitting}>
              {isCreate ? "Create role" : "Save role"}
            </Button>
          </div>
        </form>
      </Modal>
      <Modal title="Discard unsaved changes?" isOpen={closeConfirmationOpen} onClose={() => { if (!isSubmitting && !fallbackAdmissionRef.current) setCloseConfirmationOpen(false); }}>
        <div className="grid gap-4">
          <p className="text-sm text-[var(--foundation-color-text-muted)]">This role has unsaved changes. Discard them and close the workflow?</p>
          <div className="flex flex-wrap justify-end gap-2">
            <Button type="button" variant="secondary" disabled={isSubmitting} onClick={() => { if (!fallbackAdmissionRef.current) setCloseConfirmationOpen(false); }}>
              Continue editing
            </Button>
            <Button type="button" variant="danger" disabled={isSubmitting} onClick={() => { if (fallbackAdmissionRef.current) return; setCloseConfirmationOpen(false); onRequestClose(); }}>
              Discard changes
            </Button>
          </div>
        </div>
      </Modal>
    </>
  );
}

function RoleLifecycleWorkflow({
  mode,
  role,
  onClose,
  onSubmit,
  onSuccess,
  renderWorkflow
}: {
  mode: "softDelete" | "restore";
  role: FoundationAdminRoleItem;
  onClose: () => void;
  onSubmit: () => Promise<void>;
  onSuccess: () => void;
  renderWorkflow?: (props: FoundationAdminRoleLifecycleWorkflowProps) => ReactNode;
}) {
  const [confirmation, setConfirmation] = useState("");
  const [errorState, setErrorState] = useState<RoleMutationErrorState | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const mutationAdmissionRef = useRef<"idle" | "pending" | "succeeded">("idle");
  const mountedRef = useRef(true);
  const isRestore = mode === "restore";
  const phrase = isRestore ? "RESTORE ROLE" : "DELETE ROLE";
  const actionLabel = isRestore ? "Restore role" : "Soft-delete role";

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  const consequence = isRestore
    ? "Restoring a role makes it available again. It does not change returned permissions or user assignments."
    : "Soft-delete hides the role from normal admin lists and can affect access for users assigned to it. This is not a hard delete.";

  const handleSubmit = async () => {
    if (mutationAdmissionRef.current !== "idle") {
      return;
    }

    if (confirmation !== phrase) {
      setErrorState({
        message: `Type ${phrase} to confirm.`,
        fieldErrors: { form: `Type ${phrase} to confirm.` },
        isConflict: false
      });
      return;
    }

    mutationAdmissionRef.current = "pending";
    setIsSaving(true);
    setErrorState(null);

    try {
      await onSubmit();
      mutationAdmissionRef.current = "succeeded";
      if (mountedRef.current) {
        onSuccess();
      }
    } catch (error) {
      mutationAdmissionRef.current = "idle";
      if (mountedRef.current) {
        setErrorState(toRoleMutationError(error, mode));
        setIsSaving(false);
      }
    }
  };

  const workflowProps: FoundationAdminRoleLifecycleWorkflowProps = {
    mode,
    open: true,
    title: actionLabel,
    description: `Confirm the lifecycle change for ${formatRoleLabel(role)}.`,
    roleLabel: formatRoleLabel(role),
    consequence,
    confirmationPhrase: phrase,
    confirmationValue: confirmation,
    confirmationError: errorState?.fieldErrors.form,
    mutationError: errorState ? { message: errorState.message, isConflict: errorState.isConflict } : null,
    isSubmitting: isSaving,
    canSubmit: !isSaving && confirmation === phrase,
    onConfirmationValueChange: (value) => {
      if (mutationAdmissionRef.current !== "idle") return;
      setConfirmation(value);
      setErrorState(null);
    },
    onConfirm: () => void handleSubmit(),
    onRequestClose: () => {
      if (mutationAdmissionRef.current === "idle") {
        onClose();
      }
    }
  };

  return renderWorkflow?.(workflowProps) ?? <RoleLifecycleModal {...workflowProps} />;
}

function RoleLifecycleModal(props: FoundationAdminRoleLifecycleWorkflowProps) {
  const {
    mode,
    roleLabel,
    confirmationPhrase: phrase,
    confirmationValue: confirmation,
    confirmationError,
    mutationError,
    isSubmitting,
    onConfirmationValueChange,
    onConfirm,
    onRequestClose
  } = props;
  const isRestore = mode === "restore";
  const actionLabel = isRestore ? "Restore role" : "Soft-delete role";

  return (
    <Modal title={actionLabel} isOpen onClose={onRequestClose}>
      <form className="grid gap-4" noValidate onSubmit={(event) => { event.preventDefault(); onConfirm(); }}>
        {mutationError ? (
          <Alert
            severity={mutationError.isConflict ? "warning" : "error"}
            title={mutationError.isConflict ? "Refresh required" : `${actionLabel} failed`}
            message={mutationError.message}
          />
        ) : null}
        <Alert
          severity={isRestore ? "info" : "warning"}
          title={isRestore ? "Restore role" : "Assigned users may lose access"}
          message={
            isRestore
              ? "Restoring a role makes it available again. It does not change returned permissions or user assignments."
              : "Soft-delete hides the role from normal admin lists and can affect access for users assigned to it. This is not a hard delete."
          }
        />
        <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]">
          <p className="font-medium text-[var(--foundation-color-text)]">{roleLabel}</p>
          <p className="mt-1 text-xs">Type {phrase} to confirm this lifecycle action.</p>
        </div>
        <TextInput
          label="Confirmation"
          value={confirmation}
          error={confirmationError}
          autoComplete="off"
          disabled={isSubmitting}
          onChange={(event) => onConfirmationValueChange(event.target.value)}
        />
        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="secondary" disabled={isSubmitting} onClick={onRequestClose}>
            Cancel
          </Button>
          <Button type="submit" variant={isRestore ? "primary" : "danger"} isLoading={isSubmitting} disabled={!props.canSubmit}>
            {actionLabel}
          </Button>
        </div>
      </form>
    </Modal>
  );
}

function RolePermissionAssignmentWorkflow({
  role,
  config,
  onClose,
  onSubmit,
  onSuccess,
  renderWorkflow
}: {
  role: FoundationAdminRoleItem;
  config: NonNullable<FoundationAdminRoleMutationConfig["permissionAssignment"]>;
  onClose: () => void;
  onSubmit: (input: FoundationAdminRolePermissionAssignmentInput) => Promise<FoundationAdminRoleItem>;
  onSuccess: (role: FoundationAdminRoleItem) => void;
  renderWorkflow?: (props: FoundationAdminRolePermissionWorkflowProps) => ReactNode;
}) {
  const [permissions, setPermissions] = useState<FoundationPermissionDefinitionItem[]>([]);
  const [selectedNames, setSelectedNames] = useState<string[]>(() => normalizePermissionNamesCaseInsensitive(role.permissions));
  const [expandedNodeIds, setExpandedNodeIds] = useState<string[]>([]);
  const [searchQuery, setSearchQuery] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [confirmationOpen, setConfirmationOpen] = useState(false);
  const [loadError, setLoadError] = useState<FoundationAdminRolePermissionWorkflowError | null>(null);
  const [mutationError, setMutationError] = useState<FoundationAdminRolePermissionWorkflowError | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [loadRequest, setLoadRequest] = useState(0);
  const mutationAdmissionRef = useRef<"idle" | "pending" | "succeeded">("idle");
  const mountedRef = useRef(true);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  useEffect(() => {
    let cancelled = false;

    async function load() {
      setIsLoading(true);
      setLoadError(null);
      setMutationError(null);

      try {
        const loadedPermissions = await config.loadPermissions();
        if (cancelled) {
          return;
        }

        const sortedPermissions = normalizePermissionCatalogue(loadedPermissions);
        const tree = buildPermissionTreeModel(sortedPermissions, normalizePermissionNamesCaseInsensitive(role.permissions));
        setPermissions(sortedPermissions);
        setSelectedNames(normalizePermissionNamesCaseInsensitive(role.permissions));
        setExpandedNodeIds(getPermissionBranchNodeIds(tree));
      } catch (error) {
        if (!cancelled) {
          setPermissions([]);
          setExpandedNodeIds([]);
          setLoadError(toPermissionWorkflowError(error));
        }
      } finally {
        if (!cancelled) {
          setIsLoading(false);
        }
      }
    }

    void load();

    return () => {
      cancelled = true;
    };
  }, [config, loadRequest, role.permissions]);

  const currentPermissionNames = useMemo(() => normalizePermissionNamesCaseInsensitive(role.permissions), [role.permissions]);
  const selectedPermissionNames = useMemo(() => normalizePermissionNamesCaseInsensitive(selectedNames), [selectedNames]);
  const treeItems = useMemo(
    () => buildPermissionTreeModel(permissions, currentPermissionNames),
    [currentPermissionNames, permissions]
  );
  const changeSummary = useMemo(
    () => getPermissionChangeSummary(currentPermissionNames, selectedPermissionNames),
    [currentPermissionNames, selectedPermissionNames]
  );
  const catalogueByName = useMemo(
    () => new Map(permissions.map((permission) => [permission.name.toLocaleLowerCase(), permission])),
    [permissions]
  );
  const addedItems = useMemo(
    () => createPermissionChangeItems(changeSummary.added, catalogueByName),
    [catalogueByName, changeSummary.added]
  );
  const removedItems = useMemo(
    () => createPermissionChangeItems(changeSummary.removed, catalogueByName),
    [catalogueByName, changeSummary.removed]
  );
  const highImpactChanges = useMemo(
    () => getHighImpactPermissionChanges(currentPermissionNames, selectedPermissionNames),
    [currentPermissionNames, selectedPermissionNames]
  );
  const hasChanges = changeSummary.added.length > 0 || changeSummary.removed.length > 0;
  const isClearAll = hasChanges && selectedPermissionNames.length === 0;
  const requiresCriticalConfirmation = hasChanges && (isClearAll || highImpactChanges.length > 0 || isAdminRoleName(role));
  const adminGuardError =
    isAdminRoleName(role) && !retainsRolePermissionManagement(selectedPermissionNames)
      ? "The Admin role must retain foundation.identity.manage or foundation.roles.manage."
      : null;
  const canSave =
    !isLoading &&
    !loadError &&
    !isSubmitting &&
    hasChanges &&
    !adminGuardError;

  const setCheckedPermissionNames = (requestedNames: string[]) => {
    if (mutationAdmissionRef.current !== "idle" || isLoading || loadError) {
      return;
    }

    const currentByName = new Map(currentPermissionNames.map((name) => [name.toLocaleLowerCase(), name]));
    const selectableByName = new Map(
      permissions.filter(isPermissionSelectable).map((permission) => [permission.name.toLocaleLowerCase(), permission.name])
    );
    const next = requestedNames.flatMap((name) => {
      const key = name.trim().toLocaleLowerCase();
      const exactName = currentByName.get(key) ?? selectableByName.get(key);
      return exactName ? [exactName] : [];
    });
    setSelectedNames(normalizePermissionNamesCaseInsensitive(next));
    setConfirmation("");
    setConfirmationOpen(false);
    setMutationError(null);
  };

  const submitPermissions = async () => {
    if (!canSave || mutationAdmissionRef.current !== "idle") {
      return;
    }

    mutationAdmissionRef.current = "pending";
    setIsSubmitting(true);
    setMutationError(null);

    try {
      const updated = await onSubmit({ permissionNames: selectedPermissionNames });
      mutationAdmissionRef.current = "succeeded";
      if (mountedRef.current) {
        onSuccess(updated);
      }
    } catch (error) {
      mutationAdmissionRef.current = "idle";
      if (mountedRef.current) {
        setMutationError(toPermissionWorkflowError(error));
        setIsSubmitting(false);
        setConfirmationOpen(false);
        setConfirmation("");
      }
    }
  };

  const workflowProps: FoundationAdminRolePermissionWorkflowProps = {
    open: true,
    roleLabel: formatRoleLabel(role),
    permissionCount: permissions.length,
    treeItems,
    currentPermissionNames,
    selectedPermissionNames,
    expandedNodeIds,
    searchQuery,
    selectedCount: selectedPermissionNames.length,
    addedCount: addedItems.length,
    removedCount: removedItems.length,
    addedItems,
    removedItems,
    highImpactChanges,
    isClearAll,
    adminGuardError,
    loadError,
    mutationError,
    isLoading,
    isSubmitting,
    canSave,
    requiresCriticalConfirmation,
    confirmationOpen,
    confirmationPhrase: permissionConfirmationPhrase,
    confirmationValue: confirmation,
    onCheckedPermissionNamesChange: setCheckedPermissionNames,
    onExpandedNodeIdsChange: (nodeIds) => {
      if (mutationAdmissionRef.current === "idle") setExpandedNodeIds(normalizeNodeIds(nodeIds, getPermissionBranchNodeIds(treeItems)));
    },
    onSearchQueryChange: (query) => {
      if (mutationAdmissionRef.current === "idle") setSearchQuery(query);
    },
    onRetryLoad: () => {
      if (mutationAdmissionRef.current === "idle") setLoadRequest((value) => value + 1);
    },
    onRequestSave: () => {
      if (!canSave || mutationAdmissionRef.current !== "idle") return;
      if (requiresCriticalConfirmation) {
        setConfirmation("");
        setConfirmationOpen(true);
      } else {
        void submitPermissions();
      }
    },
    onConfirmationOpenChange: (open) => {
      if (mutationAdmissionRef.current !== "idle") return;
      setConfirmationOpen(open);
      if (!open) setConfirmation("");
    },
    onConfirmationValueChange: (value) => {
      if (mutationAdmissionRef.current === "idle") setConfirmation(value);
    },
    onConfirmSave: () => {
      if (confirmation === permissionConfirmationPhrase) void submitPermissions();
    },
    onRequestClose: () => {
      if (mutationAdmissionRef.current === "idle") onClose();
    }
  };

  return renderWorkflow?.(workflowProps) ?? <RolePermissionAssignmentFallback {...workflowProps} />;
}

function RolePermissionAssignmentFallback(props: FoundationAdminRolePermissionWorkflowProps) {
  const selectedSet = new Set(props.selectedPermissionNames.map((name) => name.toLocaleLowerCase()));
  const search = props.searchQuery.trim().toLocaleLowerCase();
  const leaves = flattenPermissionNodes(props.treeItems).filter((node) => node.kind === "permission" && (!search || [node.label, node.key, node.description, node.unavailableReason].filter(Boolean).some((value) => String(value).toLocaleLowerCase().includes(search))));

  return (
    <Modal title="Manage permissions" isOpen onClose={props.onRequestClose}>
      <div className="grid gap-4">
        <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm">
          <p className="font-medium">{props.roleLabel}</p>
          <p className="mt-1 text-xs">{props.selectedCount} selected · {props.addedCount} added · {props.removedCount} removed</p>
        </div>
        {props.loadError ? (
          <div className="grid gap-2">
            <Alert severity={props.loadError.isConflict ? "warning" : "error"} title="Permissions could not be loaded" message={`${props.loadError.message} Saving is disabled until the permission catalogue loads.`} />
            <Button type="button" variant="secondary" onClick={props.onRetryLoad}>Retry</Button>
          </div>
        ) : null}
        {props.mutationError ? <Alert severity={props.mutationError.isConflict ? "warning" : "error"} title={props.mutationError.isConflict ? "Refresh required" : "Permission update failed"} message={props.mutationError.message} /> : null}
        {props.adminGuardError ? <Alert severity="warning" title="Admin guardrail" message={props.adminGuardError} /> : null}
        {props.isLoading ? <LoadingState label="Loading permissions" /> : null}
        {!props.isLoading && !props.loadError ? (
          <><TextInput label="Search permissions" value={props.searchQuery} onChange={(event) => props.onSearchQueryChange(event.target.value)} />
          <div className="max-h-[24rem] overflow-auto rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] p-3">
            {leaves.length ? leaves.map((node) => {
              const key = node.key ?? node.id;
              const checked = selectedSet.has(key.toLocaleLowerCase());
              const disabled = !node.selectable && !checked;
              return (
                <label className="flex items-start gap-3 border-b py-2 last:border-b-0" key={node.id}>
                  <input checked={checked} disabled={disabled || props.isSubmitting} type="checkbox" onChange={(event) => {
                    const next = event.target.checked
                      ? [...props.selectedPermissionNames, key]
                      : props.selectedPermissionNames.filter((name) => name.toLocaleLowerCase() !== key.toLocaleLowerCase());
                    props.onCheckedPermissionNamesChange(next);
                  }} />
                  <span><span className="block text-sm font-medium">{node.label}</span><span className="block text-xs">{key}{node.unavailableReason ? ` · ${node.unavailableReason}` : ""}</span></span>
                </label>
              );
            }) : <EmptyState title="No permissions" description="The permission catalogue is empty." />}
          </div></>
        ) : null}
        <PermissionFallbackChangeList title="Added permissions" items={props.addedItems} />
        <PermissionFallbackChangeList title="Removed permissions" items={props.removedItems} />
        {props.confirmationOpen ? (
          <div className="grid gap-3">
            <Alert severity="warning" title="Confirmation required" message={props.isClearAll ? "This role will grant no permissions after save." : "Confirm this critical permission replacement."} />
            <TextInput label="Confirmation" value={props.confirmationValue} hint={`Type ${props.confirmationPhrase} exactly.`} onChange={(event) => props.onConfirmationValueChange(event.target.value)} />
          </div>
        ) : null}
        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="secondary" disabled={props.isSubmitting} onClick={props.onRequestClose}>Cancel</Button>
          {props.confirmationOpen ? (
            <Button type="button" disabled={props.confirmationValue !== props.confirmationPhrase || props.isSubmitting} isLoading={props.isSubmitting} onClick={props.onConfirmSave}>Replace permissions</Button>
          ) : (
            <Button type="button" disabled={!props.canSave} isLoading={props.isSubmitting} onClick={props.onRequestSave}>Save permissions</Button>
          )}
        </div>
      </div>
    </Modal>
  );
}

function PermissionFallbackChangeList({ items, title }: { items: FoundationAdminRolePermissionChangeItem[]; title: string }) {
  return <section><h3 className="text-sm font-medium">{title}</h3>{items.length ? <ul>{items.map((item) => <li className="text-sm" key={item.key}>{item.text}</li>)}</ul> : <p className="text-sm">No changes in this direction.</p>}</section>;
}

function getRoleManageRequirement(required?: PermissionRequirement | null) {
  return required ?? defaultRoleManageRequirement;
}

function normalizePermissionNamesCaseInsensitive(permissionNames: readonly string[] | null | undefined) {
  const exactByLowerName = new Map<string, string>();
  for (const permissionName of permissionNames ?? []) {
    const exactName = permissionName?.trim();
    if (exactName && !exactByLowerName.has(exactName.toLocaleLowerCase())) {
      exactByLowerName.set(exactName.toLocaleLowerCase(), exactName);
    }
  }
  return [...exactByLowerName.values()].sort((left, right) => left.localeCompare(right));
}

function comparePermissions(left: FoundationPermissionDefinitionItem, right: FoundationPermissionDefinitionItem) {
  return (
    comparePermissionGroupLabels(left.group ?? "", right.group ?? "") ||
    getPermissionAreaLabel(left).localeCompare(getPermissionAreaLabel(right)) ||
    (left.displayName ?? left.name).localeCompare(right.displayName ?? right.name) ||
    left.name.localeCompare(right.name)
  );
}

function normalizePermissionCatalogue(permissions: FoundationPermissionDefinitionItem[]) {
  const byName = new Map<string, FoundationPermissionDefinitionItem>();
  for (const permission of [...permissions].sort(comparePermissions)) {
    const name = permission.name.trim();
    if (name && !byName.has(name.toLocaleLowerCase())) {
      byName.set(name.toLocaleLowerCase(), { ...permission, name });
    }
  }
  return [...byName.values()];
}

function buildPermissionTreeModel(
  permissions: FoundationPermissionDefinitionItem[],
  currentNames: string[]
): FoundationAdminRolePermissionNode[] {
  const currentByName = new Map(currentNames.map((name) => [name.toLocaleLowerCase(), name]));
  const catalogueByName = new Map(permissions.map((permission) => [permission.name.toLocaleLowerCase(), permission]));
  const completeCatalogue = [...permissions];
  for (const currentName of currentNames) {
    if (!catalogueByName.has(currentName.toLocaleLowerCase())) {
      completeCatalogue.push({
        name: currentName,
        displayName: currentName,
        description: "This current permission is not present in the loaded catalogue.",
        group: "Unavailable",
        isActive: false
      });
    }
  }

  const groups = new Map<string, { label: string; areas: Map<string, { label: string; leaves: FoundationAdminRolePermissionNode[] }> }>();
  for (const permission of completeCatalogue.sort(comparePermissions)) {
    const catalogueName = permission.name.trim();
    const exactName = currentByName.get(catalogueName.toLocaleLowerCase()) ?? catalogueName;
    const groupLabel = permission.group?.trim() || "General";
    const groupId = `permission-group:${slugPermissionNodeId(groupLabel)}`;
    const areaLabel = getPermissionAreaLabel(permission);
    const areaId = `permission-area:${slugPermissionNodeId(groupLabel)}:${slugPermissionNodeId(areaLabel)}`;
    const group = groups.get(groupId) ?? { label: groupLabel, areas: new Map() };
    const area = group.areas.get(areaId) ?? { label: areaLabel, leaves: [] };
    const unavailableReason = getPermissionUnavailableReason(permission, catalogueByName.has(catalogueName.toLocaleLowerCase()));
    area.leaves.push({
      id: exactName,
      kind: "permission",
      label: formatAdminProseForDisplay(permission.displayName) || exactName,
      key: exactName,
      description: formatAdminProseForDisplay(permission.description) || undefined,
      isHighImpact: isHighImpactPermissionName(catalogueName),
      isUnavailable: Boolean(unavailableReason),
      unavailableReason,
      selectable: isPermissionSelectable(permission)
    });
    group.areas.set(areaId, area);
    groups.set(groupId, group);
  }

  return [...groups.entries()]
    .sort(([, left], [, right]) => comparePermissionGroupLabels(left.label, right.label))
    .map(([groupId, group]) => {
      const children = [...group.areas.entries()]
        .sort(([, left], [, right]) => left.label.localeCompare(right.label))
        .map(([areaId, area]) => ({
          id: areaId,
          kind: "area" as const,
          label: area.label,
          count: area.leaves.length,
          children: area.leaves.sort((left, right) => left.label.localeCompare(right.label) || left.id.localeCompare(right.id))
        }));
      return {
        id: groupId,
        kind: "group" as const,
        label: formatAdminProseForDisplay(group.label) || group.label,
        count: children.reduce((total, area) => total + (area.count ?? 0), 0),
        children
      };
    });
}

function flattenPermissionNodes(items: FoundationAdminRolePermissionNode[]): FoundationAdminRolePermissionNode[] {
  return items.flatMap((item) => [item, ...flattenPermissionNodes(item.children ?? [])]);
}

function getPermissionBranchNodeIds(items: FoundationAdminRolePermissionNode[]) {
  return flattenPermissionNodes(items).filter((item) => (item.children?.length ?? 0) > 0).map((item) => item.id);
}

function normalizeNodeIds(requestedIds: string[], allowedIds: string[]) {
  const allowed = new Set(allowedIds);
  return [...new Set(requestedIds.filter((id) => allowed.has(id)))];
}

function getPermissionChangeSummary(previous: readonly string[], next: readonly string[]) {
  const previousSet = new Set(previous.map((name) => name.toLocaleLowerCase()));
  const nextSet = new Set(next.map((name) => name.toLocaleLowerCase()));
  return {
    added: next.filter((name) => !previousSet.has(name.toLocaleLowerCase())),
    removed: previous.filter((name) => !nextSet.has(name.toLocaleLowerCase()))
  };
}

function createPermissionChangeItems(
  keys: string[],
  catalogueByName: Map<string, FoundationPermissionDefinitionItem>
): FoundationAdminRolePermissionChangeItem[] {
  return keys.map((key) => {
    const permission = catalogueByName.get(key.toLocaleLowerCase());
    const label = formatAdminProseForDisplay(permission?.displayName);
    return { key, label: label || undefined, text: label ? `${label} — ${key}` : key };
  });
}

function getPermissionAreaLabel(permission: FoundationPermissionDefinitionItem) {
  const parts = permission.name.split(".").filter(Boolean);
  return humanizePermissionSegment(parts.length > 1 ? parts[1] : permission.group || "General");
}

function getPermissionUnavailableReason(permission: FoundationPermissionDefinitionItem, isInCatalogue: boolean) {
  if (!isInCatalogue) return "Missing from the current permission catalogue; this existing grant is retained until removed.";
  if (permission.isDeleted === true) return "Deleted permissions cannot be newly assigned; this existing grant may be removed.";
  if (permission.isActive === false) return "Inactive permissions cannot be newly assigned; this existing grant may be removed.";
  return undefined;
}

function isPermissionSelectable(permission: FoundationPermissionDefinitionItem) {
  return permission.isActive !== false && permission.isDeleted !== true;
}

function comparePermissionGroupLabels(left: string, right: string) {
  const leftPriority = left.trim().toLocaleLowerCase() === "identity" ? 0 : 1;
  const rightPriority = right.trim().toLocaleLowerCase() === "identity" ? 0 : 1;
  return leftPriority - rightPriority || left.localeCompare(right);
}

function slugPermissionNodeId(value: string) {
  return value.trim().toLocaleLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "") || "general";
}

function humanizePermissionSegment(value: string) {
  return value.replace(/([a-z])([A-Z])/g, "$1 $2").replace(/[-_.]+/g, " ").trim()
    .replace(/\w\S*/g, (word) => word.charAt(0).toUpperCase() + word.slice(1));
}

function toPermissionWorkflowError(error: unknown): FoundationAdminRolePermissionWorkflowError {
  if (error instanceof ApiError) {
    return {
      isConflict: error.status === 409,
      isForbidden: error.status === 403,
      message: error.problem?.detail || error.problem?.title || error.message || getApiErrorMessage(error)
    };
  }

  return { isConflict: false, isForbidden: false, message: getApiErrorMessage(error) };
}

function getHighImpactPermissionChanges(previous: readonly string[], next: readonly string[]) {
  const previousSet = new Set(previous.map((permissionName) => permissionName.toLocaleLowerCase()));
  const nextSet = new Set(next.map((permissionName) => permissionName.toLocaleLowerCase()));
  const changed = new Set<string>();

  for (const permissionName of highRiskPermissionNames) {
    const key = permissionName.toLocaleLowerCase();
    if (previousSet.has(key) !== nextSet.has(key)) {
      changed.add(permissionName);
    }
  }

  return [...changed].sort((left, right) => left.localeCompare(right));
}

function isHighImpactPermissionName(permissionName: string) {
  const key = permissionName.toLocaleLowerCase();
  return [...highRiskPermissionNames].some((name) => name.toLocaleLowerCase() === key);
}

function retainsRolePermissionManagement(permissionNames: readonly string[]) {
  return permissionNames.some(
    (permissionName) =>
      stringEquals(permissionName, "foundation.identity.manage") ||
      stringEquals(permissionName, "foundation.roles.manage")
  );
}

function toRoleFormValues(role?: FoundationAdminRoleItem | null): FoundationAdminRoleFormValues {
  return {
    name: role?.name ?? "",
    description: role?.description ?? "",
    isActive: role?.isActive ?? true
  };
}

function createRoleFormSnapshot(values: FoundationAdminRoleFormValues) {
  return JSON.stringify({
    name: values.name.trim(),
    description: emptyToNull(values.description),
    isActive: values.isActive
  });
}

function resolveOptionalTextUpdate(
  initialValue: string | null | undefined,
  submittedValue: string | null
): FoundationAdminRoleUpdateInput["description"] {
  const normalizedInitialValue = emptyToNull(initialValue ?? "");
  if (normalizedInitialValue === submittedValue) {
    return { intent: "keep" };
  }

  return submittedValue === null
    ? { intent: "clear" }
    : { intent: "set", value: submittedValue };
}

function getFirstRoleFormErrorField(errors: FoundationAdminRoleFormErrors): FoundationAdminRoleFormField | null {
  return (["name", "description", "isActive", "form"] satisfies FoundationAdminRoleFormField[])
    .find((field) => Boolean(errors[field])) ?? null;
}

function validateRoleForm(values: FoundationAdminRoleFormValues, role?: FoundationAdminRoleItem | null): FoundationAdminRoleFormErrors {
  const errors: FoundationAdminRoleFormErrors = {};
  const name = values.name.trim();

  if (!name) {
    errors.name = "Role name is required.";
  } else if (name.length > 256) {
    errors.name = "Role name must be 256 characters or fewer.";
  }

  if (values.description.trim().length > 512) {
    errors.description = "Description must be 512 characters or fewer.";
  }

  if (role?.isSystemRole === true && name !== (role.name ?? "")) {
    errors.name = "System role names cannot be changed.";
  }

  if (isAdminRoleName(role) && !values.isActive) {
    errors.isActive = "The Admin role cannot be disabled in this workflow.";
    errors.form = "The Admin role cannot be disabled in this workflow.";
  }

  return errors;
}

function emptyToNull(value: string) {
  const trimmed = value.trim();
  return trimmed.length ? trimmed : null;
}

function formatRoleLabel(role: FoundationAdminRoleItem) {
  return role.displayName || role.name || role.id;
}

function formatAdminProseForDisplay(value: string | null | undefined) {
  const description = value?.trim();
  if (!description) {
    return "";
  }

  const cleaned = description
    .replace(/\bFoundation administrator\b/gi, "Administrator")
    .replace(/\bFoundation identity\b/gi, "identity")
    .replace(/\bFoundation permission\b/gi, "permission")
    .replace(/\bFoundation permissions\b/gi, "permissions")
    .replace(/\bFoundation role\b/gi, "role")
    .replace(/\bFoundation roles\b/gi, "roles")
    .replace(/\bFoundation user\b/gi, "user")
    .replace(/\bFoundation users\b/gi, "users")
    .replace(/\bFoundation\s+/gi, "")
    .trim();

  return cleaned.replace(/^[a-z]/, (character) => character.toLocaleUpperCase());
}

function getRoleUserCountHref(role: FoundationAdminRoleItem, navigation?: FoundationAdminRoleNavigationConfig) {
  if (typeof role.userCount !== "number" || !Number.isFinite(role.userCount)) {
    return null;
  }

  const href = navigation?.getUserCountHref?.(role)?.trim();
  return href || null;
}

function getRoleActionTrace(
  role: FoundationAdminRoleItem,
  mutations?: FoundationAdminRoleMutationConfig
): FoundationAdminRoleActionTrace {
  const isDeleted = role.isDeleted === true;
  const isSystemRole = role.isSystemRole === true;
  const hasPermissionAssignmentMutation = Boolean(mutations?.permissionAssignment);
  const hasSoftDeleteMutation = Boolean(mutations?.softDelete);
  const hasRestoreMutation = Boolean(mutations?.restore);

  return {
    hasPermissionAssignmentMutation,
    hasRestoreMutation,
    hasSoftDeleteMutation,
    isDeleted,
    isSystemRole,
    canSeePermissionAssignment: hasPermissionAssignmentMutation,
    canSeeSoftDelete: hasSoftDeleteMutation && !isDeleted,
    canSeeRestore: hasRestoreMutation && isDeleted
  };
}

function formatBooleanLabel(value: boolean | null | undefined) {
  if (value === null || value === undefined) {
    return "-";
  }

  return value ? "Yes" : "No";
}

function formatRoleCount(value: number | null | undefined) {
  return typeof value === "number" && Number.isFinite(value) ? value.toLocaleString() : "-";
}

function normalizeRoleDisplayMode(value: unknown): FoundationAdminRoleDisplayMode {
  return value === "table" ? "table" : "cards";
}

function normalizeRoleLifecycleStatus(value: unknown): FoundationAdminRoleLifecycleFilter {
  return value === "inactive" || value === "deleted" ? value : "active";
}

function normalizeRoleTypeFilter(value: unknown): FoundationAdminRoleTypeFilter {
  return value === "system" || value === "custom" ? value : "all";
}

function parseRoleSortControlValue(value: string) {
  const [field, direction] = value.split(":");

  return {
    field: field || "Name",
    direction: direction === "desc" ? "desc" as const : "asc" as const
  };
}

function toRoleSortControlValue(sortField: string, sortDirection: "asc" | "desc") {
  const value = `${sortField}:${sortDirection}`;

  return roleSortOptions.some((option) => option.value === value) ? value : "Name:asc";
}

function nextSortDirection(currentField: string, currentDirection: "asc" | "desc", nextField: string) {
  return currentField === nextField && currentDirection === "asc" ? "desc" : "asc";
}

function isAdminRoleName(role?: FoundationAdminRoleItem | null) {
  return stringEquals(role?.name, "Admin") || stringEquals(role?.displayName, "Admin");
}

function stringEquals(left: string | null | undefined, right: string) {
  return String(left ?? "").toLocaleLowerCase() === right.toLocaleLowerCase();
}

function roleMutationActionLabel(mode: RoleMutationMode) {
  switch (mode) {
    case "create":
      return "create roles";
    case "update":
      return "update roles";
    case "softDelete":
      return "soft-delete roles";
    case "restore":
      return "restore roles";
    case "permissions":
      return "update role permissions";
  }
}

function toRoleMutationError(error: unknown, mode: RoleMutationMode): RoleMutationErrorState {
  const actionLabel = roleMutationActionLabel(mode);

  if (error instanceof ApiError) {
    const fieldErrors = mapProblemFieldErrors(error.problem?.errors);
    const controlledMessage = error.problem?.detail || error.problem?.title || error.message;

    if (error.status === 400 || error.status === 422) {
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
        message: controlledMessage || "This role is no longer available. Refresh roles and try again.",
        fieldErrors,
        isConflict: false
      };
    }

    if (error.status === 409) {
      return {
        message: controlledMessage || "This role changed since you opened it. Refresh and try again.",
        fieldErrors,
        isConflict: true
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

function mapProblemFieldErrors(errors: Record<string, string[]> | undefined): FoundationAdminRoleFormErrors {
  if (!errors) {
    return {};
  }

  return Object.entries(errors).reduce<FoundationAdminRoleFormErrors>((mapped, [field, messages]) => {
    const key = field.charAt(0).toLowerCase() + field.slice(1);
    if (key === "name" || key === "description" || key === "isActive") {
      mapped[key] = messages.join(", ");
    } else {
      mapped.form = [mapped.form, `${field}: ${messages.join(", ")}`].filter(Boolean).join("; ");
    }

    return mapped;
  }, {});
}
