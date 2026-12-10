import type { ReactNode } from "react";

export type FoundationFileItem = {
  id: string;
  name: string;
  title?: string | null;
  description?: string | null;
  extension?: string | null;
  mimeType?: string | null;
  sizeBytes?: number | null;
  createdAtUtc?: string | null;
  updatedAtUtc?: string | null;
  ownerName?: string | null;
  companyName?: string | null;
  group?: string | null;
  status?: string | number | null;
  storageKind?: string | number | null;
  isFolder?: boolean;
};

export type FoundationFileUploadInput = {
  file: File;
  title?: string;
  description?: string;
  group?: string;
};

export type FoundationFileManagerMessages = {
  error?: string | null;
  success?: string | null;
};

export type FoundationFileManagerPermissions = {
  canUpload?: boolean;
  canDownload?: boolean;
  canArchive?: boolean;
};

export type FoundationFileManagerPanelProps = {
  title?: string;
  description?: string;
  files: FoundationFileItem[];
  totalCount: number;
  skip: number;
  take: number;
  searchText: string;
  group: string;
  defaultGroup?: string;
  selectedFileId?: string | null;
  isLoading?: boolean;
  isUploading?: boolean;
  isDownloadingFileId?: string | null;
  isArchivingFileId?: string | null;
  messages?: FoundationFileManagerMessages;
  permissions?: FoundationFileManagerPermissions;
  unsupportedActionsNote?: ReactNode;
  onSearchTextChange: (value: string) => void;
  onGroupChange: (value: string) => void;
  onRefresh: () => void;
  onUpload: (input: FoundationFileUploadInput) => void | Promise<void>;
  onDownload: (file: FoundationFileItem) => void | Promise<void>;
  onArchive?: (file: FoundationFileItem) => void | Promise<void>;
  onSelectFile?: (file: FoundationFileItem) => void;
  onPreviousPage: () => void;
  onNextPage: () => void;
};
