import { useEffect, useRef, type FormEvent } from "react";
import { KeyRound, LoaderCircle, MinusCircle, PlusCircle, ShieldAlert } from "lucide-react";
import type {
  FoundationAdminRoleFormField,
  FoundationAdminRoleFormWorkflowProps,
  FoundationAdminRoleLifecycleWorkflowProps,
  FoundationAdminRolePermissionChangeItem,
  FoundationAdminRolePermissionNode,
  FoundationAdminRolePermissionWorkflowProps
} from "@corvendor/foundation-ui";
import { MetronicAlertMessage } from "../ui/Alert";
import { MetronicBadge } from "../ui/Badge";
import { MetronicButton } from "../ui/Button";
import { MetronicCheckboxField } from "../ui/Checkbox";
import {
  MetronicConfirmationModal,
  MetronicCriticalConfirmationModal,
  MetronicDirtyCloseConfirmation
} from "../ui/Confirmation";
import { MetronicInputField } from "../ui/Input";
import { MetronicExplorer } from "../ui/Explorer";
import {
  MetronicModal,
  MetronicModalBody,
  MetronicModalContent,
  MetronicModalDescription,
  MetronicModalFooter,
  MetronicModalHeader,
  MetronicModalTitle,
  useMetronicModalCloseGuard
} from "../ui/Modal";
import { MetronicStateNotice } from "../ui/StateNotice";
import { MetronicTree, type MetronicTreeNode } from "../ui/Tree";

export type MetronicRoleFormWorkflowProps = FoundationAdminRoleFormWorkflowProps;
export type MetronicRoleLifecycleWorkflowProps = FoundationAdminRoleLifecycleWorkflowProps;
export type MetronicRolePermissionWorkflowProps = FoundationAdminRolePermissionWorkflowProps;

export function MetronicRoleFormWorkflow(props: MetronicRoleFormWorkflowProps) {
  const {
    mode,
    open,
    title,
    description,
    values,
    fieldErrors,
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
    onSubmit,
    onRequestClose,
    onRefresh
  } = props;
  const formRef = useRef<HTMLFormElement | null>(null);
  const closeGuard = useMetronicModalCloseGuard({
    disabled: isSubmitting,
    isDirty,
    onOpenChange: (nextOpen) => {
      if (!nextOpen) {
        onRequestClose();
      }
    },
    open
  });
  const hasValidationErrors = Object.values(fieldErrors).some(Boolean);

  useEffect(() => {
    if (!focusTarget || focusRequestId === 0) {
      return;
    }

    const frame = window.requestAnimationFrame(() => {
      const target = findRoleFormFocusTarget(formRef.current, focusTarget);
      target?.scrollIntoView({ block: "center" });
      target?.focus({ preventScroll: true });
    });

    return () => window.cancelAnimationFrame(frame);
  }, [focusRequestId, focusTarget]);

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!isSubmitting) {
      onSubmit();
    }
  };

  return (
    <>
      <MetronicModal open={open} onOpenChange={closeGuard.onOpenChange}>
        <MetronicModalContent closeLabel={`Close ${title}`} size="lg" submitting={isSubmitting}>
          <form
            className="flex max-h-[calc(100svh-1rem)] min-h-0 flex-1 flex-col overflow-hidden sm:max-h-[min(88vh,54rem)]"
            data-testid="foundation-metronic-role-form-workflow"
            data-workflow-mode={mode}
            noValidate
            onSubmit={submit}
            ref={formRef}
          >
            <MetronicModalHeader>
              <MetronicModalTitle>{title}</MetronicModalTitle>
              <MetronicModalDescription>{description}</MetronicModalDescription>
            </MetronicModalHeader>

            <MetronicModalBody aria-label={`${title} workflow content`} className="space-y-5">
              <div className="scroll-mt-4 focus:outline-none" data-role-form-summary tabIndex={-1}>
                {mutationError ? (
                  <MetronicAlertMessage
                    title={mutationError.isConflict ? "Refresh required" : mode === "create" ? "Create failed" : "Update failed"}
                    message={mutationError.message}
                    variant={mutationError.isConflict ? "warning" : "destructive"}
                  />
                ) : hasValidationErrors ? (
                  <MetronicAlertMessage
                    title="Check the highlighted fields"
                    message="Correct the visible validation messages and try again."
                    variant="destructive"
                  />
                ) : null}
              </div>

              <div className="grid gap-4 md:grid-cols-2">
                <MetronicInputField
                  autoComplete="off"
                  disabled={isSubmitting || isNameLocked}
                  error={fieldErrors.name}
                  helperText={nameHint}
                  label="Name"
                  name="name"
                  onChange={(event) => onNameChange(event.target.value)}
                  required
                  value={values.name}
                />
                <MetronicInputField
                  autoComplete="off"
                  disabled={isSubmitting}
                  error={fieldErrors.description}
                  label="Description"
                  name="description"
                  onChange={(event) => onDescriptionChange(event.target.value)}
                  value={values.description}
                />
              </div>

              <div className="rounded-md border border-border bg-muted/35 p-3" data-role-field="isActive" tabIndex={-1}>
                <MetronicCheckboxField
                  checked={values.isActive}
                  description={activeHint ?? "Active roles are available for assignment and access evaluation."}
                  disabled={isSubmitting || isActiveLocked}
                  error={fieldErrors.isActive}
                  id="foundation-role-active"
                  label="Active"
                  onCheckedChange={(checked) => onActiveChange(checked === true)}
                />
              </div>

              {restrictionNotice ? (
                <MetronicAlertMessage title="Role restrictions" message={restrictionNotice} variant="info" />
              ) : null}

              {mutationError?.isConflict && onRefresh ? (
                <div>
                  <MetronicButton disabled={isSubmitting} onClick={onRefresh} size="sm" type="button" variant="outline">
                    Refresh roles
                  </MetronicButton>
                </div>
              ) : null}
            </MetronicModalBody>

            <MetronicModalFooter>
              <MetronicButton disabled={isSubmitting} onClick={closeGuard.requestClose} type="button" variant="outline">
                Cancel
              </MetronicButton>
              <MetronicButton disabled={isSubmitting} type="submit">
                {isSubmitting ? <LoaderCircle aria-hidden="true" className="animate-spin" /> : null}
                {mode === "create" ? "Create role" : "Save role"}
              </MetronicButton>
            </MetronicModalFooter>
          </form>
        </MetronicModalContent>
      </MetronicModal>
      <MetronicDirtyCloseConfirmation
        isSubmitting={isSubmitting}
        onContinueEditing={closeGuard.continueEditing}
        onDiscard={closeGuard.discardChanges}
        onOpenChange={closeGuard.setConfirmationOpen}
        open={closeGuard.confirmationOpen}
      />
    </>
  );
}

export function MetronicRoleLifecycleWorkflow(props: MetronicRoleLifecycleWorkflowProps) {
  const {
    mode,
    open,
    title,
    description,
    roleLabel,
    consequence,
    confirmationPhrase,
    confirmationValue,
    confirmationError,
    mutationError,
    isSubmitting,
    canSubmit,
    onConfirmationValueChange,
    onConfirm,
    onRequestClose
  } = props;
  const Confirmation = mode === "softDelete" ? MetronicCriticalConfirmationModal : MetronicConfirmationModal;

  return (
    <Confirmation
      cancelLabel="Cancel"
      className="foundation-metronic-role-lifecycle-workflow"
      confirmLabel={mode === "softDelete" ? "Soft-delete role" : "Restore role"}
      confirmationInputLabel="Confirmation"
      confirmationValue={confirmationValue}
      consequence={consequence}
      description={description}
      disabled={!canSubmit}
      isSubmitting={isSubmitting}
      onConfirm={onConfirm}
      onConfirmationValueChange={onConfirmationValueChange}
      onOpenChange={(nextOpen) => {
        if (!nextOpen) {
          onRequestClose();
        }
      }}
      open={open}
      requiredConfirmationText={confirmationPhrase}
      title={title}
    >
      <div className="rounded-md border border-border bg-muted/40 p-3" data-testid="foundation-metronic-role-lifecycle-workflow">
        <p className="text-sm font-semibold text-foreground">{roleLabel}</p>
        <p className="mt-1 text-xs text-muted-foreground">Type {confirmationPhrase} exactly to confirm.</p>
      </div>
      {confirmationError ? (
        <MetronicAlertMessage title="Confirmation required" message={confirmationError} variant="destructive" />
      ) : null}
      {mutationError ? (
        <MetronicAlertMessage
          title={mutationError.isConflict ? "Refresh required" : `${title} failed`}
          message={mutationError.message}
          variant={mutationError.isConflict ? "warning" : "destructive"}
        />
      ) : null}
    </Confirmation>
  );
}

export function MetronicRolePermissionWorkflow(props: MetronicRolePermissionWorkflowProps) {
  const selectedSet = new Set(props.selectedPermissionNames.map((name) => name.toLocaleLowerCase()));
  const treeItems = props.treeItems.map((node) => toMetronicPermissionTreeNode(node, selectedSet, props.isSubmitting));
  const explorerState = props.isLoading
    ? "loading" as const
    : props.loadError?.isForbidden
      ? "forbidden" as const
      : props.loadError
        ? "error" as const
        : props.permissionCount || props.currentPermissionNames.length
          ? "ready" as const
          : "empty" as const;

  return (
    <>
      <MetronicModal open={props.open} onOpenChange={(open) => !open && props.onRequestClose()}>
        <MetronicModalContent
          aria-describedby="foundation-role-permission-workflow-description"
          className="h-[min(48rem,calc(100svh-1rem))]"
          close={!props.isSubmitting}
          disableDismiss={props.isSubmitting}
          size="full"
          submitting={props.isSubmitting}
        >
          <MetronicModalHeader>
            <MetronicModalTitle>Manage permissions</MetronicModalTitle>
            <MetronicModalDescription id="foundation-role-permission-workflow-description">
              Replace the complete permission set for {props.roleLabel}. Backend validation remains authoritative.
            </MetronicModalDescription>
          </MetronicModalHeader>

          <MetronicModalBody className="grid gap-4">
            <div className="grid gap-3 rounded-lg border border-border bg-muted/40 p-4 text-sm sm:grid-cols-[minmax(0,1fr)_auto] sm:items-center">
              <div className="min-w-0">
                <p className="font-semibold text-foreground">{props.roleLabel}</p>
                <p className="mt-1 text-muted-foreground">Saving replaces this role's complete permission set for every assigned user.</p>
              </div>
              <div className="flex flex-wrap gap-2" aria-label="Permission change totals">
                <MetronicBadge appearance="light" variant="info">{props.selectedCount} selected</MetronicBadge>
                <MetronicBadge appearance="light" variant={props.addedCount ? "success" : "secondary"}>{props.addedCount} added</MetronicBadge>
                <MetronicBadge appearance="light" variant={props.removedCount ? "warning" : "secondary"}>{props.removedCount} removed</MetronicBadge>
              </div>
            </div>

            {props.loadError ? (
              <div className="grid gap-2" role="alert">
                <MetronicAlertMessage
                  title={props.loadError.isConflict ? "Refresh required" : "Permissions could not be loaded"}
                  message={`${props.loadError.message} Saving is disabled until the permission catalogue loads.`}
                  variant={props.loadError.isConflict ? "warning" : "destructive"}
                />
                <div><MetronicButton disabled={props.isSubmitting} onClick={props.onRetryLoad} size="sm" type="button" variant="outline">Retry permission catalogue</MetronicButton></div>
              </div>
            ) : null}
            {props.mutationError ? (
              <MetronicAlertMessage title={props.mutationError.isConflict ? "Refresh required" : "Permission update failed"} message={props.mutationError.message} variant={props.mutationError.isConflict ? "warning" : "destructive"} />
            ) : null}
            {props.adminGuardError ? <MetronicAlertMessage title="Admin guardrail" message={props.adminGuardError} variant="warning" /> : null}

            <MetronicExplorer
              className="min-h-0 flex-1"
              data-testid="foundation-role-permission-explorer"
              layout="equal"
              maxHeight="min(34rem, calc(100svh - 15rem))"
              leftPane={{
                contentClassName: "p-3",
                description: "Search reveals matching paths without changing your expansion or checked state.",
                state: explorerState,
                stateDescription: props.loadError?.message,
                stateTitle: props.loadError ? (props.loadError.isForbidden ? "Permission catalogue access required" : "Permission catalogue unavailable") : undefined,
                title: "Permission tree",
                toolbar: <MetronicBadge appearance="light" variant="secondary">{props.permissionCount} permissions</MetronicBadge>,
                children: (
                  <MetronicTree
                    aria-label={`Permission tree for ${props.roleLabel}`}
                    checkboxMode="selectable-leaves"
                    checkboxPropagation="descendants"
                    checkedNodeIds={props.selectedPermissionNames}
                    compactOneLine
                    density="compact"
                    expandedNodeIds={props.expandedNodeIds}
                    items={treeItems}
                    maxHeight="26rem"
                    searchPlaceholder="Search permissions"
                    searchQuery={props.searchQuery}
                    selectionMode="navigation"
                    showExpansionControls
                    showSearch
                    onCheckedNodeIdsChange={props.onCheckedPermissionNamesChange}
                    onExpandedNodeIdsChange={props.onExpandedNodeIdsChange}
                    onSearchQueryChange={props.onSearchQueryChange}
                  />
                )
              }}
              rightPane={{
                description: "Review the complete replacement before saving.",
                state: props.isLoading ? "loading" : "ready",
                title: "Change summary",
                children: <MetronicPermissionChangeSummary {...props} />
              }}
            />
          </MetronicModalBody>

          <MetronicModalFooter>
            <MetronicButton disabled={props.isSubmitting} onClick={props.onRequestClose} type="button" variant="outline">Cancel</MetronicButton>
            <MetronicButton disabled={!props.canSave} onClick={props.onRequestSave} type="button">
              {props.isSubmitting ? <LoaderCircle aria-hidden="true" className="animate-spin" /> : null}
              {props.isSubmitting ? "Saving..." : "Save permissions"}
            </MetronicButton>
          </MetronicModalFooter>
        </MetronicModalContent>
      </MetronicModal>

      <MetronicCriticalConfirmationModal
        confirmationValue={props.confirmationValue}
        confirmLabel="Replace permissions"
        consequence={`Saving replaces the complete permission set for ${props.roleLabel}. This change adds ${props.addedCount} and removes ${props.removedCount}.`}
        description="Confirm the high-impact role permission replacement."
        disabled={!props.canSave}
        isSubmitting={props.isSubmitting}
        onConfirm={props.onConfirmSave}
        onConfirmationValueChange={props.onConfirmationValueChange}
        onOpenChange={props.onConfirmationOpenChange}
        open={props.confirmationOpen}
        requiredConfirmationText={props.confirmationPhrase}
        title="Replace role permissions?"
      >
        {props.isClearAll ? <MetronicAlertMessage title="Clearing all permissions" message="This role will grant no permissions after save." variant="warning" /> : null}
        {props.highImpactChanges.length ? (
          <div className="grid gap-2 text-sm"><p className="font-medium text-foreground">High-impact changes</p><ul className="grid gap-1 text-muted-foreground">{props.highImpactChanges.map((name) => <li className="break-all" key={name}>{name}</li>)}</ul></div>
        ) : null}
      </MetronicCriticalConfirmationModal>
    </>
  );
}

function MetronicPermissionChangeSummary(props: MetronicRolePermissionWorkflowProps) {
  return (
    <div className="grid gap-4" data-testid="foundation-role-permission-change-summary">
      <div className="grid gap-3 sm:grid-cols-3">
        <PermissionSummaryMetric label="Selected" value={props.selectedCount} />
        <PermissionSummaryMetric label="Added" value={props.addedCount} />
        <PermissionSummaryMetric label="Removed" value={props.removedCount} />
      </div>
      {props.highImpactChanges.length || props.isClearAll || props.requiresCriticalConfirmation ? (
        <MetronicAlertMessage title="Critical confirmation required" message="This permission replacement requires exact typed confirmation before it can be saved." variant="warning" />
      ) : null}
      {!props.addedCount && !props.removedCount ? (
        <MetronicStateNotice kind="empty" title="No permission changes">The selected permissions match the role's current grants.</MetronicStateNotice>
      ) : (
        <>
          <PermissionChangeList icon="added" items={props.addedItems} title="Added permissions" />
          <PermissionChangeList icon="removed" items={props.removedItems} title="Removed permissions" />
        </>
      )}
    </div>
  );
}

function PermissionSummaryMetric({ label, value }: { label: string; value: number }) {
  return <div className="rounded-lg border border-border bg-background p-3"><p className="text-xs font-medium uppercase text-muted-foreground">{label}</p><p className="mt-1 text-lg font-semibold text-foreground">{value}</p></div>;
}

function PermissionChangeList({ icon, items, title }: { icon: "added" | "removed"; items: FoundationAdminRolePermissionChangeItem[]; title: string }) {
  const Icon = icon === "added" ? PlusCircle : MinusCircle;
  return <section className="grid gap-2"><h4 className="text-xs font-medium uppercase text-muted-foreground">{title}</h4>{items.length ? <ul className="grid gap-2">{items.map((item) => <li className="flex min-w-0 items-start gap-2 rounded-md border border-border bg-background px-3 py-2 text-sm" key={item.key}><Icon aria-hidden="true" className={icon === "added" ? "mt-0.5 size-4 shrink-0 text-green-600" : "mt-0.5 size-4 shrink-0 text-amber-600"} /><span className="break-all text-foreground">{item.text}</span></li>)}</ul> : <p className="rounded-md border border-dashed border-border px-3 py-2 text-sm text-muted-foreground">No changes in this direction.</p>}</section>;
}

function toMetronicPermissionTreeNode(node: FoundationAdminRolePermissionNode, selectedSet: Set<string>, isSubmitting: boolean): MetronicTreeNode {
  const key = node.key ?? node.id;
  const isSelected = selectedSet.has(key.toLocaleLowerCase());
  const detail = node.kind === "permission" ? (
    <div className="grid gap-1"><span className="font-medium">{node.label}</span><span className="break-all">{key}</span>{node.description ? <span>{node.description}</span> : null}{node.unavailableReason ? <span>{node.unavailableReason}</span> : null}</div>
  ) : undefined;
  return {
    checkboxDisabled: isSubmitting || (node.kind === "permission" && !node.selectable && !isSelected),
    checkboxDisabledReason: node.unavailableReason,
    children: node.children?.map((child) => toMetronicPermissionTreeNode(child, selectedSet, isSubmitting)),
    count: node.count,
    description: node.description,
    detail,
    detailLabel: node.kind === "permission" ? `Permission details for ${node.label}` : undefined,
    icon: node.kind === "permission" ? (node.isHighImpact ? ShieldAlert : KeyRound) : undefined,
    id: key,
    label: node.label,
    selectable: node.kind === "permission",
    textValue: [node.label, key, node.description, node.unavailableReason].filter(Boolean).join(" ")
  };
}

function findRoleFormFocusTarget(form: HTMLFormElement | null, target: FoundationAdminRoleFormField) {
  if (!form) {
    return null;
  }

  if (target === "form") {
    return form.querySelector<HTMLElement>("[data-role-form-summary]");
  }

  if (target === "isActive") {
    return form.querySelector<HTMLElement>("#foundation-role-active, [data-role-field='isActive']");
  }

  return form.querySelector<HTMLElement>(`[name="${target}"]`);
}
