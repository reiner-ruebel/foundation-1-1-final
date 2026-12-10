import { useEffect, useMemo, useState } from "react";
import {
  ArrowRight,
  CheckCircle2,
  FileText,
  Info,
  LayoutGrid,
  LockKeyhole,
  MoreHorizontal,
  Pencil,
  RefreshCw,
  Save,
  ShieldCheck,
  SlidersHorizontal,
  Trash2,
  Table2,
  UserPlus,
  Users
} from "lucide-react";
import { MetronicAccordion, MetronicAccordionContent, MetronicAccordionItem, MetronicAccordionTrigger } from "../components/ui/Accordion";
import { MetronicEntityActionMenu, type MetronicEntityActionMenuItem } from "../components/ui/ActionMenu";
import { MetronicBadge } from "../components/ui/Badge";
import { MetronicButton } from "../components/ui/Button";
import {
  MetronicCard,
  MetronicCardContent,
  MetronicCardDescription,
  MetronicCardFooter,
  MetronicCardHeader,
  MetronicCardHeading,
  MetronicCardTitle,
  MetronicCardToolbar
} from "../components/ui/Card";
import { MetronicCheckboxField } from "../components/ui/Checkbox";
import {
  MetronicConfirmationModal,
  MetronicCriticalConfirmationModal,
  MetronicDirtyCloseConfirmation
} from "../components/ui/Confirmation";
import {
  createDefaultMetronicDataTableLayout,
  MetronicDataTable,
  type MetronicDataTableColumn,
  type MetronicDataTableRow,
  type MetronicDataTableState,
  normalizeMetronicDataTableSorts
} from "../components/ui/DataTable";
import { MetronicDisplayModeSelector } from "../components/ui/DisplayModeSelector";
import { MetronicEntityCard, MetronicEntityCardCollection } from "../components/ui/EntityCardCollection";
import { MetronicExplorer } from "../components/ui/Explorer";
import { MetronicFaq } from "../components/ui/Faq";
import { MetronicInputField, MetronicInputNumberField, MetronicMoneyInput, MetronicPercentInput } from "../components/ui/Input";
import {
  MetronicModal,
  MetronicModalBody,
  MetronicModalContent,
  MetronicModalDescription,
  MetronicModalFooter,
  MetronicModalHeader,
  MetronicModalTitle,
  useMetronicModalCloseGuard
} from "../components/ui/Modal";
import { MetronicPopover, MetronicPopoverContent, MetronicPopoverTrigger } from "../components/ui/Popover";
import { MetronicSelectField } from "../components/ui/Select";
import { MetronicStepper } from "../components/ui/Stepper";
import { MetronicStateNotice } from "../components/ui/StateNotice";
import { MetronicSwitchField } from "../components/ui/Switch";
import { MetronicTabs, MetronicTabsContent, MetronicTabsList, MetronicTabsTrigger } from "../components/ui/Tabs";
import { MetronicTooltip, MetronicTooltipContent, MetronicTooltipProvider, MetronicTooltipTrigger } from "../components/ui/Tooltip";
import { MetronicTree, type MetronicTreeNode } from "../components/ui/Tree";
import {
  MetronicWorkbenchEditableRow,
  MetronicWorkbenchFieldGroup,
  MetronicWorkbenchInputField,
  MetronicWorkbenchLegend,
  MetronicWorkbenchLegendItem,
  MetronicWorkbenchResultGroup,
  MetronicWorkbenchResultItem,
  MetronicWorkbenchTable,
  MetronicWorkbenchTableBody,
  MetronicWorkbenchTableCell,
  MetronicWorkbenchTableHead,
  MetronicWorkbenchTableHeader,
  MetronicWorkbenchTableRow,
  MetronicWorkbenchValueCell
} from "../components/ui/Workbench";
import { cn } from "../lib/cn";

export function FoundationMetronicDemoPage() {
  const [region, setRegion] = useState("central");
  const [includeArchived, setIncludeArchived] = useState(false);
  const [tab, setTab] = useState("summary");
  const [step, setStep] = useState("prepare");
  const [accordionValue, setAccordionValue] = useState("profile");
  const [automaticChecks, setAutomaticChecks] = useState(true);
  const [reference, setReference] = useState("REF-1024");
  const [budget, setBudget] = useState("1200000");
  const [ratio, setRatio] = useState("15");
  const [quantity, setQuantity] = useState("5");
  const [threshold, setThreshold] = useState("30");
  const [localTableState, setLocalTableState] = useState<MetronicDataTableState>(() => cloneTableState(defaultLocalTableState));
  const [remoteTableState, setRemoteTableState] = useState<MetronicDataTableState>(() => cloneTableState(defaultRemoteTableState));
  const [remotePage, setRemotePage] = useState({ rows: [] as DemoDataTableRow[], totalCount: 0 });
  const [isRemoteLoading, setIsRemoteLoading] = useState(true);
  const [collectionMode, setCollectionMode] = useState("cards");
  const localPage = useMemo(() => queryDemoRows(demoDataTableRows, localTableState), [localTableState]);

  useEffect(() => {
    setIsRemoteLoading(true);
    const handle = window.setTimeout(() => {
      setRemotePage(queryDemoRows(demoDataTableRows, remoteTableState));
      setIsRemoteLoading(false);
    }, 450);

    return () => window.clearTimeout(handle);
  }, [remoteTableState]);

  return (
    <div className="grid gap-5 xl:grid-cols-[1.35fr_0.95fr]">
      <MetronicCard>
        <MetronicCardHeader>
          <MetronicCardHeading>
            <MetronicCardTitle>Foundation Metronic shell smoke</MetronicCardTitle>
            <MetronicCardDescription>
              Generic Foundation contracts rendered through Metronic-inspired primitives.
            </MetronicCardDescription>
          </MetronicCardHeading>
          <MetronicCardToolbar>
            <MetronicButton type="button" variant="outline">
              <RefreshCw aria-hidden="true" />
              Refresh
            </MetronicButton>
          </MetronicCardToolbar>
        </MetronicCardHeader>
        <MetronicCardContent className="space-y-5">
          <div className="grid gap-4 md:grid-cols-3">
            <Metric label="Navigation sections" value="2" />
            <Metric label="Auth mode" value="Stub" />
            <Metric label="Route area" value="Outlet" />
          </div>
          <p className="max-w-3xl text-sm leading-6 text-muted-foreground">
            This is a Foundation-level smoke page. It proves the adapter can host a sidebar, header, route outlet,
            page header, card, action button, and status states without app-specific workflow logic.
          </p>
          <InteractionPatternShowcase />
          <WorkbenchPatternShowcase />
          <div className="rounded-lg border border-border bg-muted/30 p-4" data-demo-section="collection-display-mode">
            <div className="mb-4 flex flex-wrap items-start justify-between gap-3">
              <div className="min-w-0">
                <h3 className="text-base font-semibold text-foreground">Collection display modes</h3>
                <p className="mt-1 text-sm leading-6 text-muted-foreground">
                  Domain-neutral selector and card collection for compact catalogues.
                </p>
              </div>
              <MetronicDisplayModeSelector
                aria-label="Choose collection display mode"
                onValueChange={setCollectionMode}
                options={[
                  { value: "cards", label: "Cards", icon: <LayoutGrid aria-hidden="true" /> },
                  { value: "table", label: "Table", icon: <Table2 aria-hidden="true" /> }
                ]}
                value={collectionMode}
              />
            </div>
            {collectionMode === "cards" ? (
              <MetronicEntityCardCollection
                aria-label="Demo entity cards"
                getItemKey={(item) => item.id}
                items={demoCollectionItems}
                renderItem={(item) => (
                  <MetronicEntityCard
                    marker={
                      <span className="flex size-10 items-center justify-center rounded-lg bg-primary/10 text-primary">
                        <ShieldCheck aria-hidden="true" className="size-5" />
                      </span>
                    }
                    meta={
                      <>
                        <MetronicBadge appearance="light" size="sm" variant={item.system ? "info" : "secondary"}>
                          {item.system ? "System" : "Custom"}
                        </MetronicBadge>
                        <MetronicBadge appearance="light" size="sm" variant={item.status === "Active" ? "success" : "warning"}>
                          {item.status}
                        </MetronicBadge>
                      </>
                    }
                    title={item.name}
                  >
                    <p className="line-clamp-2 text-sm leading-5 text-muted-foreground">{item.description}</p>
                    <dl className="mt-4 grid grid-cols-2 gap-3 text-sm">
                      <div>
                        <dt className="text-xs font-medium text-muted-foreground">Members</dt>
                        <dd className="mt-1 font-semibold text-foreground">{item.members}</dd>
                      </div>
                      <div>
                        <dt className="text-xs font-medium text-muted-foreground">Grants</dt>
                        <dd className="mt-1 font-semibold text-foreground">{item.grants}</dd>
                      </div>
                    </dl>
                  </MetronicEntityCard>
                )}
              />
            ) : (
              <MetronicDataTable
                aria-label="Demo entity table"
                columns={demoDataTableColumns.slice(0, 4)}
                frame="bare"
                page={{ rows: demoDataTableRows.slice(0, 3), totalCount: 3 }}
                showPageSize={false}
                showSearch={false}
                state={{ pageIndex: 0, pageSize: 3 }}
                tableClassName="min-w-[680px]"
              />
            )}
          </div>
          <TreePatternShowcase />
          <ExplorerPatternShowcase />
          <div className="grid gap-5 lg:grid-cols-2">
            <div className="space-y-4 rounded-lg border border-border bg-muted/30 p-4">
              <MetronicInputField
                helperText="Generic text field wrapper with label and helper text."
                label="Reference"
                onChange={(event) => setReference(event.target.value)}
                placeholder="Enter a reference"
                value={reference}
              />
              <MetronicInputField
                error="Use a valid short code."
                label="Invalid short code"
                placeholder="ABC"
                prefix="#"
                required
                defaultValue="A"
              />
              <MetronicSelectField
                items={[
                  { value: "north", label: "North region" },
                  { value: "central", label: "Central region" },
                  { value: "south", label: "South region" },
                  { value: "reserved", label: "Reserved option", disabled: true }
                ]}
                label="Select wrapper"
                onValueChange={setRegion}
                placeholder="Choose a region"
                value={region}
              />
              <MetronicInputField defaultValue="Locked" disabled label="Disabled field" placeholder="Not editable" />
            </div>
            <div className="space-y-4 rounded-lg border border-border bg-muted/30 p-4">
              <MetronicMoneyInput
                allowDecimals
                decimalScale={2}
                helperText="Stores a raw numeric string while displaying grouped thousands. Arrow keys step by 10,000."
                label="Currency amount"
                onValueChange={setBudget}
                stepAmount={10000}
                stepOnArrowKeys
                value={budget}
              />
              <MetronicPercentInput
                helperText="Text-format percent wrapper for formatted values."
                label="Allocation"
                onValueChange={setRatio}
                value={ratio}
              />
              <MetronicInputNumberField
                helperText="Native number behavior with min, max, step, and optional buttons."
                label="Quantity"
                max={10}
                min={0}
                onValueChange={setQuantity}
                showStepButtons
                step={1}
                value={quantity}
              />
              <MetronicInputField label="Text with suffix" placeholder="demo" suffix=".json" />
              <MetronicCheckboxField
                checked={includeArchived}
                description="Generic controlled checkbox with Foundation-owned styling."
                label="Include archived records"
                onCheckedChange={(value) => setIncludeArchived(value === true)}
              />
            </div>
            <div className="space-y-4 rounded-lg border border-border bg-muted/30 p-4">
              <MetronicInputField
                helperText="Top label remains the default Foundation.Metronic mode."
                label="Top label"
                placeholder="Default"
              />
              <MetronicInputField
                helperText="Left labels are available for denser comparison rows."
                label="Left label"
                labelMode="left"
                placeholder="Compact row"
              />
              <MetronicInputNumberField
                error="Reserved error row keeps neighboring compact controls stable."
                errorLayout="reserved"
                label="Hidden number label"
                labelMode="hidden"
                max={100}
                min={0}
                onValueChange={setThreshold}
                step={5}
                suffix="%"
                value={threshold}
              />
              <MetronicInputField
                helperText="Embedded labels are supported for constrained surfaces."
                label="Embedded label"
                labelMode="embedded"
                placeholder="Embedded"
              />
            </div>
            <div className="space-y-4 rounded-lg border border-border bg-muted/30 p-4">
              <MetronicTabs onValueChange={setTab} value={tab}>
                <MetronicTabsList size="sm" variant="line">
                  <MetronicTabsTrigger value="summary">Summary</MetronicTabsTrigger>
                  <MetronicTabsTrigger value="details">Details</MetronicTabsTrigger>
                  <MetronicTabsTrigger disabled value="locked">
                    Locked
                  </MetronicTabsTrigger>
                </MetronicTabsList>
                <MetronicTabsContent value="summary">
                  <p className="text-sm text-muted-foreground">Generic tab content rendered through Radix keyboard behavior.</p>
                </MetronicTabsContent>
                <MetronicTabsContent value="details">
                  <p className="text-sm text-muted-foreground">Tabs support controlled state, disabled triggers, and variants.</p>
                </MetronicTabsContent>
              </MetronicTabs>
            </div>
            <div className="space-y-4 rounded-lg border border-border bg-muted/30 p-4">
              <MetronicSwitchField
                checked={automaticChecks}
                description="Generic controlled switch with Foundation-owned label and helper text."
                label="Enable automatic checks"
                onCheckedChange={setAutomaticChecks}
              />
              <MetronicSwitchField
                checked
                disabled
                description="Disabled switch state uses the same Radix primitive behavior."
                label="Locked workflow option"
              />
              <MetronicSwitchField
                error="Choose a valid update mode."
                label="Invalid switch"
              />
            </div>
            <div className="space-y-4 rounded-lg border border-border bg-muted/30 p-4">
              <MetronicAccordion
                collapsible
                onValueChange={setAccordionValue}
                type="single"
                value={accordionValue}
                variant="outline"
              >
                <MetronicAccordionItem value="profile">
                  <MetronicAccordionTrigger>Profile settings</MetronicAccordionTrigger>
                  <MetronicAccordionContent>
                    Accordion content keeps keyboard behavior and open state in the Radix primitive.
                  </MetronicAccordionContent>
                </MetronicAccordionItem>
                <MetronicAccordionItem value="checks">
                  <MetronicAccordionTrigger>Review checks</MetronicAccordionTrigger>
                  <MetronicAccordionContent>
                    Generic details can move from native disclosure controls to Foundation.Metronic.
                  </MetronicAccordionContent>
                </MetronicAccordionItem>
              </MetronicAccordion>
              <div className="flex flex-wrap items-center gap-2">
                <MetronicTooltipProvider>
                  <MetronicTooltip>
                    <MetronicTooltipTrigger asChild>
                      <MetronicButton aria-label="Show tooltip" mode="icon" type="button" variant="outline">
                        <Info aria-hidden="true" />
                      </MetronicButton>
                    </MetronicTooltipTrigger>
                    <MetronicTooltipContent>Contextual help rendered through the tooltip wrapper.</MetronicTooltipContent>
                  </MetronicTooltip>
                </MetronicTooltipProvider>
                <MetronicPopover>
                  <MetronicPopoverTrigger asChild>
                    <MetronicButton type="button" variant="outline">
                      <SlidersHorizontal aria-hidden="true" />
                      Open popover
                    </MetronicButton>
                  </MetronicPopoverTrigger>
                  <MetronicPopoverContent align="start" className="space-y-3">
                    <div>
                      <p className="text-sm font-medium text-foreground">Popover content</p>
                      <p className="mt-1 text-sm text-muted-foreground">
                        Use for compact settings or supporting context that should not crowd a dense form.
                      </p>
                    </div>
                    <MetronicButton size="sm" type="button">
                      Apply
                    </MetronicButton>
                  </MetronicPopoverContent>
                </MetronicPopover>
              </div>
            </div>
          </div>
          <div className="rounded-lg border border-border bg-muted/30 p-4">
            <div className="grid gap-4 md:grid-cols-[minmax(0,1fr)_minmax(8rem,0.35fr)]">
              <MetronicStepper
                activeStepId={step}
                aria-label="Demo workflow progress"
                onStepSelect={(selectedStep) => setStep(selectedStep.id)}
                readOnly={false}
                steps={[
                  { id: "prepare", title: "Prepare", description: "Input ready" },
                  { id: "review", title: "Review", description: "Checks in progress" },
                  { id: "publish", title: "Publish", description: "Disabled example", disabled: true },
                  { id: "audit", title: "Audit", description: "Error example", status: "error" }
                ]}
              />
              <MetronicStepper
                activeStepId={step}
                aria-label="Compact marker rail progress"
                density="compact"
                labelVisibility="sr-only"
                markerOnly
                orientation="vertical"
                showDescriptions={false}
                size="xs"
                steps={[
                  { id: "prepare", title: "Prepare" },
                  { id: "review", title: "Review" },
                  { id: "publish", title: "Publish" },
                  { id: "audit", title: "Audit", status: "error" }
                ]}
                variant="rail"
              />
            </div>
          </div>
          <div className="grid gap-5">
            <div className="overflow-hidden rounded-lg border border-border bg-background">
              <MetronicDataTable
                aria-label="Static records example"
                columns={demoDataTableColumns}
                defaultState={defaultLocalTableState}
                emptyTitle="No records match"
                frame="bare"
                getRowKey={(row) => row.id}
                page={localPage}
                pageSizeOptions={[5, 10, 20]}
                searchPlaceholder="Search records"
                state={localTableState}
                tableClassName="min-w-[1040px]"
                onStateChange={setLocalTableState}
              />
            </div>
            <div className="overflow-hidden rounded-lg border border-border bg-background">
              <MetronicDataTable
                aria-label="Remote records example"
                columns={demoDataTableColumns}
                defaultState={defaultRemoteTableState}
                frame="bare"
                getRowKey={(row) => row.id}
                isLoading={isRemoteLoading}
                page={remotePage}
                pageSizeOptions={[5, 10, 20]}
                searchPlaceholder="Search remote rows"
                showRefresh
                state={remoteTableState}
                tableClassName="min-w-[1040px]"
                onRefresh={() => setRemoteTableState((current) => ({ ...current }))}
                onStateChange={setRemoteTableState}
              />
            </div>
          </div>
        </MetronicCardContent>
        <MetronicCardFooter>
          <span className="text-sm text-muted-foreground">Ready for a consuming app pilot in the next ticket.</span>
          <MetronicButton type="button">
            Continue
            <ArrowRight aria-hidden="true" />
          </MetronicButton>
        </MetronicCardFooter>
      </MetronicCard>

      <div className="grid gap-5">
        <MetronicStateNotice kind="loading" title="Loading state">
          Placeholder for async Foundation-owned page data.
        </MetronicStateNotice>
        <MetronicStateNotice kind="empty" title="Empty state">
          Placeholder when a Foundation descriptor has no rows or artifacts yet.
        </MetronicStateNotice>
        <MetronicStateNotice kind="error" title="Error state">
          Placeholder for adapter-level error presentation without backend behavior.
        </MetronicStateNotice>
        <div className="overflow-hidden rounded-lg border border-border bg-background">
          <MetronicDataTable
            aria-label="Loading datatable state"
            columns={demoDataTableColumns.slice(0, 3)}
            frame="bare"
            isLoading
            page={{ rows: [], totalCount: 0 }}
            showPageSize={false}
            showSearch={false}
            state={{ pageIndex: 0, pageSize: 5 }}
          />
        </div>
        <div className="overflow-hidden rounded-lg border border-border bg-background">
          <MetronicDataTable
            aria-label="Empty datatable state"
            columns={demoDataTableColumns.slice(0, 3)}
            emptyDescription="No generic rows were supplied."
            emptyTitle="Empty table"
            frame="bare"
            page={{ rows: [], totalCount: 0 }}
            showPageSize={false}
            showSearch={false}
            state={{ pageIndex: 0, pageSize: 5 }}
          />
        </div>
        <div className="overflow-hidden rounded-lg border border-border bg-background">
          <MetronicDataTable
            aria-label="Error datatable state"
            columns={demoDataTableColumns.slice(0, 3)}
            errorMessage="The simulated table query returned an error."
            frame="bare"
            page={{ rows: [], totalCount: 0 }}
            showPageSize={false}
            showSearch={false}
            state={{ pageIndex: 0, pageSize: 5 }}
          />
        </div>
      </div>
    </div>
  );
}

function TreePatternShowcase() {
  const [singleSelectedIds, setSingleSelectedIds] = useState(["reviews"]);
  const [multipleSelectedIds, setMultipleSelectedIds] = useState(["intake", "templates"]);
  const [checkedIds, setCheckedIds] = useState(["intake", "images"]);
  const [searchQuery, setSearchQuery] = useState("invoice");
  const [compactCheckedIds, setCompactCheckedIds] = useState(["compact-intake-new", "compact-review-check", "compact-output-publish"]);
  const [compactSearchQuery, setCompactSearchQuery] = useState("missing");
  const [compactSingleSelectedIds, setCompactSingleSelectedIds] = useState(["compact-hierarchy-secondary"]);
  const [compactNavigatorSelectedIds, setCompactNavigatorSelectedIds] = useState(["compact-nav-review"]);
  const actionItems = useMemo<MetronicEntityActionMenuItem[]>(
    () => [
      {
        id: "open",
        icon: FileText,
        label: "Open details",
        description: "Review this item."
      },
      {
        id: "rename",
        icon: Pencil,
        label: "Rename item",
        description: "Update the display label."
      },
      { type: "separator", id: "remove-separator" },
      {
        id: "remove",
        icon: Trash2,
        label: "Remove item",
        destructive: true,
        disabledReason: "This example is read-only."
      }
    ],
    []
  );
  const treeItems = useMemo(() => createTreeDemoItems(actionItems), [actionItems]);

  return (
    <section className="grid gap-5" data-demo-section="s026-tree">
      <div className="grid gap-5 xl:grid-cols-[minmax(0,0.9fr)_minmax(0,1.1fr)]">
        <div className="rounded-lg border border-border bg-background p-4" data-demo-panel="s026-tree-basic">
          <div className="mb-4 flex flex-col gap-1">
            <h3 className="text-base font-semibold text-foreground">Tree contract</h3>
            <p className="text-sm leading-6 text-muted-foreground">
              Hierarchical navigation with keyboard focus, disabled rows, counts, secondary text, and node actions.
            </p>
          </div>
          <MetronicTree
            aria-label="Navigation tree example"
            defaultExpandedNodeIds={["workspace", "reference"]}
            items={treeItems}
            maxHeight={280}
            selectionMode="navigation"
            onNodeActivate={() => undefined}
          />
        </div>

        <div className="grid gap-5 md:grid-cols-2">
          <div className="rounded-lg border border-border bg-background p-4" data-demo-panel="s026-tree-single-selection">
            <div className="mb-4 flex flex-col gap-1">
              <h3 className="text-base font-semibold text-foreground">Single selection</h3>
              <p className="text-sm leading-6 text-muted-foreground">One selected node with controlled state.</p>
            </div>
            <MetronicTree
              aria-label="Single selection tree example"
              defaultExpandedNodeIds={["workspace", "reference"]}
              items={treeItems}
              maxHeight={230}
              selectedNodeIds={singleSelectedIds}
              selectionMode="single-selection"
              onSelectedNodeIdsChange={setSingleSelectedIds}
            />
          </div>
          <div className="rounded-lg border border-border bg-background p-4" data-demo-panel="s026-tree-multiple-selection">
            <div className="mb-4 flex flex-col gap-1">
              <h3 className="text-base font-semibold text-foreground">Multiple selection</h3>
              <p className="text-sm leading-6 text-muted-foreground">Several selected nodes without checkbox semantics.</p>
            </div>
            <MetronicTree
              aria-label="Multiple selection tree example"
              defaultExpandedNodeIds={["workspace", "reference"]}
              items={treeItems}
              maxHeight={230}
              selectedNodeIds={multipleSelectedIds}
              selectionMode="multiple-selection"
              onSelectedNodeIdsChange={setMultipleSelectedIds}
            />
          </div>
        </div>
      </div>

      <div className="grid gap-5 xl:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
        <div className="rounded-lg border border-border bg-background p-4" data-demo-panel="s026-tree-checkbox">
          <div className="mb-4 flex flex-col gap-1">
            <h3 className="text-base font-semibold text-foreground">Checkbox tree</h3>
            <p className="text-sm leading-6 text-muted-foreground">
              Leaf selection derives indeterminate parent state while keeping checkbox data separate from visual selection.
            </p>
          </div>
          <MetronicTree
            aria-label="Checkbox tree example"
            checkboxMode="selectable-leaves"
            checkedNodeIds={checkedIds}
            defaultExpandedNodeIds={["workspace", "reference", "reports"]}
            items={treeItems}
            maxHeight={280}
            onCheckedNodeIdsChange={setCheckedIds}
          />
        </div>

        <div className="rounded-lg border border-border bg-background p-4" data-demo-panel="s026-tree-search">
          <div className="mb-4 flex flex-col gap-1">
            <h3 className="text-base font-semibold text-foreground">Search retention</h3>
            <p className="text-sm leading-6 text-muted-foreground">Matches keep their ancestor path visible.</p>
          </div>
          <MetronicTree
            aria-label="Searchable tree example"
            checkboxMode="all-selectable-nodes"
            checkboxPropagation="descendants"
            checkedNodeIds={checkedIds}
            items={treeItems}
            maxHeight={280}
            searchPlaceholder="Search tree"
            searchQuery={searchQuery}
            showSearch
            onCheckedNodeIdsChange={setCheckedIds}
            onSearchQueryChange={setSearchQuery}
          />
        </div>
      </div>

      <div className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
        <div className="rounded-lg border border-border bg-background p-4" data-demo-panel="s026-tree-scroll">
          <div className="mb-4 flex flex-col gap-1">
            <h3 className="text-base font-semibold text-foreground">Scrollable tree</h3>
            <p className="text-sm leading-6 text-muted-foreground">Stable container dimensions for larger hierarchies.</p>
          </div>
          <MetronicTree
            aria-label="Scrollable tree example"
            defaultExpandedNodeIds={["collection"]}
            items={largeTreeDemoItems}
            maxHeight={220}
            selectionMode="single-selection"
          />
        </div>

        <div className="grid gap-3 rounded-lg border border-border bg-background p-4" data-demo-panel="s026-tree-states">
          <div className="flex flex-col gap-1">
            <h3 className="text-base font-semibold text-foreground">Tree states</h3>
            <p className="text-sm leading-6 text-muted-foreground">Async and availability states use the shared notice tone.</p>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <MetronicTree aria-label="Loading tree state" isLoading items={[]} loadingDescription="Loading nodes." />
            <MetronicTree aria-label="Empty tree state" emptyDescription="No nodes match the current view." items={[]} />
            <MetronicTree
              aria-label="Error tree state"
              errorDescription="The tree source returned an error."
              items={treeItems}
            />
            <MetronicTree
              aria-label="Forbidden tree state"
              forbiddenDescription="The current viewer cannot open this hierarchy."
              isForbidden
              items={treeItems}
            />
          </div>
        </div>
      </div>

      <div className="grid gap-4 rounded-lg border border-border bg-background p-4" data-demo-section="s042-compact-tree">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="min-w-0">
            <h3 className="text-base font-semibold text-foreground">Compact tree density</h3>
            <p className="mt-1 max-w-3xl text-sm leading-6 text-muted-foreground">
              Dense hierarchy examples for selection, search, single selection, and navigator states.
            </p>
          </div>
          <MetronicBadge appearance="light" variant="info">S042 generic</MetronicBadge>
        </div>

        <div className="grid gap-4 xl:grid-cols-[minmax(0,1.1fr)_minmax(0,0.9fr)]">
          <div className="grid gap-3" data-demo-panel="s042-compact-checkbox-tree">
            <div className="flex flex-col gap-1">
              <h4 className="text-sm font-semibold text-foreground">Compact checkbox tree</h4>
              <p className="text-xs leading-5 text-muted-foreground">
                Nested groups, partial parent state, disabled rows, and bounded scroll.
              </p>
            </div>
            <MetronicTree
              aria-label="Compact checkbox tree example"
              checkboxMode="selectable-leaves"
              checkboxPropagation="descendants"
              checkedNodeIds={compactCheckedIds}
              defaultExpandedNodeIds={["compact-root", "compact-intake", "compact-review", "compact-output"]}
              density="compact"
              items={compactCheckboxTreeDemoItems}
              maxHeight={260}
              showSearch
              searchPlaceholder="Search compact items"
              onCheckedNodeIdsChange={setCompactCheckedIds}
            />
          </div>

          <div className="grid gap-3" data-demo-panel="s042-compact-search-no-results">
            <div className="flex flex-col gap-1">
              <h4 className="text-sm font-semibold text-foreground">Compact search</h4>
              <p className="text-xs leading-5 text-muted-foreground">No-results state uses the shared notice pattern.</p>
            </div>
            <MetronicTree
              aria-label="Compact searchable tree example"
              checkboxMode="selectable-leaves"
              checkedNodeIds={compactCheckedIds}
              density="compact"
              emptyDescription="Try another generic item label."
              emptyTitle="No compact matches"
              items={compactCheckboxTreeDemoItems}
              maxHeight={220}
              searchPlaceholder="Search compact items"
              searchQuery={compactSearchQuery}
              showSearch
              onCheckedNodeIdsChange={setCompactCheckedIds}
              onSearchQueryChange={setCompactSearchQuery}
            />
          </div>
        </div>

        <div className="grid gap-4 xl:grid-cols-2">
          <div className="grid gap-3" data-demo-panel="s042-compact-single-selection">
            <div className="flex flex-col gap-1">
              <h4 className="text-sm font-semibold text-foreground">Compact single selection</h4>
              <p className="text-xs leading-5 text-muted-foreground">
                Group rows stay visible while only leaf rows are selectable.
              </p>
            </div>
            <MetronicTree
              aria-label="Compact single selection hierarchy example"
              defaultExpandedNodeIds={["compact-hierarchy-a", "compact-hierarchy-b"]}
              density="compact"
              items={compactHierarchyDemoItems}
              maxHeight={220}
              selectedNodeIds={compactSingleSelectedIds}
              selectionMode="single-selection"
              onSelectedNodeIdsChange={setCompactSingleSelectedIds}
            />
          </div>

          <div className="grid gap-3" data-demo-panel="s042-compact-left-navigator">
            <div className="flex flex-col gap-1">
              <h4 className="text-sm font-semibold text-foreground">Compact left navigator</h4>
              <p className="text-xs leading-5 text-muted-foreground">
                Concise state cues can remain without switching to checkbox assignment.
              </p>
            </div>
            <MetronicTree
              aria-label="Compact left navigator example"
              defaultExpandedNodeIds={["compact-nav-work", "compact-nav-library"]}
              density="compact"
              items={compactNavigatorDemoItems}
              maxHeight={220}
              selectedNodeIds={compactNavigatorSelectedIds}
              selectionMode="single-selection"
              onSelectedNodeIdsChange={setCompactNavigatorSelectedIds}
            />
          </div>
        </div>
      </div>
    </section>
  );
}

type ExplorerDemoDetail = {
  activity: string[];
  count: string;
  description: string;
  owner: string;
  status: string;
  summary: string;
  title: string;
  updated: string;
};

function ExplorerPatternShowcase() {
  const [selectedIds, setSelectedIds] = useState(["reports"]);
  const explorerTreeItems = useMemo(() => createExplorerDemoItems(), []);
  const selectedDetail = explorerDemoDetails[selectedIds[0]] ?? explorerDemoDetails.reports;

  return (
    <section className="grid gap-5" data-demo-section="s026-explorer">
      <MetronicExplorer
        data-demo-panel="s026-explorer-desktop"
        defaultLeftWidth={340}
        maxHeight={580}
        maxLeftWidth={430}
        minLeftWidth={280}
        leftPane={{
          contentClassName: "p-3",
          description: "Tree content and toolbar slots stay independent from the detail pane.",
          title: "Explorer navigation",
          toolbar: (
            <MetronicButton size="sm" type="button" variant="outline">
              <RefreshCw aria-hidden="true" />
              Refresh
            </MetronicButton>
          ),
          children: (
            <MetronicTree
              aria-label="Explorer navigation tree"
              defaultExpandedNodeIds={["workspace", "reference", "reports"]}
              items={explorerTreeItems}
              selectedNodeIds={selectedIds}
              selectionMode="single-selection"
              showSearch
              onSelectedNodeIdsChange={setSelectedIds}
            />
          )
        }}
        rightPane={{
          description: selectedDetail.description,
          tabs: <ExplorerTabSlot active="Overview" />,
          title: selectedDetail.title,
          toolbar: (
            <MetronicButton size="sm" type="button" variant="primary">
              <ArrowRight aria-hidden="true" />
              Open
            </MetronicButton>
          ),
          children: <ExplorerDetailContent detail={selectedDetail} />
        }}
      />

      <div className="grid gap-5">
        <MetronicExplorer
          data-demo-panel="s026-explorer-empty-selection"
          defaultLeftWidth={300}
          maxHeight={380}
          leftPane={{
            contentClassName: "p-3",
            description: "Navigation can be populated while detail waits for a selection.",
            title: "No selection",
            children: (
              <MetronicTree
                aria-label="Explorer empty selection tree"
                defaultExpandedNodeIds={["workspace", "reference"]}
                items={explorerTreeItems}
                selectionMode="single-selection"
              />
            )
          }}
          rightPane={{
            description: "The right pane uses the shared empty notice until a node is selected.",
            state: "empty-selection",
            title: "Detail pane"
          }}
        />

        <MetronicExplorer
          data-demo-panel="s026-explorer-tabs"
          defaultLeftWidth={300}
          maxHeight={380}
          leftPane={{
            contentClassName: "p-3",
            description: "A compact tree can drive tab-like detail sections.",
            title: "Reference items",
            children: (
              <MetronicTree
                aria-label="Explorer tabs tree"
                defaultExpandedNodeIds={["reference", "reports"]}
                items={explorerTreeItems}
                selectedNodeIds={["monthly-summary"]}
                selectionMode="single-selection"
              />
            )
          }}
          rightPane={{
            description: explorerDemoDetails["monthly-summary"].description,
            tabs: <ExplorerTabSlot active="Activity" />,
            title: explorerDemoDetails["monthly-summary"].title,
            children: <ExplorerDetailContent detail={explorerDemoDetails["monthly-summary"]} compact />
          }}
        />
      </div>

      <div className="grid gap-3 rounded-lg border border-border bg-background p-4" data-demo-panel="s026-explorer-states">
        <div className="flex flex-col gap-1">
          <h3 className="text-base font-semibold text-foreground">Explorer states</h3>
          <p className="text-sm leading-6 text-muted-foreground">Each pane can render its own loading, empty, error, or forbidden state.</p>
        </div>
        <div className="grid gap-3">
          <MetronicExplorer
            defaultLeftWidth={270}
            maxHeight={260}
            leftPane={{
              state: "loading",
              stateDescription: "Loading navigation items.",
              title: "Left loading"
            }}
            rightPane={{
              state: "loading",
              stateDescription: "Preparing selected detail.",
              title: "Right loading"
            }}
          />
          <MetronicExplorer
            defaultLeftWidth={270}
            maxHeight={260}
            leftPane={{
              state: "empty",
              stateDescription: "No navigation entries match the current filters.",
              title: "Empty left"
            }}
            rightPane={{
              state: "error",
              stateDescription: "Detail content could not be loaded.",
              stateTitle: "Detail unavailable",
              title: "Right error"
            }}
          />
          <MetronicExplorer
            defaultLeftWidth={270}
            maxHeight={260}
            leftPane={{
              state: "forbidden",
              stateDescription: "The navigation source is restricted.",
              title: "Left restricted"
            }}
            rightPane={{
              state: "forbidden",
              stateDescription: "The selected detail is restricted.",
              title: "Right restricted"
            }}
          />
        </div>
      </div>
    </section>
  );
}

function ExplorerDetailContent({ compact = false, detail }: { compact?: boolean; detail: ExplorerDemoDetail }) {
  return (
    <div className={cn("grid min-w-0 gap-4", compact && "gap-3")}>
      <div className="grid gap-3 sm:grid-cols-3">
        <ExplorerDetailMetric label="Status" value={detail.status} />
        <ExplorerDetailMetric label="Items" value={detail.count} />
        <ExplorerDetailMetric label="Updated" value={detail.updated} />
      </div>
      <div className="rounded-lg border border-border bg-muted/30 p-4">
        <p className="text-sm leading-6 text-foreground">{detail.summary}</p>
      </div>
      <div className="grid gap-2">
        <p className="text-xs font-medium uppercase tracking-normal text-muted-foreground">Recent activity</p>
        <ul className="grid gap-2">
          {detail.activity.map((item) => (
            <li className="flex items-start gap-2 rounded-md border border-border bg-background px-3 py-2 text-sm text-foreground" key={item}>
              <CheckCircle2 aria-hidden="true" className="mt-0.5 size-4 shrink-0 text-green-600" />
              <span>{item}</span>
            </li>
          ))}
        </ul>
      </div>
      <div className="text-xs leading-5 text-muted-foreground">Steward: {detail.owner}</div>
    </div>
  );
}

function ExplorerDetailMetric({ label, value }: { label: string; value: string }) {
  return (
    <div className="rounded-lg border border-border bg-background p-3">
      <p className="text-xs font-medium uppercase tracking-normal text-muted-foreground">{label}</p>
      <p className="mt-1 text-sm font-semibold text-foreground">{value}</p>
    </div>
  );
}

function ExplorerTabSlot({ active }: { active: string }) {
  const tabs = ["Overview", "Activity", "Notes"];

  return (
    <div aria-label="Detail sections" className="flex flex-wrap items-center gap-2" role="tablist">
      {tabs.map((tab) => (
        <button
          aria-selected={tab === active}
          className={cn(
            "h-8 rounded-md px-3 text-xs font-medium text-muted-foreground transition-colors",
            tab === active ? "bg-primary text-primary-foreground shadow-xs" : "bg-muted hover:bg-accent hover:text-foreground"
          )}
          key={tab}
          role="tab"
          tabIndex={tab === active ? 0 : -1}
          type="button"
        >
          {tab}
        </button>
      ))}
    </div>
  );
}

function createExplorerDemoItems(): MetronicTreeNode[] {
  return [
    {
      id: "workspace",
      label: "Workspace",
      secondaryText: "Explorer root",
      count: 4,
      icon: ShieldCheck,
      children: [
        { id: "intake", label: "Intake", secondaryText: "New material", count: 12 },
        { id: "reviews", label: "Reviews", secondaryText: "Ready to inspect", count: 6 },
        { id: "archive", label: "Archive", secondaryText: "Read-only", disabled: true }
      ]
    },
    {
      id: "reference",
      label: "Reference",
      secondaryText: "Reusable material",
      count: 3,
      icon: FileText,
      children: [
        { id: "templates", label: "Templates", secondaryText: "Shared starters", count: 9 },
        { id: "images", label: "Images", secondaryText: "Approved media", count: 18 },
        {
          id: "reports",
          label: "Reports",
          secondaryText: "Generated outputs",
          count: 2,
          children: [
            { id: "monthly-summary", label: "Monthly summary", secondaryText: "Updated today" },
            { id: "invoice-export", label: "Invoice export", secondaryText: "Ready for review" }
          ]
        }
      ]
    }
  ];
}

const explorerDemoDetails: Record<string, ExplorerDemoDetail> = {
  archive: {
    activity: ["Archive index opened", "Retention note attached"],
    count: "18",
    description: "Read-only reference material.",
    owner: "Operations",
    status: "Read-only",
    summary: "Archived material remains visible for comparison and lookup but is not part of the active workspace.",
    title: "Archive",
    updated: "Yesterday"
  },
  images: {
    activity: ["Media pack reviewed", "Preview rendition refreshed"],
    count: "18",
    description: "Approved media and preview assets.",
    owner: "Design",
    status: "Approved",
    summary: "Images are sorted by usage context with stable labels so downstream pages can reuse the same explorer layout.",
    title: "Images",
    updated: "Today"
  },
  intake: {
    activity: ["Three new items received", "Initial checks queued"],
    count: "12",
    description: "New material waiting for triage.",
    owner: "Intake",
    status: "Open",
    summary: "The intake area collects incoming material before it is promoted into the curated reference set.",
    title: "Intake",
    updated: "10 min ago"
  },
  "invoice-export": {
    activity: ["Export package generated", "Reviewer note added"],
    count: "1",
    description: "Generated output ready for review.",
    owner: "Reporting",
    status: "Ready",
    summary: "Generated outputs can present metadata, related activity, and follow-up actions without changing the explorer contract.",
    title: "Invoice export",
    updated: "Today"
  },
  "monthly-summary": {
    activity: ["Summary refreshed", "Activity section reviewed", "Notes slot prepared"],
    count: "24",
    description: "A report package with tab-like detail sections.",
    owner: "Reporting",
    status: "Current",
    summary: "The detail pane can host tab-like sections, metric strips, and structured activity while the left pane keeps navigation stable.",
    title: "Monthly summary",
    updated: "Today"
  },
  reference: {
    activity: ["Reference set opened", "Two reusable items updated"],
    count: "3",
    description: "Reusable material arranged for navigation.",
    owner: "Library",
    status: "Active",
    summary: "Reference material is a neutral data set used by the demo to prove tree and detail composition.",
    title: "Reference",
    updated: "Today"
  },
  reports: {
    activity: ["Reports area selected", "Generated output count refreshed", "Detail tabs rendered"],
    count: "2",
    description: "Generated outputs collected under the reference area.",
    owner: "Reporting",
    status: "Active",
    summary: "The explorer holds the navigation tree and selected detail side by side on desktop, then stacks the panes on narrow screens.",
    title: "Reports",
    updated: "Today"
  },
  reviews: {
    activity: ["Review queue sorted", "Two items marked ready"],
    count: "6",
    description: "Material ready to inspect.",
    owner: "Review",
    status: "In review",
    summary: "Review queues can use the same split layout without embedding domain rules in the Foundation component.",
    title: "Reviews",
    updated: "1 hour ago"
  },
  templates: {
    activity: ["Starter updated", "Template count refreshed"],
    count: "9",
    description: "Shared starters for repeatable work.",
    owner: "Library",
    status: "Active",
    summary: "Templates demonstrate ordinary selected-item content in the same detail pane contract.",
    title: "Templates",
    updated: "Today"
  },
  workspace: {
    activity: ["Workspace opened", "Navigation counts refreshed"],
    count: "4",
    description: "Top-level explorer area.",
    owner: "Operations",
    status: "Active",
    summary: "The workspace root demonstrates a selected branch with child counts and generic detail metadata.",
    title: "Workspace",
    updated: "Today"
  }
};

function createTreeDemoItems(actions: MetronicEntityActionMenuItem[]): MetronicTreeNode[] {
  return [
    {
      id: "workspace",
      label: "Workspace",
      secondaryText: "4 active areas",
      count: 4,
      icon: ShieldCheck,
      children: [
        {
          id: "intake",
          label: "Intake",
          secondaryText: "New submissions",
          count: 12,
          actions
        },
        {
          id: "reviews",
          label: "Reviews",
          secondaryText: "Ready for assessment",
          count: 6,
          actions
        },
        {
          id: "archive",
          label: "Archive",
          secondaryText: "Locked example",
          disabled: true,
          disabledReason: "Archived nodes can be viewed from the history surface."
        }
      ]
    },
    {
      id: "reference",
      label: "Reference",
      secondaryText: "Reusable material",
      count: 3,
      icon: FileText,
      children: [
        { id: "templates", label: "Templates", secondaryText: "Shared starters", count: 9 },
        { id: "images", label: "Images", secondaryText: "Approved media", count: 18 },
        {
          id: "reports",
          label: "Reports",
          secondaryText: "Generated outputs",
          count: 2,
          children: [
            { id: "summary", label: "Monthly summary", secondaryText: "Updated today" },
            { id: "invoice", label: "Invoice export", secondaryText: "Retained through search" }
          ]
        }
      ]
    }
  ];
}

const compactCheckboxTreeDemoItems: MetronicTreeNode[] = [
  {
    id: "compact-root",
    label: "Collection",
    secondaryText: "9 selectable items",
    count: 9,
    icon: ShieldCheck,
    selectable: false,
    children: [
      {
        id: "compact-intake",
        label: "Intake",
        secondaryText: "3 items",
        count: 3,
        selectable: false,
        children: [
          { id: "compact-intake-new", label: "New item" },
          { id: "compact-intake-route", label: "Route item" },
          {
            id: "compact-intake-paused",
            label: "Paused item",
            checkboxDisabled: true,
            checkboxDisabledReason: "Temporarily unavailable"
          }
        ]
      },
      {
        id: "compact-review",
        label: "Review",
        secondaryText: "2 items",
        count: 2,
        selectable: false,
        children: [
          { id: "compact-review-check", label: "Quality check" },
          { id: "compact-review-archive", label: "Archive check", disabled: true, disabledReason: "Disabled example" }
        ]
      },
      {
        id: "compact-output",
        label: "Output",
        secondaryText: "4 items",
        count: 4,
        selectable: false,
        children: [
          { id: "compact-output-export", label: "Export" },
          { id: "compact-output-publish", label: "Publish" },
          { id: "compact-output-notify", label: "Notify" },
          { id: "compact-output-retain", label: "Retain" }
        ]
      }
    ]
  }
];

const compactHierarchyDemoItems: MetronicTreeNode[] = [
  {
    id: "compact-hierarchy-a",
    label: "Primary group",
    secondaryText: "Grouping row",
    count: 2,
    icon: FileText,
    selectable: false,
    children: [
      { id: "compact-hierarchy-primary", label: "Primary item", secondaryText: "Selectable" },
      { id: "compact-hierarchy-secondary", label: "Secondary item", secondaryText: "Selected" }
    ]
  },
  {
    id: "compact-hierarchy-b",
    label: "Secondary group",
    secondaryText: "Grouping row",
    count: 3,
    icon: ShieldCheck,
    selectable: false,
    children: [
      { id: "compact-hierarchy-queued", label: "Queued item" },
      { id: "compact-hierarchy-locked", label: "Locked item", disabled: true, disabledReason: "Unavailable" },
      { id: "compact-hierarchy-ready", label: "Ready item" }
    ]
  }
];

const compactNavigatorDemoItems: MetronicTreeNode[] = [
  {
    id: "compact-nav-work",
    label: "Work",
    secondaryText: "Active",
    count: 4,
    icon: CheckCircle2,
    children: [
      { id: "compact-nav-review", label: "Review", secondaryText: "2 active", count: 2 },
      { id: "compact-nav-approval", label: "Approval", secondaryText: "Ready", count: 1 },
      { id: "compact-nav-paused", label: "Paused", secondaryText: "Locked", icon: LockKeyhole, disabled: true }
    ]
  },
  {
    id: "compact-nav-library",
    label: "Library",
    secondaryText: "Reference",
    count: 3,
    icon: FileText,
    children: [
      { id: "compact-nav-templates", label: "Templates", secondaryText: "Current", count: 6 },
      { id: "compact-nav-examples", label: "Examples", secondaryText: "Shared", count: 8 }
    ]
  }
];

const largeTreeDemoItems: MetronicTreeNode[] = [
  {
    id: "collection",
    label: "Collection",
    secondaryText: "Scrollable example",
    count: 60,
    children: Array.from({ length: 60 }, (_, index) => ({
      id: `collection-${index + 1}`,
      label: `Item ${String(index + 1).padStart(2, "0")}`,
      secondaryText: index % 3 === 0 ? "Contains secondary text" : undefined,
      count: index % 4 === 0 ? index + 1 : undefined
    }))
  }
];

function Metric({ label, value }: { label: string; value: string }) {
  return (
    <div className="rounded-lg border border-border bg-muted/40 p-4">
      <p className="text-xs font-medium uppercase tracking-normal text-muted-foreground">{label}</p>
      <p className="mt-2 text-2xl font-semibold text-foreground">{value}</p>
    </div>
  );
}

function WorkbenchPatternShowcase() {
  const [locationCode, setLocationCode] = useState("A-104");
  const [assetClass, setAssetClass] = useState("Standard");
  const [insuredValue, setInsuredValue] = useState("850000");
  const [share, setShare] = useState("100");
  const [threshold, setThreshold] = useState("2500");

  return (
    <section className="grid gap-5 rounded-lg border border-border bg-muted/30 p-4" data-demo-section="s033-workbench-primitives">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h3 className="text-base font-semibold text-foreground">Workbench primitives</h3>
          <p className="mt-1 max-w-3xl text-sm leading-6 text-muted-foreground">
            Domain-neutral compact fields, unit policies, editable rows, value cells, table density, and result/legend separation.
          </p>
        </div>
        <MetronicBadge appearance="light" variant="info">S033 generic</MetronicBadge>
      </div>

      <div className="grid min-w-0 gap-5">
        <div className="grid gap-4" data-demo-panel="workbench-field-groups">
          <MetronicWorkbenchFieldGroup
            description="Groups stack vertically and keep icon plus micro-label fields related."
            icon={<FileText aria-hidden="true" />}
            title="Vertical grouped fields"
          >
            <MetronicWorkbenchInputField
              icon={<FileText aria-hidden="true" />}
              label="Reference"
              onChange={(event) => setLocationCode(event.target.value)}
              value={locationCode}
            />
            <MetronicWorkbenchInputField
              icon={<LayoutGrid aria-hidden="true" />}
              label="Classification"
              onChange={(event) => setAssetClass(event.target.value)}
              value={assetClass}
            />
          </MetronicWorkbenchFieldGroup>

          <MetronicWorkbenchFieldGroup
            description="Header/label units reduce repeated currency markers when one unit context is clear."
            icon={<ShieldCheck aria-hidden="true" />}
            title="Unit-in-label fields"
          >
            <MetronicWorkbenchInputField
              inputMode="numeric"
              label="Insured value"
              onChange={(event) => setInsuredValue(event.target.value)}
              unit="€"
              unitTreatment="unit-in-label"
              value={insuredValue}
            />
            <MetronicWorkbenchInputField
              inputMode="decimal"
              label="Share"
              onChange={(event) => setShare(event.target.value)}
              unit="%"
              unitTreatment="unit-in-label"
              value={share}
            />
          </MetronicWorkbenchFieldGroup>

          <MetronicWorkbenchFieldGroup
            description="Unit-left stays available for comparison where a visible edge marker is preferred."
            icon={<SlidersHorizontal aria-hidden="true" />}
            title="Unit-left comparison"
          >
            <MetronicWorkbenchInputField
              inputMode="numeric"
              label="Threshold"
              onChange={(event) => setThreshold(event.target.value)}
              semanticUnitPosition="prefix"
              unit="€"
              unitTreatment="unit-left"
              value={threshold}
            />
          </MetronicWorkbenchFieldGroup>
        </div>

        <div className="grid gap-4">
          <MetronicWorkbenchFieldGroup
            description="Editable row/list primitive for future table-like cover or allocation blocks."
            data-demo-panel="workbench-editable-rows"
            icon={<Table2 aria-hidden="true" />}
            title="Editable row block"
          >
            <MetronicWorkbenchEditableRow
              description="Header label owns the currency context."
              label="Primary amount (€)"
              unit="€"
              unitTreatment="unit-in-label"
              value="850,000"
            />
            <MetronicWorkbenchEditableRow
              label="Secondary amount (€)"
              unit="€"
              unitTreatment="unit-in-label"
              value="125,000"
            />
            <MetronicWorkbenchEditableRow
              kind="calculated"
              label="Calculated output (€)"
              unit="€"
              unitTreatment="unit-in-label"
              value="1,184.22"
            />
            <MetronicWorkbenchEditableRow
              label="Share (%)"
              unit="%"
              unitTreatment="unit-in-label"
              value="100"
            />
          </MetronicWorkbenchFieldGroup>

          <div data-demo-panel="workbench-summary-grid">
            <MetronicWorkbenchTable aria-label="Generic assessment rows" separators="grid">
              <MetronicWorkbenchTableHeader>
                <MetronicWorkbenchTableRow>
                  <MetronicWorkbenchTableHead>Item</MetronicWorkbenchTableHead>
                  <MetronicWorkbenchTableHead>Hazard</MetronicWorkbenchTableHead>
                  <MetronicWorkbenchTableHead align="end">Input (€)</MetronicWorkbenchTableHead>
                  <MetronicWorkbenchTableHead align="end">Output (€)</MetronicWorkbenchTableHead>
                </MetronicWorkbenchTableRow>
              </MetronicWorkbenchTableHeader>
              <MetronicWorkbenchTableBody>
                {demoWorkbenchRows.map((row) => (
                  <MetronicWorkbenchTableRow key={row.item}>
                    <MetronicWorkbenchTableCell>{row.item}</MetronicWorkbenchTableCell>
                    <MetronicWorkbenchTableCell>
                      <MetronicBadge appearance="light" variant={row.tone}>{row.hazard}</MetronicBadge>
                    </MetronicWorkbenchTableCell>
                    <MetronicWorkbenchTableCell align="end">
                      <MetronicWorkbenchValueCell align="end" kind="editable" microcopy="editable" value={row.input} />
                    </MetronicWorkbenchTableCell>
                    <MetronicWorkbenchTableCell align="end">
                      <MetronicWorkbenchValueCell align="end" kind="calculated" microcopy="calculated" value={row.output} />
                    </MetronicWorkbenchTableCell>
                  </MetronicWorkbenchTableRow>
                ))}
              </MetronicWorkbenchTableBody>
            </MetronicWorkbenchTable>
          </div>

          <div className="grid min-w-0 gap-4" data-demo-panel="workbench-result-legend">
            <MetronicWorkbenchResultGroup
              description="Results are grouped separately from explanatory support."
              title="Calculation result"
            >
              <MetronicWorkbenchResultItem label="Net value (€)" tone="primary" value="3,846.68" />
              <MetronicWorkbenchResultItem label="Rate" value="0.084%" />
              <MetronicWorkbenchResultItem label="Total (€)" tone="success" value="4,082.48" />
            </MetronicWorkbenchResultGroup>
            <MetronicWorkbenchLegend
              description="Secondary legend/support block."
              title="Scale"
            >
              <MetronicWorkbenchLegendItem label="Low" marker="L" tone="success" />
              <MetronicWorkbenchLegendItem label="Medium" marker="M" tone="warning" />
              <MetronicWorkbenchLegendItem label="High" marker="H" tone="danger" />
            </MetronicWorkbenchLegend>
          </div>
        </div>
      </div>
    </section>
  );
}

function InteractionPatternShowcase() {
  const [mediumModalOpen, setMediumModalOpen] = useState(false);
  const [workflowModalOpen, setWorkflowModalOpen] = useState(false);
  const [guardedModalOpen, setGuardedModalOpen] = useState(false);
  const [guardedModalDirty, setGuardedModalDirty] = useState(false);
  const [confirmationOpen, setConfirmationOpen] = useState(false);
  const [criticalOpen, setCriticalOpen] = useState(false);
  const [criticalText, setCriticalText] = useState("");
  const [criticalSubmitting, setCriticalSubmitting] = useState(false);
  const closeGuard = useMetronicModalCloseGuard({
    isDirty: guardedModalDirty,
    onOpenChange: setGuardedModalOpen,
    open: guardedModalOpen
  });
  const actionItems = useMemo<MetronicEntityActionMenuItem[]>(
    () => [
      {
        id: "open",
        icon: FileText,
        label: "Open details",
        description: "Review the current record.",
        onSelect: () => setMediumModalOpen(true)
      },
      {
        id: "edit",
        icon: Pencil,
        label: "Edit record",
        description: "Uses the medium modal form.",
        onSelect: () => setMediumModalOpen(true)
      },
      {
        id: "permission-disabled",
        icon: ShieldCheck,
        label: "Manage access",
        disabled: true,
        disabledKind: "permission",
        disabledReason: "Requires an additional permission."
      },
      {
        id: "state-disabled",
        icon: LockKeyhole,
        label: "Unlock record",
        disabled: true,
        disabledKind: "state",
        disabledReason: "This record is not locked."
      },
      {
        id: "planned",
        icon: Users,
        label: "Advanced assignment",
        disabled: true,
        disabledReason: "Available in a later workflow.",
        planned: true
      },
      { type: "separator", id: "destructive-separator" },
      {
        id: "critical",
        label: "Critical actions",
        destructive: true,
        type: "group",
        items: [
          {
            id: "remove",
            icon: Trash2,
            label: "Remove record",
            description: "Requires typed confirmation.",
            destructive: true,
            onSelect: () => setCriticalOpen(true)
          }
        ]
      }
    ],
    []
  );

  return (
    <section className="grid gap-5" data-demo-section="s025-patterns">
      <div className="grid gap-5 xl:grid-cols-[minmax(0,1fr)_minmax(18rem,0.62fr)]">
        <div className="rounded-lg border border-border bg-background p-4" data-demo-panel="s025-modal-patterns">
          <div className="mb-4 flex flex-col gap-1">
            <h3 className="text-base font-semibold text-foreground">Modal workflow patterns</h3>
            <p className="text-sm leading-6 text-muted-foreground">
              Controlled forms, guarded close behaviour, and confirmation states share the same Metronic surface.
            </p>
          </div>
          <div className="flex flex-wrap gap-2">
            <MetronicButton onClick={() => setMediumModalOpen(true)} type="button">
              <Pencil aria-hidden="true" />
              Medium form
            </MetronicButton>
            <MetronicButton onClick={() => setWorkflowModalOpen(true)} type="button" variant="outline">
              <UserPlus aria-hidden="true" />
              Large workflow
            </MetronicButton>
            <MetronicButton
              onClick={() => {
                setGuardedModalDirty(false);
                setGuardedModalOpen(true);
              }}
              type="button"
              variant="outline"
            >
              <CheckCircle2 aria-hidden="true" />
              Clean close
            </MetronicButton>
            <MetronicButton
              onClick={() => {
                setGuardedModalDirty(true);
                setGuardedModalOpen(true);
              }}
              type="button"
              variant="outline"
            >
              <Save aria-hidden="true" />
              Dirty close
            </MetronicButton>
            <MetronicButton onClick={() => setConfirmationOpen(true)} type="button" variant="secondary">
              Ordinary confirmation
            </MetronicButton>
            <MetronicButton onClick={() => setCriticalOpen(true)} type="button" variant="destructive">
              Critical confirmation
            </MetronicButton>
          </div>
        </div>

        <div className="rounded-lg border border-border bg-background p-4" data-demo-panel="s025-action-menu">
          <div className="mb-4 flex items-start justify-between gap-3">
            <div className="space-y-1">
              <h3 className="text-base font-semibold text-foreground">Entity action menu</h3>
              <p className="text-sm leading-6 text-muted-foreground">
                Allowed, state-disabled, permission-disabled, planned, and destructive entries in one menu.
              </p>
            </div>
            <MetronicEntityActionMenu
              items={actionItems}
              title="Demo record"
              trigger={
                <MetronicButton aria-label="Open demo entity actions" mode="icon" type="button" variant="outline">
                  <MoreHorizontal aria-hidden="true" />
                </MetronicButton>
              }
            />
          </div>
          <div className="flex flex-wrap gap-2 text-xs text-muted-foreground">
            <MetronicBadge appearance="light" variant="secondary">Allowed</MetronicBadge>
            <MetronicBadge appearance="light" variant="warning">Planned</MetronicBadge>
            <MetronicBadge appearance="light" variant="destructive">Critical</MetronicBadge>
          </div>
        </div>
      </div>

      <div className="rounded-lg border border-border bg-background p-4" data-demo-panel="s025-faq-help">
        <MetronicFaq
          description="Questions and answers are supplied by the consuming app while Foundation owns the accordion behaviour."
          heading="Contextual help"
          variant="plain"
          items={[
            {
              id: "ownership",
              question: "Who owns the wording?",
              answer: "The consuming app supplies the question and answer text. Foundation provides the accessible accordion structure."
            },
            {
              id: "empty-state",
              question: "What happens when there are no topics?",
              answer: "The component renders a safe empty state instead of an empty accordion."
            },
            {
              id: "keyboard",
              question: "Can it be used with a keyboard?",
              answer: "Accordion focus and open state are handled by the shared Radix-backed Foundation primitive."
            }
          ]}
        />
      </div>

      <MetronicModal open={mediumModalOpen} onOpenChange={setMediumModalOpen}>
        <MetronicModalContent size="md">
          <MetronicModalHeader>
            <MetronicModalTitle>Medium form modal</MetronicModalTitle>
            <MetronicModalDescription>
              A compact controlled form with stable header, scrollable body, and footer actions.
            </MetronicModalDescription>
          </MetronicModalHeader>
          <MetronicModalBody className="space-y-4">
            <MetronicInputField defaultValue="Demo record" label="Name" />
            <MetronicInputField defaultValue="reference-1024" label="Reference" />
            <MetronicSelectField
              defaultValue="active"
              items={[
                { value: "active", label: "Active" },
                { value: "paused", label: "Paused" },
                { value: "archived", label: "Archived" }
              ]}
              label="State"
            />
            <MetronicSwitchField checked description="Read-only policy row presented as a stable control." disabled label="Policy enforced" />
          </MetronicModalBody>
          <MetronicModalFooter>
            <MetronicButton onClick={() => setMediumModalOpen(false)} type="button" variant="outline">
              Cancel
            </MetronicButton>
            <MetronicButton onClick={() => setMediumModalOpen(false)} type="button">
              <Save aria-hidden="true" />
              Save
            </MetronicButton>
          </MetronicModalFooter>
        </MetronicModalContent>
      </MetronicModal>

      <MetronicModal open={workflowModalOpen} onOpenChange={setWorkflowModalOpen}>
        <MetronicModalContent size="xl">
          <MetronicModalHeader>
            <MetronicModalTitle>Large workflow modal</MetronicModalTitle>
            <MetronicModalDescription>
              A wider modal can hold sections or step-like review content without losing the footer.
            </MetronicModalDescription>
          </MetronicModalHeader>
          <MetronicModalBody className="space-y-5">
            <MetronicStepper
              activeStepId="review"
              aria-label="Workflow progress"
              steps={[
                { id: "profile", title: "Profile", description: "Core fields" },
                { id: "access", title: "Access", description: "Assignments" },
                { id: "review", title: "Review", description: "Ready to submit" }
              ]}
            />
            <div className="grid gap-4 lg:grid-cols-3">
              {["Profile", "Access", "Security"].map((section) => (
                <div className="rounded-lg border border-border bg-muted/30 p-4" key={section}>
                  <h4 className="text-sm font-semibold text-foreground">{section}</h4>
                  <p className="mt-2 text-sm leading-6 text-muted-foreground">
                    Section content stays inside the scrollable body while header and footer remain fixed.
                  </p>
                </div>
              ))}
            </div>
            <div className="grid gap-4 md:grid-cols-2">
              <MetronicInputField defaultValue="Operator" label="Display name" />
              <MetronicInputField defaultValue="operator@example.local" label="Email" type="email" />
              <MetronicSelectField
                defaultValue="standard"
                items={[
                  { value: "standard", label: "Standard access" },
                  { value: "reviewer", label: "Reviewer access" }
                ]}
                label="Access group"
              />
              <MetronicInputField defaultValue="Required by policy" disabled label="Security requirement" />
            </div>
          </MetronicModalBody>
          <MetronicModalFooter>
            <MetronicButton onClick={() => setWorkflowModalOpen(false)} type="button" variant="outline">
              Cancel
            </MetronicButton>
            <MetronicButton onClick={() => setWorkflowModalOpen(false)} type="button">
              Continue
            </MetronicButton>
          </MetronicModalFooter>
        </MetronicModalContent>
      </MetronicModal>

      <MetronicModal open={guardedModalOpen} onOpenChange={closeGuard.onOpenChange}>
        <MetronicModalContent size="md">
          <MetronicModalHeader>
            <MetronicModalTitle>Guarded close modal</MetronicModalTitle>
            <MetronicModalDescription>
              Clean forms close immediately. Dirty forms ask before dismissing.
            </MetronicModalDescription>
          </MetronicModalHeader>
          <MetronicModalBody className="space-y-4">
            <MetronicInputField defaultValue="Draft value" label="Draft field" />
            <MetronicSwitchField
              checked={guardedModalDirty}
              description="Toggle to compare clean and dirty close behaviour."
              label="Unsaved changes"
              onCheckedChange={setGuardedModalDirty}
            />
          </MetronicModalBody>
          <MetronicModalFooter>
            <MetronicButton onClick={closeGuard.requestClose} type="button" variant="outline">
              Close
            </MetronicButton>
            <MetronicButton
              onClick={() => {
                setGuardedModalDirty(false);
                setGuardedModalOpen(false);
              }}
              type="button"
            >
              Save and close
            </MetronicButton>
          </MetronicModalFooter>
        </MetronicModalContent>
      </MetronicModal>

      <MetronicDirtyCloseConfirmation
        onContinueEditing={closeGuard.continueEditing}
        onDiscard={() => {
          setGuardedModalDirty(false);
          closeGuard.discardChanges();
        }}
        onOpenChange={closeGuard.setConfirmationOpen}
        open={closeGuard.confirmationOpen}
      />

      <MetronicConfirmationModal
        consequence="This ordinary confirmation represents a reversible operation."
        description="Confirm the operation before continuing."
        onConfirm={() => setConfirmationOpen(false)}
        onOpenChange={setConfirmationOpen}
        open={confirmationOpen}
        title="Confirm operation"
      />

      <MetronicCriticalConfirmationModal
        confirmationValue={criticalText}
        consequence="This action has a destructive visual treatment and requires exact typed confirmation."
        confirmLabel="Remove record"
        isSubmitting={criticalSubmitting}
        onConfirm={() => {
          setCriticalSubmitting(true);
          window.setTimeout(() => {
            setCriticalSubmitting(false);
            setCriticalText("");
            setCriticalOpen(false);
          }, 700);
        }}
        onConfirmationValueChange={setCriticalText}
        onOpenChange={(open) => {
          setCriticalOpen(open);
          if (!open) {
            setCriticalText("");
          }
        }}
        open={criticalOpen}
        requiredConfirmationText="DELETE"
        title="Remove record?"
      />
    </section>
  );
}

type DemoDataTableRow = MetronicDataTableRow & {
  category: string;
  id: string;
  name: string;
  owner: string;
  reference: string;
  score: number;
  status: "Active" | "Draft" | "Paused";
  updatedAt: string;
};

const demoOwners = ["A. Carter", "M. Singh", "L. Weber", "K. Novak", "P. Rossi", "J. Evans", "N. Keller", "S. Meyer"];
const demoCategories = ["Alpha", "Beta", "Gamma", "Delta"];
const demoStatuses: DemoDataTableRow["status"][] = ["Active", "Draft", "Paused"];
const demoCollectionItems = [
  {
    description: "Reusable administrative entry with guarded workflows and calm count metadata.",
    grants: 12,
    id: "system-admin",
    members: 4,
    name: "Administrator",
    status: "Active",
    system: true
  },
  {
    description: "Custom catalogue item owned by the consuming application.",
    grants: 7,
    id: "custom-reviewer",
    members: 18,
    name: "Reviewer",
    status: "Active",
    system: false
  },
  {
    description: "Subdued entries remain visible when a lifecycle filter includes inactive records.",
    grants: 3,
    id: "legacy-auditor",
    members: 0,
    name: "Legacy auditor",
    status: "Inactive",
    system: false
  }
] as const;

const demoWorkbenchRows = [
  { hazard: "Medium", input: "2,500", item: "Assessment A", output: "864.20", tone: "warning" },
  { hazard: "Low", input: "1,000", item: "Assessment B", output: "392.10", tone: "success" },
  { hazard: "High", input: "5,000", item: "Assessment C", output: "1,304.44", tone: "destructive" }
] as const;

const demoDataTableRows: DemoDataTableRow[] = Array.from({ length: 72 }, (_, index) => {
  const recordNumber = index + 1;
  const date = new Date(Date.UTC(2026, 4 + (index % 2), 1 + index, 8 + (index % 10), (index * 7) % 60));

  return {
    category: demoCategories[index % demoCategories.length],
    id: `rec-${String(recordNumber).padStart(3, "0")}`,
    name: `Record ${String(recordNumber).padStart(3, "0")}`,
    owner: demoOwners[index % demoOwners.length],
    reference: `REF-${1024 + index}`,
    score: 55 + ((index * 7) % 45) + (index % 3) * 0.3,
    status: demoStatuses[index % demoStatuses.length],
    updatedAt: date.toISOString()
  };
});

const demoDataTableColumns: MetronicDataTableColumn<DemoDataTableRow>[] = [
  { key: "id", title: "Id", dataType: "string", hideable: false, isKey: true, visible: false },
  { key: "name", title: "Record", dataType: "string", defaultPin: "left", hideable: false, width: 180 },
  { key: "owner", title: "Owner", dataType: "string", width: 140 },
  { key: "category", title: "Category", dataType: "string", width: 120 },
  {
    key: "status",
    title: "Status",
    dataType: "string",
    width: 110,
    render: (value) => {
      const status = String(value);
      const variant = status === "Active" ? "success" : status === "Paused" ? "warning" : "secondary";

      return (
        <MetronicBadge appearance="light" variant={variant}>
          {status}
        </MetronicBadge>
      );
    }
  },
  { key: "score", title: "Score", align: "end", dataType: "decimal", width: 100 },
  { key: "updatedAt", title: "Updated", dataType: "dateTime", rendererKey: "date-detail", width: 190 },
  { key: "reference", title: "Reference", dataType: "string", visible: false, width: 140 },
  {
    align: "center",
    dataType: "other",
    defaultPin: "right",
    fixed: true,
    hideable: false,
    key: "actions",
    movable: false,
    pinnable: false,
    render: () => (
      <MetronicButton aria-label="Open row actions" mode="icon" size="sm" type="button" variant="ghost">
        <MoreHorizontal aria-hidden="true" />
      </MetronicButton>
    ),
    sortable: false,
    title: "",
    width: 64
  }
];

const defaultLocalTableState: MetronicDataTableState = {
  layout: createDefaultMetronicDataTableLayout(demoDataTableColumns),
  pageIndex: 0,
  pageSize: 5,
  search: "",
  sortDirection: "asc",
  sortField: "name",
  sorts: [{ field: "name", direction: "asc" }]
};

const defaultRemoteTableState: MetronicDataTableState = {
  layout: createDefaultMetronicDataTableLayout(demoDataTableColumns),
  pageIndex: 0,
  pageSize: 5,
  search: "",
  sortDirection: "desc",
  sortField: "updatedAt",
  sorts: [
    { field: "updatedAt", direction: "desc" },
    { field: "name", direction: "asc" }
  ]
};

function cloneTableState(state: MetronicDataTableState): MetronicDataTableState {
  return {
    ...state,
    layout: state.layout
      ? {
          columnOrder: [...(state.layout.columnOrder ?? [])],
          hiddenColumnKeys: [...(state.layout.hiddenColumnKeys ?? [])],
          pinnedColumnKeys: { ...(state.layout.pinnedColumnKeys ?? {}) }
        }
      : undefined,
    sorts: state.sorts ? [...state.sorts] : undefined
  };
}

function queryDemoRows(rows: DemoDataTableRow[], state: MetronicDataTableState) {
  const search = state.search?.trim().toLowerCase();
  const filteredRows = search
    ? rows.filter((row) =>
        [row.id, row.name, row.owner, row.status]
          .join(" ")
          .toLowerCase()
          .includes(search)
      )
    : rows;
  const sortedRows = [...filteredRows].sort((left, right) => compareDemoRows(left, right, state));
  const start = state.pageIndex * state.pageSize;

  return {
    rows: sortedRows.slice(start, start + state.pageSize),
    totalCount: sortedRows.length
  };
}

function compareDemoRows(left: DemoDataTableRow, right: DemoDataTableRow, state: MetronicDataTableState) {
  const sorts = normalizeMetronicDataTableSorts(state);

  for (const sort of sorts) {
    const direction = sort.direction === "desc" ? -1 : 1;
    const comparison = compareDemoValues(left[sort.field], right[sort.field]) * direction;
    if (comparison !== 0) {
      return comparison;
    }
  }

  return left.id.localeCompare(right.id);
}

function compareDemoValues(leftValue: unknown, rightValue: unknown) {
  if (typeof leftValue === "number" && typeof rightValue === "number") {
    return leftValue - rightValue;
  }

  return String(leftValue ?? "").localeCompare(String(rightValue ?? ""));
}
