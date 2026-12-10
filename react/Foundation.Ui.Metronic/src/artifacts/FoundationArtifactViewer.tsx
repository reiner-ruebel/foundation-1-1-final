import { useMemo, useState, type ReactNode } from "react";
import { Download, Eye, ExternalLink } from "lucide-react";
import { useFoundationMetronicDateTime } from "../dateTime/MetronicDateTime";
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
import { MetronicStateNotice } from "../components/ui/StateNotice";
import { cn } from "../lib/cn";
import {
  artifactStatusTone,
  artifactTypeTone,
  formatArtifactDate,
  formatArtifactSize,
  formatArtifactStatus,
  formatArtifactType
} from "./artifactFormatters";
import type { FoundationArtifactAction, FoundationArtifactDescriptor } from "./artifactTypes";

export type FoundationArtifactViewerProps = {
  artifacts: FoundationArtifactDescriptor[];
  isLoading?: boolean;
  errorMessage?: string | null;
  selectedArtifactId?: string | null;
  onSelectedArtifactIdChange?: (artifactId: string) => void;
  title?: string;
  description?: string;
  emptyTitle?: string;
  emptyDescription?: string;
};

export function FoundationArtifactViewer({
  artifacts,
  isLoading,
  errorMessage,
  selectedArtifactId,
  onSelectedArtifactIdChange,
  title = "Artifact viewer",
  description = "Foundation artifact descriptors rendered with Metronic primitives.",
  emptyTitle = "Empty state",
  emptyDescription = "No artifact descriptors are available for the current selection."
}: FoundationArtifactViewerProps) {
  const [internalSelectedArtifactId, setInternalSelectedArtifactId] = useState<string | null>(null);
  const effectiveSelectedArtifactId = selectedArtifactId ?? internalSelectedArtifactId ?? artifacts[0]?.id ?? null;
  const selectedArtifact = useMemo(
    () => artifacts.find((artifact) => artifact.id === effectiveSelectedArtifactId) ?? artifacts[0] ?? null,
    [artifacts, effectiveSelectedArtifactId]
  );

  const selectArtifact = (artifactId: string) => {
    setInternalSelectedArtifactId(artifactId);
    onSelectedArtifactIdChange?.(artifactId);
  };

  if (isLoading) {
    return (
      <MetronicStateNotice kind="loading" title="Loading state">
        Artifact descriptors are being loaded.
      </MetronicStateNotice>
    );
  }

  if (errorMessage) {
    return (
      <MetronicStateNotice kind="error" title="Error state">
        {errorMessage}
      </MetronicStateNotice>
    );
  }

  if (!artifacts.length) {
    return (
      <MetronicStateNotice kind="empty" title={emptyTitle}>
        {emptyDescription}
      </MetronicStateNotice>
    );
  }

  return (
    <div className="grid gap-5 xl:grid-cols-[minmax(0,1.15fr)_minmax(320px,0.85fr)]">
      <MetronicCard>
        <MetronicCardHeader>
          <MetronicCardHeading>
            <MetronicCardTitle>{title}</MetronicCardTitle>
            <MetronicCardDescription>{description}</MetronicCardDescription>
          </MetronicCardHeading>
          <MetronicCardToolbar>
            <span className="rounded-md bg-secondary px-2.5 py-1 text-xs font-medium text-secondary-foreground">
              {artifacts.length} descriptors
            </span>
          </MetronicCardToolbar>
        </MetronicCardHeader>
        <MetronicCardContent className="grid gap-3">
          {artifacts.map((artifact) => {
            const isSelected = selectedArtifact?.id === artifact.id;

            return (
              <button
                className={cn(
                  "grid gap-3 rounded-lg border p-4 text-left transition-colors hover:bg-accent/70",
                  isSelected ? "border-primary bg-accent" : "border-border bg-card"
                )}
                key={artifact.id}
                onClick={() => selectArtifact(artifact.id)}
                style={{ alignItems: "start", gridTemplateColumns: "auto minmax(0, 1fr) auto" }}
                type="button"
              >
                <ArtifactTypeBadge artifactType={artifact.artifactType} />
                <span className="min-w-0 space-y-1">
                  <span className="block truncate text-sm font-semibold text-foreground">{artifact.title}</span>
                  {artifact.description ? (
                    <span className="block text-sm text-muted-foreground">{artifact.description}</span>
                  ) : null}
                </span>
                <span className="flex shrink-0 flex-col gap-1 text-xs text-muted-foreground lg:items-end">
                  <span className={artifactStatusTone(artifact.status)}>{formatArtifactStatus(artifact.status)}</span>
                  <span>{formatArtifactSize(artifact.sizeBytes)}</span>
                </span>
              </button>
            );
          })}
        </MetronicCardContent>
      </MetronicCard>

      <ArtifactDetailCard artifact={selectedArtifact} />
    </div>
  );
}

function ArtifactDetailCard({ artifact }: { artifact: FoundationArtifactDescriptor | null }) {
  const dateTime = useFoundationMetronicDateTime();

  if (!artifact) {
    return (
      <MetronicStateNotice kind="empty" title="Empty state">
        Select an artifact descriptor to inspect its metadata.
      </MetronicStateNotice>
    );
  }

  const actions = artifact.actions?.length ? artifact.actions : defaultArtifactActions;

  return (
    <MetronicCard>
      <MetronicCardHeader>
        <MetronicCardHeading>
          <MetronicCardTitle>{artifact.title}</MetronicCardTitle>
          <MetronicCardDescription className="break-words">
            {artifact.contentRef ?? "No content reference recorded."}
          </MetronicCardDescription>
        </MetronicCardHeading>
        <ArtifactTypeBadge artifactType={artifact.artifactType} />
      </MetronicCardHeader>
      <MetronicCardContent className="space-y-5">
        <dl className="grid gap-3 text-sm">
          <DetailRow label="Status" value={formatArtifactStatus(artifact.status)} valueClassName={artifactStatusTone(artifact.status)} />
          <DetailRow label="Created" value={formatArtifactDate(artifact.createdAtUtc, dateTime)} />
          <DetailRow label="Producer" value={artifact.producer ?? "Not recorded"} />
          <DetailRow label="MIME type" value={artifact.mimeType ?? "Not recorded"} />
          <DetailRow label="Size" value={formatArtifactSize(artifact.sizeBytes)} />
          {artifact.metadata?.map((item) => (
            <DetailRow label={item.label} value={item.value} key={item.label} />
          ))}
        </dl>
      </MetronicCardContent>
      <MetronicCardFooter className="flex-wrap">
        <span className="text-xs text-muted-foreground">
          Download and open stay disabled until the secure artifact boundary is implemented.
        </span>
        <div className="flex flex-wrap gap-2">
          {actions.map((action) => (
            <ArtifactActionButton action={action} artifact={artifact} key={action.id} />
          ))}
        </div>
      </MetronicCardFooter>
    </MetronicCard>
  );
}

function ArtifactActionButton({
  action,
  artifact
}: {
  action: FoundationArtifactAction;
  artifact: FoundationArtifactDescriptor;
}) {
  const Icon = action.kind === "download" ? Download : action.kind === "open" ? ExternalLink : Eye;

  return (
    <MetronicButton
      disabled={action.disabled}
      onClick={() => action.onAction?.(artifact)}
      title={action.reason}
      type="button"
      variant="outline"
    >
      <Icon aria-hidden="true" />
      {action.label}
    </MetronicButton>
  );
}

function ArtifactTypeBadge({ artifactType }: { artifactType: FoundationArtifactDescriptor["artifactType"] }) {
  return (
    <span
      className={cn(
        "inline-flex h-7 shrink-0 items-center justify-center rounded-md border px-2 text-xs font-semibold",
        artifactTypeTone(artifactType)
      )}
    >
      {formatArtifactType(artifactType)}
    </span>
  );
}

function DetailRow({
  label,
  value,
  valueClassName
}: {
  label: string;
  value: ReactNode;
  valueClassName?: string;
}) {
  return (
    <div className="grid gap-1 rounded-md border border-border bg-muted/30 p-3">
      <dt className="text-xs font-medium uppercase tracking-normal text-muted-foreground">{label}</dt>
      <dd className={cn("break-words text-sm font-medium text-foreground", valueClassName)}>{value}</dd>
    </div>
  );
}

const defaultArtifactActions: FoundationArtifactAction[] = [
  {
    id: "view",
    label: "View",
    kind: "view",
    disabled: true,
    reason: "Use the bounded preview panel for supported artifact types."
  },
  {
    id: "download",
    label: "Download",
    kind: "download",
    disabled: true,
    reason: "Download is intentionally disabled until the secure download boundary is implemented."
  },
  {
    id: "open",
    label: "Open",
    kind: "open",
    disabled: true,
    reason: "Opening local or external artifact targets is deferred."
  }
];
