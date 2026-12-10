import type { ReactNode } from "react";

export type FoundationArtifactType = "json" | "csv" | "png" | "markdown" | "unknown";

export type FoundationArtifactStatus = "available" | "pending" | "failed" | "archived";

export type FoundationArtifactAction = {
  id: string;
  label: string;
  kind: "view" | "download" | "open";
  disabled?: boolean;
  reason?: string;
  onAction?: (artifact: FoundationArtifactDescriptor) => void | Promise<void>;
};

export type FoundationArtifactMetadataItem = {
  label: string;
  value: ReactNode;
};

export type FoundationArtifactDescriptor = {
  id: string;
  artifactType: FoundationArtifactType;
  title: string;
  description?: string;
  status: FoundationArtifactStatus;
  createdAtUtc: string;
  producer?: string;
  contentRef?: string;
  mimeType?: string;
  sizeBytes?: number;
  actions?: FoundationArtifactAction[];
  metadata?: FoundationArtifactMetadataItem[];
};
