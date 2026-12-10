import { DatabaseZap, RefreshCw, RotateCcw } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { Alert } from "../components/Alert";
import { BasicTable, type BasicTableColumn } from "../components/BasicTable";
import { Button } from "../components/Button";
import { Card } from "../components/Card";
import { LoadingState } from "../components/LoadingState";
import { StatusBadge, type StatusSeverity } from "../components/StatusBadge";
import { TextInput } from "../components/TextInput";

const profileName = "admin-scale-v1";
const requiredResetConfirmation = "RESET ADMIN-SCALE-V1";

export type FoundationIdentityScaleSeedRequest = {
  profile?: string | null;
  seed?: number | null;
  companyCount?: number | null;
  userCount?: number | null;
};

export type FoundationIdentityScaleResetReseedRequest = FoundationIdentityScaleSeedRequest & {
  confirmation?: string | null;
};

export type FoundationIdentityScaleSeedEntityCounts = {
  created?: number;
  updated?: number;
  skipped?: number;
  deleted?: number;
};

export type FoundationIdentityScaleSeedRoleCounts = {
  total?: number;
  created?: number;
  updated?: number;
  skipped?: number;
  permissionAssignmentsCreated?: number;
  userRoleAssignments?: number;
};

export type FoundationIdentityScaleSeedCompanyCounts = {
  total?: number;
  root?: number;
  child?: number;
  grandchildOrDeeper?: number;
  active?: number;
  inactive?: number;
  deleted?: number;
};

export type FoundationIdentityScaleSeedUserCounts = {
  total?: number;
  active?: number;
  disabled?: number;
  locked?: number;
  deleted?: number;
  emailUnconfirmed?: number;
  twoFactorEnabled?: number;
  companyAssignments?: number;
};

export type FoundationIdentityScaleSeedScenarioAccountReport = {
  userName?: string | null;
  email?: string | null;
  role?: string | null;
  companyName?: string | null;
  status?: string | null;
  isActive?: boolean;
  isDeleted?: boolean;
  isLocked?: boolean;
};

export type FoundationIdentityScaleSeedInvariantResult = {
  name?: string | null;
  passed?: boolean;
  expected?: string | null;
  actual?: string | null;
  detail?: string | null;
};

export type FoundationIdentityScaleSeedReport = {
  profile?: string | null;
  seed?: number;
  requestedCompanyCount?: number;
  requestedUserCount?: number;
  startedAtUtc?: string;
  completedAtUtc?: string;
  resetPerformed?: boolean;
  succeeded?: boolean;
  companies?: FoundationIdentityScaleSeedEntityCounts;
  users?: FoundationIdentityScaleSeedEntityCounts;
  roles?: FoundationIdentityScaleSeedRoleCounts;
  companyCounts?: FoundationIdentityScaleSeedCompanyCounts;
  userCounts?: FoundationIdentityScaleSeedUserCounts;
  scenarioAccounts?: FoundationIdentityScaleSeedScenarioAccountReport[] | null;
  warnings?: string[] | null;
  invariants?: FoundationIdentityScaleSeedInvariantResult[] | null;
};

export type FoundationIdentityScaleSeedStatus = {
  profile?: string | null;
  isFoundationIdentityEnabled?: boolean;
  isScaleSeedEnabled?: boolean;
  isScenarioPasswordConfigured?: boolean;
  configuredSeed?: number;
  configuredCompanyCount?: number;
  configuredUserCount?: number;
  minimumCompanyCount?: number;
  scenarioAccountCount?: number;
  currentCompanyCount?: number;
  currentUserCount?: number;
  currentRoleCount?: number;
  companyCounts?: FoundationIdentityScaleSeedCompanyCounts;
  userCounts?: FoundationIdentityScaleSeedUserCounts;
  scenarioAccounts?: FoundationIdentityScaleSeedScenarioAccountReport[] | null;
  invariants?: FoundationIdentityScaleSeedInvariantResult[] | null;
  warnings?: string[] | null;
  retrievedAtUtc?: string;
};

export type FoundationIdentityScaleSeedPanelProps = {
  status?: FoundationIdentityScaleSeedStatus | null;
  lastReport?: FoundationIdentityScaleSeedReport | null;
  isLoadingStatus?: boolean;
  isSeeding?: boolean;
  isResetReseeding?: boolean;
  error?: string | null;
  defaultRequest?: FoundationIdentityScaleSeedRequest;
  className?: string;
  onRefreshStatus: () => Promise<void> | void;
  onSeed: (request: FoundationIdentityScaleSeedRequest) => Promise<void> | void;
  onResetReseed: (request: FoundationIdentityScaleResetReseedRequest) => Promise<void> | void;
};

export function FoundationIdentityScaleSeedPanel({
  status = null,
  lastReport = null,
  isLoadingStatus = false,
  isSeeding = false,
  isResetReseeding = false,
  error = null,
  defaultRequest,
  className,
  onRefreshStatus,
  onSeed,
  onResetReseed
}: FoundationIdentityScaleSeedPanelProps) {
  const [seed, setSeed] = useState(() => String(defaultRequest?.seed ?? 17004));
  const [companyCount, setCompanyCount] = useState(() => String(defaultRequest?.companyCount ?? 250));
  const [userCount, setUserCount] = useState(() => String(defaultRequest?.userCount ?? 1200));
  const [confirmation, setConfirmation] = useState("");
  const [hasEditedRequest, setHasEditedRequest] = useState(false);
  const effectiveProfile = status?.profile?.trim() || defaultRequest?.profile?.trim() || profileName;

  useEffect(() => {
    if (hasEditedRequest) {
      return;
    }

    setSeed(String(status?.configuredSeed ?? defaultRequest?.seed ?? 17004));
    setCompanyCount(String(status?.configuredCompanyCount ?? defaultRequest?.companyCount ?? 250));
    setUserCount(String(status?.configuredUserCount ?? defaultRequest?.userCount ?? 1200));
  }, [
    defaultRequest?.companyCount,
    defaultRequest?.seed,
    defaultRequest?.userCount,
    hasEditedRequest,
    status?.configuredCompanyCount,
    status?.configuredSeed,
    status?.configuredUserCount
  ]);

  const parsedSeed = parsePositiveInteger(seed);
  const parsedCompanyCount = parsePositiveInteger(companyCount);
  const parsedUserCount = parsePositiveInteger(userCount);
  const minimumCompanyCount = status?.minimumCompanyCount ?? 12;
  const scenarioAccountCount = status?.scenarioAccountCount ?? 10;
  const requestErrors = {
    seed: parsedSeed === null ? "Use a whole number greater than zero." : undefined,
    companyCount:
      parsedCompanyCount === null
        ? "Use a whole number greater than zero."
        : parsedCompanyCount < minimumCompanyCount
          ? `Minimum ${minimumCompanyCount}.`
          : undefined,
    userCount:
      parsedUserCount === null
        ? "Use a whole number greater than zero."
        : parsedUserCount < scenarioAccountCount
          ? `Minimum ${scenarioAccountCount}.`
          : undefined
  };
  const canSubmitRequest = parsedSeed !== null &&
    parsedCompanyCount !== null &&
    parsedUserCount !== null &&
    !requestErrors.companyCount &&
    !requestErrors.userCount;
  const isBusy = isSeeding || isResetReseeding;
  const scenarioAccounts = status?.scenarioAccounts ?? [];
  const invariants = status?.invariants ?? [];
  const warnings = status?.warnings ?? [];
  const reportWarnings = lastReport?.warnings ?? [];
  const failedInvariantCount = invariants.filter((invariant) => invariant.passed === false).length;

  const scenarioColumns = useMemo<BasicTableColumn<FoundationIdentityScaleSeedScenarioAccountReport>[]>(
    () => [
      {
        key: "userName",
        header: "User",
        render: (row) => (
          <div>
            <div className="font-medium text-[var(--foundation-color-text)]">{row.userName || "-"}</div>
            <div className="text-xs text-[var(--foundation-color-text-subtle)]">{row.email || "-"}</div>
          </div>
        )
      },
      { key: "role", header: "Role", render: (row) => row.role || "-" },
      { key: "companyName", header: "Company", render: (row) => row.companyName || "-" },
      {
        key: "status",
        header: "Status",
        render: (row) => (
          <StatusBadge
            label={formatStatusLabel(row.status)}
            severity={scenarioStatusSeverity(row)}
          />
        )
      }
    ],
    []
  );
  const invariantColumns = useMemo<BasicTableColumn<FoundationIdentityScaleSeedInvariantResult>[]>(
    () => [
      { key: "name", header: "Invariant", render: (row) => row.name || "-" },
      {
        key: "result",
        header: "Result",
        render: (row) => (
          <StatusBadge
            label={row.passed ? "Passed" : "Failed"}
            severity={row.passed ? "success" : "error"}
          />
        )
      },
      { key: "expected", header: "Expected", render: (row) => row.expected || "-" },
      { key: "actual", header: "Actual", render: (row) => row.actual || "-" }
    ],
    []
  );

  function updateSeed(value: string) {
    setHasEditedRequest(true);
    setSeed(value);
  }

  function updateCompanyCount(value: string) {
    setHasEditedRequest(true);
    setCompanyCount(value);
  }

  function updateUserCount(value: string) {
    setHasEditedRequest(true);
    setUserCount(value);
  }

  function buildRequest(): FoundationIdentityScaleSeedRequest {
    return {
      profile: effectiveProfile,
      seed: parsedSeed,
      companyCount: parsedCompanyCount,
      userCount: parsedUserCount
    };
  }

  function seedProfile() {
    if (!canSubmitRequest) {
      return;
    }

    void onSeed(buildRequest());
  }

  function resetReseedProfile() {
    if (!canSubmitRequest || confirmation !== requiredResetConfirmation) {
      return;
    }

    void onResetReseed({
      ...buildRequest(),
      confirmation
    });
  }

  return (
    <Card
      className={className}
      title="Admin scale seed"
      actions={
        <Button
          type="button"
          variant="secondary"
          size="sm"
          icon={<RefreshCw className="size-4" aria-hidden="true" />}
          isLoading={isLoadingStatus}
          data-testid="foundation-scale-seed-refresh"
          onClick={() => void onRefreshStatus()}
        >
          Refresh
        </Button>
      }
    >
      <div className="grid gap-5" data-testid="foundation-scale-seed-panel">
        {error ? <Alert severity="error" title="Scale seed request failed" message={error} /> : null}
        {warnings.length > 0 ? (
          <Alert severity="warning" title="Scale seed status" message={warnings.join(" ")} />
        ) : null}
        {isLoadingStatus && !status ? <LoadingState label="Loading scale seed status" /> : null}

        <section className="grid gap-3">
          {status ? (
            <div className="flex flex-wrap items-center gap-2">
              <StatusBadge
                label={status.isScaleSeedEnabled ? "Scale seed enabled" : "Scale seed disabled"}
                severity={status.isScaleSeedEnabled ? "success" : "warning"}
              />
              <StatusBadge
                label={status.isScenarioPasswordConfigured ? "Scenario credential configured" : "Scenario credential missing"}
                severity={status.isScenarioPasswordConfigured ? "success" : "error"}
              />
              <StatusBadge
                label={status.isFoundationIdentityEnabled ? "Identity enabled" : "Identity disabled"}
                severity={status.isFoundationIdentityEnabled ? "success" : "error"}
              />
              {failedInvariantCount > 0 ? (
                <StatusBadge label={`${failedInvariantCount} invariant failed`} severity="error" />
              ) : null}
            </div>
          ) : null}

          <dl className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
            <Metric label="Companies" value={status?.currentCompanyCount} detail={`configured ${formatNumber(status?.configuredCompanyCount)}`} />
            <Metric label="Users" value={status?.currentUserCount} detail={`configured ${formatNumber(status?.configuredUserCount)}`} />
            <Metric label="Roles" value={status?.currentRoleCount} detail={`${formatNumber(status?.scenarioAccountCount)} scenarios`} />
            <Metric label="Assignments" value={status?.userCounts?.companyAssignments} detail={`${formatNumber(status?.companyCounts?.grandchildOrDeeper)} grandchild+ companies`} />
          </dl>
        </section>

        <section className="grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] p-4">
          <div className="grid gap-3 lg:grid-cols-3">
            <TextInput
              label="Seed"
              type="number"
              min={1}
              step={1}
              density="compact"
              value={seed}
              error={requestErrors.seed}
              data-testid="foundation-scale-seed-seed"
              disabled={isBusy}
              onChange={(event) => updateSeed(event.target.value)}
            />
            <TextInput
              label="Company count"
              type="number"
              min={minimumCompanyCount}
              step={1}
              density="compact"
              value={companyCount}
              error={requestErrors.companyCount}
              data-testid="foundation-scale-seed-company-count"
              disabled={isBusy}
              onChange={(event) => updateCompanyCount(event.target.value)}
            />
            <TextInput
              label="User count"
              type="number"
              min={scenarioAccountCount}
              step={1}
              density="compact"
              value={userCount}
              error={requestErrors.userCount}
              data-testid="foundation-scale-seed-user-count"
              disabled={isBusy}
              onChange={(event) => updateUserCount(event.target.value)}
            />
          </div>
          <div className="flex flex-wrap gap-2">
            <Button
              type="button"
              size="sm"
              icon={<DatabaseZap className="size-4" aria-hidden="true" />}
              isLoading={isSeeding}
              disabled={!canSubmitRequest || isBusy}
              data-testid="foundation-scale-seed-run"
              onClick={seedProfile}
            >
              Seed
            </Button>
          </div>
          <div className="grid gap-3 lg:grid-cols-[minmax(0,1fr)_auto] lg:items-end">
            <TextInput
              label="Reset confirmation"
              value={confirmation}
              density="compact"
              placeholder={requiredResetConfirmation}
              data-testid="foundation-scale-seed-confirmation"
              disabled={isBusy}
              onChange={(event) => setConfirmation(event.target.value)}
            />
            <Button
              type="button"
              variant="danger"
              size="sm"
              icon={<RotateCcw className="size-4" aria-hidden="true" />}
              isLoading={isResetReseeding}
              disabled={!canSubmitRequest || confirmation !== requiredResetConfirmation || isBusy}
              data-testid="foundation-scale-seed-reset-reseed"
              onClick={resetReseedProfile}
            >
              Reset and reseed
            </Button>
          </div>
        </section>

        {lastReport ? (
          <section className="grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] p-4">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Latest report</h3>
              <StatusBadge
                label={lastReport.succeeded ? "Succeeded" : "Failed"}
                severity={lastReport.succeeded ? "success" : "error"}
              />
            </div>
            <dl className="grid gap-3 sm:grid-cols-3">
              <Metric label="Companies" value={lastReport.companyCounts?.total} detail={`${formatMutationCount(lastReport.companies)} changed`} />
              <Metric label="Users" value={lastReport.userCounts?.total} detail={`${formatMutationCount(lastReport.users)} changed`} />
              <Metric label="Roles" value={lastReport.roles?.total} detail={`${formatNumber(lastReport.roles?.permissionAssignmentsCreated)} permission grants`} />
            </dl>
            {reportWarnings.length > 0 ? (
              <Alert severity="info" message={reportWarnings.join(" ")} />
            ) : null}
          </section>
        ) : null}

        <section className="grid gap-3">
          <div className="flex items-center justify-between gap-3">
            <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Scenario accounts</h3>
            <span className="text-xs font-medium text-[var(--foundation-color-text-subtle)]">
              {scenarioAccounts.length} / {formatNumber(status?.scenarioAccountCount)}
            </span>
          </div>
          <BasicTable
            columns={scenarioColumns}
            rows={scenarioAccounts}
            getRowKey={(row, index) => row.userName || String(index)}
            emptyTitle="No scenario accounts"
          />
        </section>

        <section className="grid gap-3">
          <div className="flex items-center justify-between gap-3">
            <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Invariants</h3>
            <span className="text-xs font-medium text-[var(--foundation-color-text-subtle)]">
              {invariants.filter((invariant) => invariant.passed).length} / {invariants.length} passed
            </span>
          </div>
          <BasicTable
            columns={invariantColumns}
            rows={invariants}
            getRowKey={(row, index) => row.name || String(index)}
            emptyTitle="No invariants"
          />
        </section>
      </div>
    </Card>
  );
}

function Metric({ label, value, detail }: { label: string; value?: number | null; detail?: string }) {
  return (
    <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3">
      <dt className="text-xs font-semibold uppercase text-[var(--foundation-color-text-subtle)]">{label}</dt>
      <dd className="mt-1 text-xl font-semibold text-[var(--foundation-color-text)]">{formatNumber(value)}</dd>
      {detail ? <dd className="mt-1 text-xs text-[var(--foundation-color-text-subtle)]">{detail}</dd> : null}
    </div>
  );
}

function parsePositiveInteger(value: string) {
  const parsed = Number(value);
  return Number.isInteger(parsed) && parsed > 0 ? parsed : null;
}

function formatNumber(value?: number | null) {
  return typeof value === "number" && Number.isFinite(value) ? value.toLocaleString() : "-";
}

function formatMutationCount(counts?: FoundationIdentityScaleSeedEntityCounts) {
  return formatNumber((counts?.created ?? 0) + (counts?.updated ?? 0) + (counts?.deleted ?? 0));
}

function formatStatusLabel(status?: string | null) {
  if (!status) {
    return "Unknown";
  }

  return status
    .replace(/[-_]+/g, " ")
    .replace(/\b\w/g, (letter) => letter.toUpperCase());
}

function scenarioStatusSeverity(row: FoundationIdentityScaleSeedScenarioAccountReport): StatusSeverity {
  if (row.isDeleted || row.status === "deleted") {
    return "error";
  }

  if (row.isLocked || row.status === "locked") {
    return "warning";
  }

  if (row.isActive === false || row.status === "disabled" || row.status === "email-unconfirmed") {
    return "warning";
  }

  if (row.status === "two-factor-enabled") {
    return "info";
  }

  return row.status ? "success" : "neutral";
}
