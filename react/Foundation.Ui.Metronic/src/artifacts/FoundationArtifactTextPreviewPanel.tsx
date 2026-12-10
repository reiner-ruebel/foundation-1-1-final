import { RefreshCw } from "lucide-react";
import { MetronicButton } from "../components/ui/Button";
import {
  MetronicCard,
  MetronicCardContent,
  MetronicCardDescription,
  MetronicCardHeader,
  MetronicCardHeading,
  MetronicCardTitle,
  MetronicCardToolbar
} from "../components/ui/Card";
import { MetronicStateNotice } from "../components/ui/StateNotice";
import { formatArtifactSize } from "./artifactFormatters";
import type { FoundationArtifactDescriptor } from "./artifactTypes";

export type FoundationArtifactTextPreview = {
  kind: "text";
  text: string;
  encoding: string;
  mimeType?: string | null;
  originalSizeBytes: number;
  returnedBytes: number;
  truncated: boolean;
};

export type FoundationArtifactTextPreviewPanelProps = {
  title?: string;
  description?: string;
  isLoading?: boolean;
  errorMessage?: string | null;
  preview?: FoundationArtifactTextPreview | null;
  descriptor?: FoundationArtifactDescriptor | null;
  unsupportedMessage?: string | null;
  onRefresh?: () => void;
};

export function FoundationArtifactTextPreviewPanel({
  title = "Text preview",
  description = "Backend-mediated artifact preview rendered as escaped text.",
  isLoading,
  errorMessage,
  preview,
  descriptor,
  unsupportedMessage,
  onRefresh
}: FoundationArtifactTextPreviewPanelProps) {
  const toolbar = onRefresh ? (
    <MetronicButton disabled={isLoading || !descriptor || Boolean(unsupportedMessage)} onClick={onRefresh} type="button" variant="outline">
      <RefreshCw aria-hidden="true" />
      Refresh
    </MetronicButton>
  ) : null;

  return (
    <MetronicCard>
      <MetronicCardHeader>
        <MetronicCardHeading>
          <MetronicCardTitle>{title}</MetronicCardTitle>
          <MetronicCardDescription>{description}</MetronicCardDescription>
        </MetronicCardHeading>
        {toolbar ? <MetronicCardToolbar>{toolbar}</MetronicCardToolbar> : null}
      </MetronicCardHeader>
      <MetronicCardContent className="space-y-4">
        {!descriptor ? (
          <MetronicStateNotice kind="empty" title="No artifact selected">
            Select an artifact descriptor to load a bounded text preview.
          </MetronicStateNotice>
        ) : unsupportedMessage ? (
          <MetronicStateNotice kind="empty" title="Preview not available">
            {unsupportedMessage}
          </MetronicStateNotice>
        ) : isLoading ? (
          <MetronicStateNotice kind="loading" title="Loading preview">
            Loading text preview from the backend preview boundary.
          </MetronicStateNotice>
        ) : errorMessage ? (
          <MetronicStateNotice kind="error" title="Preview error">
            {errorMessage}
          </MetronicStateNotice>
        ) : preview ? (
          <div className="space-y-4">
            {preview.truncated ? (
              <div className="rounded-md border border-yellow-300 bg-yellow-50 p-3 text-sm text-yellow-900">
                Preview truncated at {formatArtifactSize(preview.returnedBytes)}. The full artifact is not downloaded by this UI.
              </div>
            ) : null}
            <dl className="grid gap-3 text-sm sm:grid-cols-3">
              <PreviewMetadata label="MIME type" value={preview.mimeType ?? descriptor.mimeType ?? "Not recorded"} />
              <PreviewMetadata label="Encoding" value={preview.encoding} />
              <PreviewMetadata
                label="Size"
                value={`${formatArtifactSize(preview.returnedBytes)} of ${formatArtifactSize(preview.originalSizeBytes)}`}
              />
            </dl>
            <pre className="max-h-[32rem] max-w-full overflow-auto whitespace-pre rounded-md border border-border bg-muted/30 p-4 text-[0.8125rem] leading-6 text-foreground">
              <code>{preview.text}</code>
            </pre>
          </div>
        ) : (
          <MetronicStateNotice kind="empty" title="Preview not loaded">
            Select a previewable text artifact to load a bounded preview.
          </MetronicStateNotice>
        )}
      </MetronicCardContent>
    </MetronicCard>
  );
}

function PreviewMetadata({ label, value }: { label: string; value: string }) {
  return (
    <div className="grid gap-1 rounded-md border border-border bg-muted/30 p-3">
      <dt className="text-xs font-medium uppercase tracking-normal text-muted-foreground">{label}</dt>
      <dd className="break-words text-sm font-medium text-foreground">{value}</dd>
    </div>
  );
}
