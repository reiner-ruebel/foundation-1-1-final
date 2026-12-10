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

export type FoundationArtifactImagePreview = {
  kind: "image";
  mimeType: string;
  dataUrl: string;
  originalSizeBytes: number;
  returnedBytes: number;
  truncated: boolean;
};

export type FoundationArtifactImagePreviewPanelProps = {
  title?: string;
  description?: string;
  descriptor?: FoundationArtifactDescriptor | null;
  isLoading?: boolean;
  errorMessage?: string | null;
  preview?: FoundationArtifactImagePreview | null;
  unsupportedMessage?: string | null;
  onRefresh?: () => void;
};

export function FoundationArtifactImagePreviewPanel({
  title = "Image preview",
  description = "Backend-mediated PNG preview rendered from a bounded data URL.",
  descriptor,
  isLoading,
  errorMessage,
  preview,
  unsupportedMessage,
  onRefresh
}: FoundationArtifactImagePreviewPanelProps) {
  const toolbar = onRefresh ? (
    <MetronicButton disabled={isLoading || !descriptor || Boolean(unsupportedMessage)} onClick={onRefresh} type="button" variant="outline">
      <RefreshCw aria-hidden="true" />
      Refresh
    </MetronicButton>
  ) : null;
  const dataUrlIsSafe = preview?.dataUrl.startsWith("data:image/png;base64,") ?? false;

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
            Select a PNG artifact descriptor to load a bounded image preview.
          </MetronicStateNotice>
        ) : unsupportedMessage ? (
          <MetronicStateNotice kind="empty" title="Preview not available">
            {unsupportedMessage}
          </MetronicStateNotice>
        ) : isLoading ? (
          <MetronicStateNotice kind="loading" title="Loading preview">
            Loading PNG preview from the backend image preview boundary.
          </MetronicStateNotice>
        ) : errorMessage ? (
          <MetronicStateNotice kind="error" title="Preview error">
            {errorMessage}
          </MetronicStateNotice>
        ) : preview && dataUrlIsSafe ? (
          <div className="space-y-4">
            {preview.truncated ? (
              <div className="rounded-md border border-yellow-300 bg-yellow-50 p-3 text-sm text-yellow-900">
                Image preview reports truncation. This UI does not render truncated PNG bytes as complete artifacts.
              </div>
            ) : null}
            <dl className="grid gap-3 text-sm sm:grid-cols-3">
              <PreviewMetadata label="MIME type" value={preview.mimeType} />
              <PreviewMetadata label="Returned" value={formatArtifactSize(preview.returnedBytes)} />
              <PreviewMetadata label="Original" value={formatArtifactSize(preview.originalSizeBytes)} />
            </dl>
            <div className="flex min-h-64 items-center justify-center rounded-md border border-border bg-muted/30 p-4">
              <img
                alt={`${descriptor.title} preview`}
                className="max-h-[32rem] w-full object-contain"
                decoding="async"
                loading="eager"
                src={preview.dataUrl}
                style={{ imageRendering: "pixelated", width: "100%" }}
              />
            </div>
          </div>
        ) : preview ? (
          <MetronicStateNotice kind="error" title="Preview error">
            Image preview payload is not a PNG data URL.
          </MetronicStateNotice>
        ) : (
          <MetronicStateNotice kind="empty" title="Preview not loaded">
            Select a PNG artifact to load a bounded image preview.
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
