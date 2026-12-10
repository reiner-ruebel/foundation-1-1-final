import { ChevronRight, Pencil, Plus, RefreshCw, RotateCcw, Save, Trash2, Undo2 } from "lucide-react";
import { useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { ApiError, getApiErrorMessage } from "../api/apiErrors";
import { PermissionGate } from "../auth/PermissionGate";
import type { PermissionRequirement } from "../auth/permissionModel";
import { usePermissions } from "../auth/usePermissions";
import { Alert } from "../components/Alert";
import { BasicTable, type BasicTableColumn } from "../components/BasicTable";
import { Button } from "../components/Button";
import { Card } from "../components/Card";
import { EmptyState } from "../components/EmptyState";
import { LoadingState } from "../components/LoadingState";
import { Modal } from "../components/Modal";
import { SelectInput } from "../components/SelectInput";
import { StatusBadge } from "../components/StatusBadge";
import { TextInput } from "../components/TextInput";
import { useFoundationDateTime } from "../dateTime/FoundationDateTime";
import { cn } from "../utilities/cn";
import { AdminDetailPanel } from "./AdminDetailPanel";
import { AdminListControls } from "./AdminListControls";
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
  FoundationAdminCompanyCreateInput,
  FoundationAdminCompanyItem,
  FoundationAdminCompanyMetadataConfig,
  FoundationAdminCompanyMutationConfig,
  FoundationAdminCompanyTreeConfig,
  FoundationAdminCompanyTreeNodeItem,
  FoundationAdminCompanyUpdateInput,
  FoundationAdminPanelCommonProps,
  FoundationCompanyMetadataDefinitionDto,
  FoundationCompanyMetadataTarget,
  FoundationCompanyMetadataValueSource,
  FoundationCompanyMetadataValueType,
  FoundationResolvedCompanyMetadataDto
} from "./types";

type CompaniesAdminPanelProps = FoundationAdminPanelCommonProps<FoundationAdminCompanyItem> & {
  companyMetadata?: FoundationAdminCompanyMetadataConfig;
  companyTree?: FoundationAdminCompanyTreeConfig;
  mutations?: FoundationAdminCompanyMutationConfig;
};

type CompanyMetadataMessage = {
  key?: string;
  text: string;
  severity: "success" | "error";
};

type CompanyFormValues = {
  name: string;
  displayName: string;
  externalCode: string;
  isActive: boolean;
};

type CompanyFormErrors = Partial<Record<keyof CompanyFormValues | "form", string>>;

type CompanyMutationMode = "create" | "update" | "softDelete" | "restore";

type CompanyCreateContext = {
  parent: FoundationAdminCompanyItem | null;
} | null;

type CompanyMutationErrorState = {
  message: string;
  fieldErrors: CompanyFormErrors;
  isConflict: boolean;
};

const defaultCompanyManageRequirement: PermissionRequirement = {
  mode: "permission",
  anyOf: ["foundation.companies.manage", "foundation.identity.manage"]
};

export function CompaniesAdminPanel(props: CompaniesAdminPanelProps) {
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
    onSearchTextChange,
    onIncludeDeletedChange,
    onRefresh,
    onSelect,
    onNextPage,
    onPreviousPage,
    companyMetadata,
    companyTree,
    mutations
  } = props;

  const [createContext, setCreateContext] = useState<CompanyCreateContext>(null);
  const [editCompany, setEditCompany] = useState<FoundationAdminCompanyItem | null>(null);
  const [softDeleteCompany, setSoftDeleteCompany] = useState<FoundationAdminCompanyItem | null>(null);
  const [restoreCompany, setRestoreCompany] = useState<FoundationAdminCompanyItem | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);
  const companyActionMutationKeys = formatAdminActionTraceMutationKeys([
    ["create", mutations?.create],
    ["update", mutations?.update],
    ["softDelete", mutations?.softDelete],
    ["restore", mutations?.restore]
  ]);

  const selectedTreeNode = useMemo(
    () => findCompanyTreeNode(companyTree?.nodes ?? [], selectedItem?.id),
    [companyTree?.nodes, selectedItem?.id]
  );
  const selectedCompany = selectedTreeNode ?? selectedItem;
  const selectedTreeNodeId = companyTree?.selectedNodeId ?? selectedItem?.id ?? null;

  const handleCreateSuccess = (company: FoundationAdminCompanyItem) => {
    setSuccessMessage(company.parentCompanyId ? "Sub-company created." : "Company created.");
    setCreateContext(null);
    onSelect(company);
    onRefresh();
    companyTree?.onRefresh();
    mutations?.onSuccess?.(company);
  };

  const handleUpdateSuccess = (company: FoundationAdminCompanyItem) => {
    setSuccessMessage("Company updated.");
    setEditCompany(null);
    onSelect(company);
    onRefresh();
    companyTree?.onRefresh();
    mutations?.onSuccess?.(company);
  };

  const handleLifecycleSuccess = (message: string) => {
    setSuccessMessage(message);
    setSoftDeleteCompany(null);
    setRestoreCompany(null);
    onRefresh();
    companyTree?.onRefresh();
    mutations?.onSuccess?.(null);
  };

  const columns: BasicTableColumn<FoundationAdminCompanyItem>[] = [
    { key: "name", header: "Company name", render: (company) => formatAdminNullable(company.name) },
    { key: "displayName", header: "Display name", render: (company) => formatAdminNullable(company.displayName) },
    { key: "externalCode", header: "External code", render: (company) => formatAdminNullable(company.externalCode) },
    {
      key: "status",
      header: "Status",
      render: (company) => <StatusBadge label={adminStatusLabel(company)} severity={adminStatusSeverity(company)} />
    },
    { key: "users", header: "User count", render: (company) => formatOptionalCount(company.assignedUserCount) },
    { key: "created", header: "Created", render: (company) => formatAdminDateTime(company.createdAtUtc, dateTime) },
    {
      key: "actions",
      header: "Actions",
      render: (company) => {
        const trace = getCompanyActionTrace(company, mutations);

        return (
          <div
            className="flex flex-wrap gap-2"
            data-testid="foundation-companies-admin-row-action-trace"
            data-row-label={formatAdminActionTraceLabel(company.name, company.displayName, company.externalCode)}
            data-mutation-keys={companyActionMutationKeys}
            data-has-soft-delete-mutation={formatAdminActionTraceBoolean(trace.hasSoftDeleteMutation)}
            data-is-deleted={formatAdminActionTraceBoolean(trace.isDeleted)}
            data-can-see-soft-delete={formatAdminActionTraceBoolean(trace.canSeeSoftDelete)}
            data-can-see-restore={formatAdminActionTraceBoolean(trace.canSeeRestore)}
          >
            <Button type="button" variant="secondary" size="sm" onClick={() => onSelect(company)}>
              View
            </Button>
            {mutations?.update && !company.isDeleted ? (
              <PermissionGate
                required={getCompanyManageRequirement(mutations.update.required)}
                behavior="disable"
                disabledReason="Requires foundation.companies.manage."
              >
                <Button
                  type="button"
                  variant="secondary"
                  size="sm"
                  icon={<Pencil className="h-4 w-4" />}
                  onClick={() => {
                    setSuccessMessage(null);
                    onSelect(company);
                    setEditCompany(company);
                  }}
                >
                  Edit
                </Button>
              </PermissionGate>
            ) : null}
            {mutations?.softDelete && !company.isDeleted ? (
              <PermissionGate
                required={getCompanyManageRequirement(mutations.softDelete.required)}
                behavior="disable"
                disabledReason="Requires foundation.companies.manage."
              >
                <Button
                  type="button"
                  variant="danger"
                  size="sm"
                  icon={<Trash2 className="h-4 w-4" />}
                  onClick={() => {
                    setSuccessMessage(null);
                    onSelect(company);
                    setSoftDeleteCompany(company);
                  }}
                >
                  Soft-delete
                </Button>
              </PermissionGate>
            ) : null}
            {mutations?.restore && company.isDeleted ? (
              <PermissionGate
                required={getCompanyManageRequirement(mutations.restore.required)}
                behavior="disable"
                disabledReason="Requires foundation.companies.manage."
              >
                <Button
                  type="button"
                  variant="secondary"
                  size="sm"
                  icon={<Undo2 className="h-4 w-4" />}
                  onClick={() => {
                    setSuccessMessage(null);
                    onSelect(company);
                    setRestoreCompany(company);
                  }}
                >
                  Restore
                </Button>
              </PermissionGate>
            ) : null}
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
        data-testid="foundation-companies-admin-action-trace"
        data-mutation-keys={companyActionMutationKeys}
        data-has-soft-delete-mutation={formatAdminActionTraceBoolean(Boolean(mutations?.softDelete))}
      />
      <div className="grid gap-4 xl:grid-cols-[minmax(0,1.4fr)_minmax(360px,0.8fr)]">
        <div className="grid gap-4">
          <Card title="Companies" description="Foundation companies and working-context records.">
            {successMessage ? <Alert className="mb-4" severity="success" message={successMessage} /> : null}

            {mutations?.create ? (
              <div className="mb-4 flex justify-end">
                <PermissionGate
                  required={getCompanyManageRequirement(mutations.create.required)}
                  behavior="disable"
                  disabledReason="Requires foundation.companies.manage."
                >
                  <Button
                    type="button"
                    icon={<Plus className="h-4 w-4" />}
                    onClick={() => {
                      setSuccessMessage(null);
                      setCreateContext({ parent: null });
                    }}
                  >
                    Create company
                  </Button>
                </PermissionGate>
              </div>
            ) : null}

            <AdminListControls
              searchText={searchText}
              includeDeleted={includeDeleted}
              includeDeletedHelpText="Shows soft-deleted companies so Restore is available."
              isLoading={isLoading}
              onSearchTextChange={onSearchTextChange}
              onIncludeDeletedChange={onIncludeDeletedChange}
              onRefresh={onRefresh}
            />
            {error ? <EmptyState title="Companies could not be loaded" description={error} /> : isLoading ? (
              <LoadingState label="Loading companies" />
            ) : (
              <BasicTable
                columns={columns}
                rows={items}
                getRowKey={(company, index) => company.id || company.name || String(index)}
                emptyTitle="No companies found"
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

          {companyTree ? (
            <Card title="Company hierarchy" description="Root companies and sub-companies from the Foundation hierarchy API.">
              <CompanyTree
                config={companyTree}
                selectedNodeId={selectedTreeNodeId}
                canCreate={Boolean(mutations?.create)}
                createRequirement={getCompanyManageRequirement(mutations?.create?.required)}
                onAddSubCompany={(company) => {
                  setSuccessMessage(null);
                  setCreateContext({ parent: company });
                }}
              />
            </Card>
          ) : null}
        </div>

        <CompanyDetail
          company={selectedCompany}
          companyMetadata={companyMetadata}
          mutations={mutations}
          onAddSubCompany={
            mutations?.create
              ? (company) => {
                  setSuccessMessage(null);
                  setCreateContext({ parent: company });
                }
              : undefined
          }
          onEdit={(company) => {
            setSuccessMessage(null);
            setEditCompany(company);
          }}
          onSoftDelete={(company) => {
            setSuccessMessage(null);
            setSoftDeleteCompany(company);
          }}
          onRestore={(company) => {
            setSuccessMessage(null);
            setRestoreCompany(company);
          }}
        />
      </div>

      {createContext && mutations?.create ? (
        <CompanyFormModal
          mode="create"
          parentCompany={createContext.parent}
          onClose={() => setCreateContext(null)}
          onSubmit={mutations.create.onSubmit}
          onSuccess={handleCreateSuccess}
        />
      ) : null}

      {editCompany && mutations?.update ? (
        <CompanyFormModal
          mode="update"
          company={editCompany}
          onClose={() => setEditCompany(null)}
          onRefresh={onRefresh}
          onSubmit={(input) => mutations.update!.onSubmit(editCompany, input)}
          onSuccess={handleUpdateSuccess}
        />
      ) : null}

      {softDeleteCompany && mutations?.softDelete ? (
        <CompanyLifecycleModal
          mode="softDelete"
          company={softDeleteCompany}
          onClose={() => setSoftDeleteCompany(null)}
          onSubmit={() => mutations.softDelete!.onSubmit(softDeleteCompany)}
          onSuccess={() => handleLifecycleSuccess("Company soft-deleted.")}
        />
      ) : null}

      {restoreCompany && mutations?.restore ? (
        <CompanyLifecycleModal
          mode="restore"
          company={restoreCompany}
          onClose={() => setRestoreCompany(null)}
          onSubmit={() => mutations.restore!.onSubmit(restoreCompany)}
          onSuccess={() => handleLifecycleSuccess("Company restored.")}
        />
      ) : null}
    </>
  );
}

function CompanyTree({
  config,
  selectedNodeId,
  canCreate,
  createRequirement,
  onAddSubCompany
}: {
  config: FoundationAdminCompanyTreeConfig;
  selectedNodeId: string | null;
  canCreate: boolean;
  createRequirement: PermissionRequirement;
  onAddSubCompany: (company: FoundationAdminCompanyItem) => void;
}) {
  if (config.error) {
    return (
      <div className="grid gap-3">
        <EmptyState title="Company hierarchy could not be loaded" description={config.error} />
        <div>
          <Button type="button" variant="secondary" icon={<RefreshCw className="h-4 w-4" />} onClick={config.onRefresh}>
            Refresh hierarchy
          </Button>
        </div>
      </div>
    );
  }

  if (config.isLoading) {
    return <LoadingState label="Loading company hierarchy" />;
  }

  if (!config.nodes.length) {
    return (
      <div className="grid gap-3">
        <EmptyState title="No company hierarchy yet" description="Create a root company, then add sub-companies from the tree." />
        <CompanyTreeLegend config={config} />
      </div>
    );
  }

  return (
    <div className="grid gap-3">
      <CompanyTreeLegend config={config} />
      <div className="grid gap-2" role="tree" aria-label="Company hierarchy">
        {config.nodes.map((node) => (
          <CompanyTreeNode
            key={node.id}
            node={node}
            selectedNodeId={selectedNodeId}
            canCreate={canCreate}
            createRequirement={createRequirement}
            onAddSubCompany={onAddSubCompany}
            onSelect={config.onSelect}
          />
        ))}
      </div>
    </div>
  );
}

function CompanyTreeLegend({ config }: { config: FoundationAdminCompanyTreeConfig }) {
  return (
    <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-[var(--foundation-color-text-subtle)]">
      <span>
        {config.includeDeleted ? "Deleted companies included" : "Deleted companies hidden"};{" "}
        {config.includeInactive ? "inactive companies included" : "inactive companies hidden"}.
      </span>
      <Button type="button" size="sm" variant="secondary" icon={<RefreshCw className="h-4 w-4" />} onClick={config.onRefresh}>
        Refresh hierarchy
      </Button>
    </div>
  );
}

function CompanyTreeNode({
  node,
  selectedNodeId,
  canCreate,
  createRequirement,
  onAddSubCompany,
  onSelect
}: {
  node: FoundationAdminCompanyTreeNodeItem;
  selectedNodeId: string | null;
  canCreate: boolean;
  createRequirement: PermissionRequirement;
  onAddSubCompany: (company: FoundationAdminCompanyItem) => void;
  onSelect: (company: FoundationAdminCompanyItem) => void;
}) {
  const children = node.children ?? [];
  const isSelected = selectedNodeId === node.id;
  const depth = Math.max(0, node.depth ?? 0);

  return (
    <div className="grid gap-2" role="treeitem" aria-level={depth + 1} aria-selected={isSelected}>
      <div
        className={cn(
          "grid gap-3 rounded-[var(--foundation-radius-panel)] border p-3 sm:grid-cols-[minmax(0,1fr)_auto] sm:items-center",
          isSelected
            ? "border-[var(--foundation-color-primary)] bg-[var(--foundation-color-primary-soft)]"
            : "border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)]"
        )}
        data-testid={`foundation-company-tree-node-${node.id}`}
        data-depth={depth}
        style={{ marginLeft: `${Math.min(depth, 4) * 1.25}rem` }}
      >
        <button
          type="button"
          className="min-w-0 text-left"
          onClick={() => onSelect(node)}
        >
          <span className="flex min-w-0 items-center gap-2">
            <ChevronRight
              className={cn(
                "h-4 w-4 shrink-0 text-[var(--foundation-color-text-subtle)]",
                children.length ? "opacity-100" : "opacity-20"
              )}
              aria-hidden="true"
            />
            <span className="truncate text-sm font-semibold text-[var(--foundation-color-text)]">
              {formatCompanyLabel(node)}
            </span>
            <StatusBadge label={adminStatusLabel(node)} severity={adminStatusSeverity(node)} />
          </span>
          <span className="mt-2 flex flex-wrap gap-x-4 gap-y-1 pl-6 text-xs text-[var(--foundation-color-text-subtle)]">
            <span>{formatOptionalCount(node.childCount)} direct children</span>
            <span>{formatOptionalCount(node.assignedUserCount)} assigned users</span>
            <span>{formatOptionalCount(node.branchCompanyCount)} branch companies</span>
            <span>{formatOptionalCount(node.branchAssignedUserCount)} branch users</span>
          </span>
        </button>
        {canCreate && !node.isDeleted ? (
          <PermissionGate
            required={createRequirement}
            behavior="disable"
            disabledReason="Requires foundation.companies.manage."
          >
            <Button
              type="button"
              size="sm"
              variant="secondary"
              icon={<Plus className="h-4 w-4" />}
              data-testid={`foundation-company-tree-add-child-${node.id}`}
              onClick={() => onAddSubCompany(node)}
            >
              Add sub-company
            </Button>
          </PermissionGate>
        ) : null}
      </div>

      {children.map((child) => (
        <CompanyTreeNode
          key={child.id}
          node={child}
          selectedNodeId={selectedNodeId}
          canCreate={canCreate}
          createRequirement={createRequirement}
          onAddSubCompany={onAddSubCompany}
          onSelect={onSelect}
        />
      ))}
    </div>
  );
}

function CompanyDetail({
  company,
  companyMetadata,
  mutations,
  onAddSubCompany,
  onEdit,
  onSoftDelete,
  onRestore
}: {
  company: FoundationAdminCompanyItem | null;
  companyMetadata?: FoundationAdminCompanyMetadataConfig;
  mutations?: FoundationAdminCompanyMutationConfig;
  onAddSubCompany?: (company: FoundationAdminCompanyItem) => void;
  onEdit: (company: FoundationAdminCompanyItem) => void;
  onSoftDelete: (company: FoundationAdminCompanyItem) => void;
  onRestore: (company: FoundationAdminCompanyItem) => void;
}) {
  const dateTime = useFoundationDateTime();

  if (!company) {
    return (
      <AdminDetailPanel
        title="Company details"
        description="Select a company to inspect company metadata."
        emptyTitle="No company selected"
        emptyDescription="Choose View from the companies table."
        fields={[]}
      />
    );
  }

  return (
    <AdminDetailPanel
      title="Company details"
      description="Company identity fields and registered metadata."
      emptyTitle="No company selected"
      emptyDescription="Choose View from the companies table."
      fields={[
        { label: "Name", value: formatAdminNullable(company.name) },
        { label: "Display name", value: formatAdminNullable(company.displayName) },
        { label: "External code", value: formatAdminNullable(company.externalCode) },
        { label: "Parent company", value: formatAdminNullable(company.parentCompanyName) },
        { label: "Direct children", value: formatOptionalCount(company.childCount) },
        { label: "Assigned users", value: formatOptionalCount(company.assignedUserCount) },
        ...(company.branchCompanyCount !== null && company.branchCompanyCount !== undefined
          ? [{ label: "Branch companies", value: formatOptionalCount(company.branchCompanyCount) }]
          : []),
        ...(company.branchAssignedUserCount !== null && company.branchAssignedUserCount !== undefined
          ? [{ label: "Branch users", value: formatOptionalCount(company.branchAssignedUserCount) }]
          : []),
        { label: "Status", value: <StatusBadge label={adminStatusLabel(company)} severity={adminStatusSeverity(company)} /> },
        { label: "Created", value: formatAdminDateTime(company.createdAtUtc, dateTime) },
        { label: "Updated", value: formatAdminDateTime(company.updatedAtUtc, dateTime) }
      ]}
    >
      <CompanyDetailActions
        company={company}
        mutations={mutations}
        onAddSubCompany={onAddSubCompany}
        onEdit={onEdit}
        onSoftDelete={onSoftDelete}
        onRestore={onRestore}
      />
      {companyMetadata ? (
        <FoundationCompanyMetadataEditor company={company} config={companyMetadata} />
      ) : null}
    </AdminDetailPanel>
  );
}

function CompanyDetailActions({
  company,
  mutations,
  onAddSubCompany,
  onEdit,
  onSoftDelete,
  onRestore
}: {
  company: FoundationAdminCompanyItem;
  mutations?: FoundationAdminCompanyMutationConfig;
  onAddSubCompany?: (company: FoundationAdminCompanyItem) => void;
  onEdit: (company: FoundationAdminCompanyItem) => void;
  onSoftDelete: (company: FoundationAdminCompanyItem) => void;
  onRestore: (company: FoundationAdminCompanyItem) => void;
}) {
  if (!mutations?.create && !mutations?.update && !mutations?.softDelete && !mutations?.restore) {
    return null;
  }

  return (
    <div className="mb-4 grid gap-3">
      <div className="flex flex-wrap gap-2">
        {mutations.create && !company.isDeleted ? (
          <PermissionGate
            required={getCompanyManageRequirement(mutations.create.required)}
            behavior="disable"
            disabledReason="Requires foundation.companies.manage."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<Plus className="h-4 w-4" />}
              onClick={() => onAddSubCompany?.(company)}
            >
              Add sub-company
            </Button>
          </PermissionGate>
        ) : null}
        {mutations.update && !company.isDeleted ? (
          <PermissionGate
            required={getCompanyManageRequirement(mutations.update.required)}
            behavior="disable"
            disabledReason="Requires foundation.companies.manage."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<Pencil className="h-4 w-4" />}
              onClick={() => onEdit(company)}
            >
              Edit company
            </Button>
          </PermissionGate>
        ) : null}
        {mutations.softDelete && !company.isDeleted ? (
          <PermissionGate
            required={getCompanyManageRequirement(mutations.softDelete.required)}
            behavior="disable"
            disabledReason="Requires foundation.companies.manage."
          >
            <Button
              type="button"
              variant="danger"
              icon={<Trash2 className="h-4 w-4" />}
              onClick={() => onSoftDelete(company)}
            >
              Soft-delete
            </Button>
          </PermissionGate>
        ) : null}
        {mutations.restore && company.isDeleted ? (
          <PermissionGate
            required={getCompanyManageRequirement(mutations.restore.required)}
            behavior="disable"
            disabledReason="Requires foundation.companies.manage."
          >
            <Button
              type="button"
              variant="secondary"
              icon={<Undo2 className="h-4 w-4" />}
              onClick={() => onRestore(company)}
            >
              Restore
            </Button>
          </PermissionGate>
        ) : null}
      </div>
      <p className="text-xs text-[var(--foundation-color-text-subtle)]">
        Company lifecycle changes do not remove metadata or rewrite historical records.
      </p>
    </div>
  );
}

type CompanyFormModalProps =
  | {
      mode: "create";
      company?: never;
      parentCompany?: FoundationAdminCompanyItem | null;
      onClose: () => void;
      onRefresh?: never;
      onSubmit: (input: FoundationAdminCompanyCreateInput) => Promise<FoundationAdminCompanyItem>;
      onSuccess: (company: FoundationAdminCompanyItem) => void;
    }
  | {
      mode: "update";
      company: FoundationAdminCompanyItem;
      onClose: () => void;
      onRefresh: () => void;
      onSubmit: (input: FoundationAdminCompanyUpdateInput) => Promise<FoundationAdminCompanyItem>;
      onSuccess: (company: FoundationAdminCompanyItem) => void;
    };

function CompanyFormModal(props: CompanyFormModalProps) {
  const { mode, company, onClose, onSuccess } = props;
  const [values, setValues] = useState<CompanyFormValues>(() => toCompanyFormValues(company));
  const [errors, setErrors] = useState<CompanyFormErrors>({});
  const [errorState, setErrorState] = useState<CompanyMutationErrorState | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const isCreate = mode === "create";
  const parentCompany = isCreate ? props.parentCompany ?? null : null;

  const setTextField = (field: keyof CompanyFormValues, value: string) => {
    setValues((current) => ({ ...current, [field]: value }));
    setErrors((current) => ({ ...current, [field]: undefined, form: undefined }));
    setErrorState(null);
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const validationErrors = validateCompanyForm(values);
    if (Object.keys(validationErrors).length) {
      setErrors(validationErrors);
      return;
    }

    setIsSaving(true);
    setErrorState(null);

    try {
      const baseInput = {
        name: values.name.trim(),
        displayName: emptyToNull(values.displayName),
        externalCode: emptyToNull(values.externalCode),
        isActive: values.isActive
      };
      const saved = isCreate
        ? await props.onSubmit(parentCompany ? { ...baseInput, parentCompanyId: parentCompany.id } : baseInput)
        : await props.onSubmit({
            ...baseInput,
            concurrencyStamp: company?.concurrencyStamp ?? ""
          });
      onSuccess(saved);
    } catch (error) {
      const mutationError = toCompanyMutationError(error, mode);
      setErrorState(mutationError);
      setErrors(mutationError.fieldErrors);
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <Modal title={isCreate ? (parentCompany ? "Add sub-company" : "Create company") : "Edit company"} isOpen onClose={onClose}>
      <form className="grid gap-4" noValidate onSubmit={handleSubmit}>
        {errorState ? (
          <div className="grid gap-3">
            <Alert
              severity={errorState.isConflict ? "warning" : "error"}
              title={errorState.isConflict ? "Refresh required" : isCreate ? "Create failed" : "Update failed"}
              message={errorState.message}
            />
            {errorState.isConflict && !isCreate ? (
              <div>
                <Button type="button" variant="secondary" size="sm" onClick={props.onRefresh}>
                  Refresh companies
                </Button>
              </div>
            ) : null}
          </div>
        ) : null}
        {errors.form ? <Alert severity="error" message={errors.form} /> : null}

        {isCreate && parentCompany ? (
          <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm">
            <p className="text-xs font-semibold uppercase text-[var(--foundation-color-text-subtle)]">Parent company</p>
            <p className="mt-1 font-medium text-[var(--foundation-color-text)]">{formatCompanyLabel(parentCompany)}</p>
          </div>
        ) : null}

        <div className="grid gap-3 sm:grid-cols-2">
          <TextInput
            label="Name"
            value={values.name}
            error={errors.name}
            required
            autoComplete="off"
            onChange={(event) => setTextField("name", event.target.value)}
          />
          <TextInput
            label="Display name"
            value={values.displayName}
            error={errors.displayName}
            autoComplete="organization"
            onChange={(event) => setTextField("displayName", event.target.value)}
          />
          <TextInput
            label="External code"
            value={values.externalCode}
            error={errors.externalCode}
            autoComplete="off"
            onChange={(event) => setTextField("externalCode", event.target.value)}
          />
          <label className="flex h-10 items-center gap-2 self-end text-sm text-[var(--foundation-color-text-muted)]">
            <input
              checked={values.isActive}
              className="h-4 w-4 rounded border-[var(--foundation-color-control-border)]"
              type="checkbox"
              onChange={(event) => {
                setValues((current) => ({ ...current, isActive: event.target.checked }));
                setErrorState(null);
              }}
            />
            Active
          </label>
        </div>

        {!isCreate ? (
          <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-xs text-[var(--foundation-color-text-subtle)]">
            Company metadata remains managed in the separate metadata section.
          </div>
        ) : null}

        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" isLoading={isSaving}>
            {isCreate ? (parentCompany ? "Create sub-company" : "Create company") : "Save company"}
          </Button>
        </div>
      </form>
    </Modal>
  );
}

function CompanyLifecycleModal({
  mode,
  company,
  onClose,
  onSubmit,
  onSuccess
}: {
  mode: "softDelete" | "restore";
  company: FoundationAdminCompanyItem;
  onClose: () => void;
  onSubmit: () => Promise<void>;
  onSuccess: () => void;
}) {
  const [confirmation, setConfirmation] = useState("");
  const [errorState, setErrorState] = useState<CompanyMutationErrorState | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const isRestore = mode === "restore";
  const phrase = isRestore ? "RESTORE COMPANY" : "DELETE COMPANY";
  const actionLabel = isRestore ? "Restore company" : "Soft-delete company";

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (confirmation.trim() !== phrase) {
      setErrorState({
        message: `Type ${phrase} to confirm.`,
        fieldErrors: { form: `Type ${phrase} to confirm.` },
        isConflict: false
      });
      return;
    }

    setIsSaving(true);
    setErrorState(null);

    try {
      await onSubmit();
      onSuccess();
    } catch (error) {
      setErrorState(toCompanyMutationError(error, mode));
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <Modal title={actionLabel} isOpen onClose={onClose}>
      <form className="grid gap-4" noValidate onSubmit={handleSubmit}>
        {errorState ? (
          <Alert
            severity={errorState.isConflict ? "warning" : "error"}
            title={errorState.isConflict ? "Refresh required" : `${actionLabel} failed`}
            message={errorState.message}
          />
        ) : null}
        <Alert
          severity={isRestore ? "info" : "warning"}
          title={isRestore ? "Restore company" : "Historical records are retained"}
          message={
            isRestore
              ? "Restoring a company makes it available again, but it does not automatically change user assignments."
              : "Soft-delete hides the company from normal admin lists. Company metadata and historical premium records keep their point-in-time company ids and names."
          }
        />
        <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]">
          <p className="font-medium text-[var(--foundation-color-text)]">{formatCompanyLabel(company)}</p>
          <p className="mt-1 text-xs">Type {phrase} to confirm this lifecycle action.</p>
        </div>
        <TextInput
          label="Confirmation"
          value={confirmation}
          error={errorState?.fieldErrors.form}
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
          <Button type="submit" variant={isRestore ? "primary" : "danger"} isLoading={isSaving}>
            {actionLabel}
          </Button>
        </div>
      </form>
    </Modal>
  );
}

export function FoundationCompanyMetadataEditor({
  company,
  config
}: {
  company: FoundationCompanyMetadataTarget;
  config: FoundationAdminCompanyMetadataConfig;
}) {
  const permissions = usePermissions();
  const canManage = permissions.hasAnyPermission(["foundation.companies.manage"]);
  const canEditCompany = company.isActive !== false && company.isDeleted !== true;
  const loadGeneration = useRef(0);
  const [definitions, setDefinitions] = useState<FoundationCompanyMetadataDefinitionDto[]>([]);
  const [resolvedValues, setResolvedValues] = useState<Record<string, FoundationResolvedCompanyMetadataDto>>({});
  const [draftValues, setDraftValues] = useState<Record<string, string>>({});
  const [isLoading, setIsLoading] = useState(false);
  const [pendingAction, setPendingAction] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<CompanyMetadataMessage | null>(null);

  useEffect(() => {
    const generation = ++loadGeneration.current;
    let cancelled = false;

    async function load() {
      setIsLoading(true);
      setError(null);
      setMessage(null);
      setDraftValues({});
      setPendingAction(null);

      try {
        const [loadedDefinitions, loadedValues] = await Promise.all([
          config.getDefinitions(config.appId),
          config.listValues(company.id, config.appId)
        ]);

        if (cancelled || generation !== loadGeneration.current) {
          return;
        }

        const allDefinitions = loadedDefinitions.length
          ? loadedDefinitions
          : loadedValues.map((value) => value.definition);
        setDefinitions(allDefinitions);
        setResolvedValues(toResolvedMap(loadedValues));
      } catch (loadError) {
        if (!cancelled && generation === loadGeneration.current) {
          setDefinitions([]);
          setResolvedValues({});
          setError(getApiErrorMessage(loadError));
        }
      } finally {
        if (!cancelled && generation === loadGeneration.current) {
          setIsLoading(false);
        }
      }
    }

    void load();

    return () => {
      cancelled = true;
      if (generation === loadGeneration.current) {
        loadGeneration.current += 1;
      }
    };
  }, [company.id, config]);

  const visibleItems = useMemo(
    () =>
      definitions
        .filter((definition) => definition.isVisibleInAdmin)
        .sort(compareMetadataDefinitions)
        .map((definition) => ({
          definition,
          resolved: resolvedValues[definition.key] ?? createUnavailableValue(company.id, definition)
        })),
    [company.id, definitions, resolvedValues]
  );
  const groups = useMemo(() => groupMetadataItems(visibleItems), [visibleItems]);

  function refresh() {
    if (pendingAction) {
      return;
    }

    const generation = ++loadGeneration.current;
    setDefinitions([]);
    setResolvedValues({});
    setDraftValues({});
    setError(null);
    setMessage(null);
    setIsLoading(true);
    void Promise.all([config.getDefinitions(config.appId), config.listValues(company.id, config.appId)])
      .then(([loadedDefinitions, loadedValues]) => {
        if (generation !== loadGeneration.current) {
          return;
        }

        setDefinitions(loadedDefinitions.length ? loadedDefinitions : loadedValues.map((value) => value.definition));
        setResolvedValues(toResolvedMap(loadedValues));
      })
      .catch((refreshError) => {
        if (generation === loadGeneration.current) {
          setError(getApiErrorMessage(refreshError));
        }
      })
      .finally(() => {
        if (generation === loadGeneration.current) {
          setIsLoading(false);
        }
      });
  }

  async function saveValue(definition: FoundationCompanyMetadataDefinitionDto, resolved: FoundationResolvedCompanyMetadataDto) {
    const generation = loadGeneration.current;
    const actionKey = `${definition.key}:save`;
    const draftValue = draftValues[definition.key] ?? getEditableValue(resolved.effectiveValueJson, definition.valueType);
    setPendingAction(actionKey);
    setMessage(null);

    try {
      const updated = await config.setValue({
        companyId: company.id,
        appId: config.appId,
        key: definition.key,
        valueJson: serializeMetadataValue(draftValue, definition.valueType),
        expectedValueType: definition.valueType,
        concurrencyStamp: resolved.hasExplicitValue ? resolved.concurrencyStamp : null
      });
      if (generation !== loadGeneration.current) {
        return;
      }

      setResolvedValues((current) => ({ ...current, [definition.key]: updated }));
      setDraftValues((current) => removeKey(current, definition.key));
      setMessage({ key: definition.key, severity: "success", text: "Metadata value saved." });
    } catch (saveError) {
      if (generation === loadGeneration.current) {
        setMessage({ key: definition.key, severity: "error", text: getApiErrorMessage(saveError) });
      }
    } finally {
      if (generation === loadGeneration.current) {
        setPendingAction(null);
      }
    }
  }

  async function clearValue(definition: FoundationCompanyMetadataDefinitionDto, resolved: FoundationResolvedCompanyMetadataDto) {
    const generation = loadGeneration.current;
    const actionKey = `${definition.key}:clear`;
    setPendingAction(actionKey);
    setMessage(null);

    try {
      const updated = await config.clearValue({
        companyId: company.id,
        appId: config.appId,
        key: definition.key,
        concurrencyStamp: resolved.concurrencyStamp
      });
      if (generation !== loadGeneration.current) {
        return;
      }

      setResolvedValues((current) => ({ ...current, [definition.key]: updated }));
      setDraftValues((current) => removeKey(current, definition.key));
      setMessage({ key: definition.key, severity: "success", text: "Explicit value cleared." });
    } catch (clearError) {
      if (generation === loadGeneration.current) {
        setMessage({ key: definition.key, severity: "error", text: getApiErrorMessage(clearError) });
      }
    } finally {
      if (generation === loadGeneration.current) {
        setPendingAction(null);
      }
    }
  }

  return (
    <section className="grid gap-3" data-testid="foundation-company-metadata">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Company metadata</h3>
          <p className="mt-1 text-sm text-[var(--foundation-color-text-subtle)]">
            Registered app metadata for this company.
          </p>
        </div>
        <Button
          type="button"
          variant="secondary"
          size="sm"
          icon={<RefreshCw className="size-4" aria-hidden="true" />}
          isLoading={isLoading}
          disabled={isLoading || Boolean(pendingAction)}
          onClick={refresh}
        >
          Refresh
        </Button>
      </div>

      {error ? <Alert severity="error" title="Company metadata could not be loaded" message={error} /> : null}

      {message && !message.key ? <Alert severity={message.severity} message={message.text} /> : null}

      {isLoading ? <LoadingState label="Loading company metadata" /> : null}

      {!isLoading && !error && visibleItems.length === 0 ? (
        <EmptyState title="No company metadata" description="No visible metadata definitions are registered for this app." />
      ) : null}

      {groups.map((group) => (
        <section className="grid gap-2" key={group.category}>
          <div className="flex items-center justify-between gap-3">
            <h4 className="text-xs font-semibold uppercase text-[var(--foundation-color-text-subtle)]">{group.category}</h4>
            <span className="text-xs text-[var(--foundation-color-text-subtle)]">
              {group.items.length} {group.items.length === 1 ? "field" : "fields"}
            </span>
          </div>
          <div className="divide-y divide-[var(--foundation-color-border)] rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)]">
            {group.items.map(({ definition, resolved }) => (
              <CompanyMetadataField
                key={definition.key}
                company={company}
                definition={definition}
                resolved={resolved}
                draftValue={draftValues[definition.key]}
                message={message?.key === definition.key ? message : null}
                isPending={Boolean(pendingAction?.startsWith(`${definition.key}:`))}
                isSaving={pendingAction === `${definition.key}:save`}
                isClearing={pendingAction === `${definition.key}:clear`}
                canManage={canManage}
                canEditCompany={canEditCompany}
                onDraftValueChange={(value) => {
                  setDraftValues((current) => ({ ...current, [definition.key]: value }));
                  setMessage(null);
                }}
                onSave={saveValue}
                onClear={clearValue}
              />
            ))}
          </div>
        </section>
      ))}
    </section>
  );
}

function CompanyMetadataField({
  company,
  definition,
  resolved,
  draftValue,
  message,
  isPending,
  isSaving,
  isClearing,
  canManage,
  canEditCompany,
  onDraftValueChange,
  onSave,
  onClear
}: {
  company: FoundationCompanyMetadataTarget;
  definition: FoundationCompanyMetadataDefinitionDto;
  resolved: FoundationResolvedCompanyMetadataDto;
  draftValue?: string;
  message: CompanyMetadataMessage | null;
  isPending: boolean;
  isSaving: boolean;
  isClearing: boolean;
  canManage: boolean;
  canEditCompany: boolean;
  onDraftValueChange: (value: string) => void;
  onSave: (
    definition: FoundationCompanyMetadataDefinitionDto,
    resolved: FoundationResolvedCompanyMetadataDto
  ) => Promise<void>;
  onClear: (
    definition: FoundationCompanyMetadataDefinitionDto,
    resolved: FoundationResolvedCompanyMetadataDto
  ) => Promise<void>;
}) {
  const dateTime = useFoundationDateTime();
  const testKey = toTestKey(definition.key);
  const currentValue = draftValue ?? getEditableValue(resolved.effectiveValueJson, definition.valueType);
  const canEditDefinition = definition.isEditableInAdmin && !definition.isSensitive && definition.valueType !== "Json";
  const canSave = canManage && canEditCompany && canEditDefinition;
  const canClear = canSave && resolved.hasExplicitValue && Boolean(resolved.concurrencyStamp);
  const disabledReason = getDisabledReason(company, definition, canManage, canEditCompany);

  return (
    <article className="grid gap-4 p-4" data-testid={`foundation-company-metadata-${testKey}`}>
      <div className="grid gap-3 lg:grid-cols-[minmax(0,1fr)_minmax(18rem,24rem)] lg:items-start">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2">
            <h4 className="text-sm font-semibold text-[var(--foundation-color-text)]">{definition.displayName}</h4>
            <StatusBadge label={sourceLabel(resolved.source)} severity={sourceSeverity(resolved.source)} />
          </div>
          {definition.description ? (
            <p className="mt-1 text-sm text-[var(--foundation-color-text-subtle)]">{definition.description}</p>
          ) : null}
          <dl className="mt-3 grid gap-2 text-xs text-[var(--foundation-color-text-subtle)] sm:grid-cols-2">
            <div>
              <dt className="font-medium uppercase">Effective value</dt>
              <dd className="mt-1 break-words text-sm font-medium text-[var(--foundation-color-text)]">
                {formatMetadataValue(resolved.effectiveValueJson, definition.valueType)}
              </dd>
            </div>
            <div>
              <dt className="font-medium uppercase">Updated</dt>
              <dd className="mt-1 text-sm font-medium text-[var(--foundation-color-text)]">
                {formatAdminDateTime(resolved.updatedAtUtc, dateTime)}
              </dd>
            </div>
            <div className="sm:col-span-2">
              <dt className="font-medium uppercase">Key</dt>
              <dd className="mt-1 break-all text-sm font-medium text-[var(--foundation-color-text)]">{definition.key}</dd>
            </div>
          </dl>
        </div>

        <div className="grid gap-3">
          {canEditDefinition ? (
            <MetadataValueEditor
              definition={definition}
              testKey={testKey}
              value={currentValue}
              disabled={isPending || !canSave}
              onChange={onDraftValueChange}
            />
          ) : (
            <ReadOnlyMetadataValue definition={definition} resolved={resolved} />
          )}

          {disabledReason ? (
            <p className="text-xs text-[var(--foundation-color-text-subtle)]">{disabledReason}</p>
          ) : null}

          {canEditDefinition ? (
            <div className="flex flex-wrap gap-2">
              <Button
                type="button"
                size="sm"
                icon={<Save className="size-4" aria-hidden="true" />}
                isLoading={isSaving}
                disabled={!canSave || isPending}
                data-testid={`foundation-company-metadata-save-${testKey}`}
                onClick={() => void onSave(definition, resolved)}
              >
                Save
              </Button>
              <Button
                type="button"
                variant="secondary"
                size="sm"
                icon={<RotateCcw className="size-4" aria-hidden="true" />}
                isLoading={isClearing}
                disabled={!canClear || isPending}
                data-testid={`foundation-company-metadata-clear-${testKey}`}
                onClick={() => void onClear(definition, resolved)}
              >
                Clear
              </Button>
            </div>
          ) : null}

          {message ? (
            <p
              role={message.severity === "error" ? "alert" : "status"}
              className={cn(
                "text-sm",
                message.severity === "success"
                  ? "text-[var(--foundation-color-success-text)]"
                  : "text-[var(--foundation-color-error-text)]"
              )}
            >
              {message.text}
            </p>
          ) : null}
        </div>
      </div>
    </article>
  );
}

function MetadataValueEditor({
  definition,
  testKey,
  value,
  disabled,
  onChange
}: {
  definition: FoundationCompanyMetadataDefinitionDto;
  testKey: string;
  value: string;
  disabled: boolean;
  onChange: (value: string) => void;
}) {
  if (definition.valueType === "Boolean") {
    return (
      <SelectInput
        label="Value"
        id={`foundation-company-metadata-value-${testKey}`}
        value={value || "false"}
        options={[
          { value: "true", label: "Enabled" },
          { value: "false", label: "Disabled" }
        ]}
        disabled={disabled}
        data-testid={`foundation-company-metadata-value-${testKey}`}
        onChange={(event) => onChange(event.target.value)}
      />
    );
  }

  if (definition.valueType === "Enum") {
    return (
      <SelectInput
        label="Value"
        id={`foundation-company-metadata-value-${testKey}`}
        value={value}
        options={definition.allowedValues.map((allowedValue) => ({
          value: allowedValue,
          label: formatEnumLabel(allowedValue)
        }))}
        disabled={disabled}
        data-testid={`foundation-company-metadata-value-${testKey}`}
        onChange={(event) => onChange(event.target.value)}
      />
    );
  }

  return (
    <TextInput
      label="Value"
      id={`foundation-company-metadata-value-${testKey}`}
      value={value}
      disabled={disabled}
      inputMode={definition.valueType === "Decimal" ? "decimal" : definition.valueType === "Integer" ? "numeric" : undefined}
      data-testid={`foundation-company-metadata-value-${testKey}`}
      hint={metadataHint(definition)}
      onChange={(event) => onChange(event.target.value)}
    />
  );
}

function ReadOnlyMetadataValue({
  definition,
  resolved
}: {
  definition: FoundationCompanyMetadataDefinitionDto;
  resolved: FoundationResolvedCompanyMetadataDto;
}) {
  if (definition.valueType === "Json") {
    return (
      <pre className="max-h-40 overflow-auto rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-xs text-[var(--foundation-color-text)]">
        {resolved.effectiveValueJson ?? "Unavailable"}
      </pre>
    );
  }

  const reason = definition.isSensitive
    ? "Sensitive metadata is not editable in this view."
    : "This metadata definition is read-only.";

  return <p className="text-sm text-[var(--foundation-color-text-subtle)]">{reason}</p>;
}

function toResolvedMap(values: FoundationResolvedCompanyMetadataDto[]) {
  return values.reduce<Record<string, FoundationResolvedCompanyMetadataDto>>((map, value) => {
    map[value.definition.key] = value;
    return map;
  }, {});
}

function createUnavailableValue(
  companyId: string,
  definition: FoundationCompanyMetadataDefinitionDto
): FoundationResolvedCompanyMetadataDto {
  return {
    definition,
    companyId,
    effectiveValueJson: null,
    source: "Unavailable",
    hasExplicitValue: false,
    explicitValueJson: null,
    explicitValueId: null,
    updatedByUserId: null,
    createdAtUtc: null,
    updatedAtUtc: null,
    concurrencyStamp: null,
    isAvailable: false
  };
}

function groupMetadataItems(
  items: Array<{
    definition: FoundationCompanyMetadataDefinitionDto;
    resolved: FoundationResolvedCompanyMetadataDto;
  }>
) {
  const groups = new Map<string, typeof items>();

  for (const item of items) {
    const category = item.definition.category?.trim() || item.definition.namespace?.trim() || "General";
    groups.set(category, [...(groups.get(category) ?? []), item]);
  }

  return [...groups.entries()].map(([category, groupedItems]) => ({ category, items: groupedItems }));
}

function compareMetadataDefinitions(
  left: FoundationCompanyMetadataDefinitionDto,
  right: FoundationCompanyMetadataDefinitionDto
) {
  return (
    left.sortOrder - right.sortOrder ||
    (left.category ?? "").localeCompare(right.category ?? "") ||
    left.displayName.localeCompare(right.displayName) ||
    left.key.localeCompare(right.key)
  );
}

function getEditableValue(valueJson: string | null | undefined, valueType: FoundationCompanyMetadataValueType) {
  if (valueJson === null || valueJson === undefined || valueJson === "") {
    return valueType === "Boolean" ? "false" : "";
  }

  if (valueType === "Decimal" || valueType === "Integer") {
    return valueJson;
  }

  try {
    const parsed = JSON.parse(valueJson) as unknown;
    if (valueType === "Boolean") {
      return parsed === true ? "true" : "false";
    }

    if (typeof parsed === "string") {
      return parsed;
    }

    if (typeof parsed === "number" || typeof parsed === "boolean") {
      return String(parsed);
    }

    return JSON.stringify(parsed, null, 2);
  } catch {
    return valueJson;
  }
}

function serializeMetadataValue(value: string, valueType: FoundationCompanyMetadataValueType) {
  if (valueType === "Boolean") {
    return JSON.stringify(value === "true");
  }

  if (valueType === "Decimal" || valueType === "Integer") {
    return value.trim();
  }

  if (valueType === "Json") {
    return value;
  }

  return JSON.stringify(value);
}

function formatMetadataValue(valueJson: string | null | undefined, valueType: FoundationCompanyMetadataValueType) {
  if (valueJson === null || valueJson === undefined || valueJson === "") {
    return "Unavailable";
  }

  const value = getEditableValue(valueJson, valueType);
  if (!value) {
    return "Unavailable";
  }

  if (valueType === "Boolean") {
    return value === "true" ? "Enabled" : "Disabled";
  }

  return valueType === "Enum" ? formatEnumLabel(value) : value;
}

function formatEnumLabel(value: string) {
  if (!value) {
    return "-";
  }

  return value
    .replace(/([a-z0-9])([A-Z])/g, "$1 $2")
    .replace(/[_-]+/g, " ")
    .replace(/\b\w/g, (letter) => letter.toUpperCase());
}

function metadataHint(definition: FoundationCompanyMetadataDefinitionDto) {
  if (definition.valueType === "Decimal") {
    const bounds = [
      definition.minimumDecimal !== null && definition.minimumDecimal !== undefined
        ? `min ${definition.minimumDecimal}`
        : null,
      definition.maximumDecimal !== null && definition.maximumDecimal !== undefined
        ? `max ${definition.maximumDecimal}`
        : null,
      definition.decimalScale !== null && definition.decimalScale !== undefined
        ? `${definition.decimalScale} decimal places`
        : null
    ].filter(Boolean);
    return bounds.length ? bounds.join(", ") : "Decimal value";
  }

  if (definition.valueType === "Integer") {
    const bounds = [
      definition.minimumInteger !== null && definition.minimumInteger !== undefined
        ? `min ${definition.minimumInteger}`
        : null,
      definition.maximumInteger !== null && definition.maximumInteger !== undefined
        ? `max ${definition.maximumInteger}`
        : null
    ].filter(Boolean);
    return bounds.length ? `Whole number, ${bounds.join(", ")}` : "Whole number";
  }

  return undefined;
}

function sourceLabel(source: FoundationCompanyMetadataValueSource) {
  switch (source) {
    case "ExplicitCompanyValue":
      return "Explicit value";
    case "DefinitionDefault":
      return "Definition default";
    case "Unavailable":
    default:
      return "Unavailable";
  }
}

function sourceSeverity(source: FoundationCompanyMetadataValueSource) {
  switch (source) {
    case "ExplicitCompanyValue":
      return "success";
    case "DefinitionDefault":
      return "info";
    case "Unavailable":
    default:
      return "warning";
  }
}

function getDisabledReason(
  company: FoundationCompanyMetadataTarget,
  definition: FoundationCompanyMetadataDefinitionDto,
  canManage: boolean,
  canEditCompany: boolean
) {
  if (!canEditCompany) {
    return company.isDeleted
      ? "Deleted companies cannot be edited."
      : "Inactive companies cannot be edited.";
  }

  if (definition.isSensitive) {
    return "Sensitive metadata is not editable in this view.";
  }

  if (!definition.isEditableInAdmin) {
    return "This metadata definition is read-only.";
  }

  if (definition.valueType === "Json") {
    return "JSON metadata is read-only in v0.";
  }

  if (!canManage) {
    return "Requires foundation.companies.manage.";
  }

  return null;
}

function removeKey<TValue>(items: Record<string, TValue>, key: string) {
  const next = { ...items };
  delete next[key];
  return next;
}

function toTestKey(key: string) {
  return key.replace(/[^a-zA-Z0-9_-]+/g, "-").replace(/^-|-$/g, "");
}

function getCompanyManageRequirement(required?: PermissionRequirement | null) {
  return required ?? defaultCompanyManageRequirement;
}

function toCompanyFormValues(company?: FoundationAdminCompanyItem | null): CompanyFormValues {
  return {
    name: company?.name ?? "",
    displayName: company?.displayName ?? "",
    externalCode: company?.externalCode ?? "",
    isActive: company?.isActive ?? true
  };
}

function validateCompanyForm(values: CompanyFormValues): CompanyFormErrors {
  const errors: CompanyFormErrors = {};

  if (!values.name.trim()) {
    errors.name = "Company name is required.";
  } else if (values.name.trim().length > 256) {
    errors.name = "Company name must be 256 characters or fewer.";
  }

  if (values.displayName.trim().length > 256) {
    errors.displayName = "Display name must be 256 characters or fewer.";
  }

  if (values.externalCode.trim().length > 128) {
    errors.externalCode = "External code must be 128 characters or fewer.";
  }

  return errors;
}

function emptyToNull(value: string) {
  const trimmed = value.trim();
  return trimmed.length ? trimmed : null;
}

function findCompanyTreeNode(
  nodes: FoundationAdminCompanyTreeNodeItem[],
  companyId: string | null | undefined
): FoundationAdminCompanyTreeNodeItem | null {
  if (!companyId) {
    return null;
  }

  for (const node of nodes) {
    if (node.id === companyId) {
      return node;
    }

    const childMatch = findCompanyTreeNode(node.children ?? [], companyId);
    if (childMatch) {
      return childMatch;
    }
  }

  return null;
}

function formatOptionalCount(value: number | null | undefined) {
  return value === null || value === undefined ? "-" : value.toLocaleString();
}

function formatCompanyLabel(company: FoundationAdminCompanyItem) {
  return company.displayName || company.name || company.externalCode || company.id;
}

function getCompanyActionTrace(company: FoundationAdminCompanyItem, mutations?: FoundationAdminCompanyMutationConfig) {
  const isDeleted = company.isDeleted === true;
  const hasSoftDeleteMutation = Boolean(mutations?.softDelete);
  const hasRestoreMutation = Boolean(mutations?.restore);

  return {
    hasSoftDeleteMutation,
    isDeleted,
    canSeeSoftDelete: hasSoftDeleteMutation && !isDeleted,
    canSeeRestore: hasRestoreMutation && isDeleted
  };
}

function companyMutationActionLabel(mode: CompanyMutationMode) {
  switch (mode) {
    case "create":
      return "create Foundation companies";
    case "update":
      return "update Foundation companies";
    case "softDelete":
      return "soft-delete Foundation companies";
    case "restore":
      return "restore Foundation companies";
  }
}

function toCompanyMutationError(error: unknown, mode: CompanyMutationMode): CompanyMutationErrorState {
  const actionLabel = companyMutationActionLabel(mode);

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
        message: controlledMessage || "This company is no longer available. Refresh companies and try again.",
        fieldErrors,
        isConflict: false
      };
    }

    if (error.status === 409) {
      return {
        message: controlledMessage || "This company changed since you opened it. Refresh and try again.",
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

function mapProblemFieldErrors(errors: Record<string, string[]> | undefined): CompanyFormErrors {
  if (!errors) {
    return {};
  }

  return Object.entries(errors).reduce<CompanyFormErrors>((mapped, [field, messages]) => {
    const key = field.charAt(0).toLowerCase() + field.slice(1);
    if (key === "name" || key === "displayName" || key === "externalCode" || key === "isActive") {
      mapped[key] = messages.join(", ");
    } else {
      mapped.form = [mapped.form, `${field}: ${messages.join(", ")}`].filter(Boolean).join("; ");
    }

    return mapped;
  }, {});
}
