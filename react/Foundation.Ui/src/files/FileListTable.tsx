import { Archive, Download } from "lucide-react";
import { BasicTable } from "../components/BasicTable";
import { Button } from "../components/Button";
import { StatusBadge } from "../components/StatusBadge";
import { useFoundationDateTime } from "../dateTime/FoundationDateTime";
import {
  fileStatusLabel,
  fileStatusSeverity,
  formatFileDateTime,
  formatFileNullable,
  formatFileSize
} from "./fileFormatters";
import type { FoundationFileItem, FoundationFileManagerPermissions } from "./types";

type FileListTableProps = {
  files: FoundationFileItem[];
  selectedFileId?: string | null;
  permissions?: FoundationFileManagerPermissions;
  isDownloadingFileId?: string | null;
  isArchivingFileId?: string | null;
  onSelectFile?: (file: FoundationFileItem) => void;
  onDownload: (file: FoundationFileItem) => void | Promise<void>;
  onArchive?: (file: FoundationFileItem) => void | Promise<void>;
};

export function FileListTable({
  files,
  selectedFileId,
  permissions,
  isDownloadingFileId,
  isArchivingFileId,
  onSelectFile,
  onDownload,
  onArchive
}: FileListTableProps) {
  const dateTime = useFoundationDateTime();
  const canDownload = permissions?.canDownload ?? true;
  const canArchive = permissions?.canArchive ?? true;

  return (
    <BasicTable
      rows={files}
      emptyTitle="No files found"
      getRowKey={(file) => file.id}
      columns={[
        {
          key: "name",
          header: "Name",
          render: (file) => (
            <button
              className="max-w-md text-left font-medium text-[var(--foundation-color-primary)] hover:underline"
              type="button"
              onClick={() => onSelectFile?.(file)}
            >
              <span className="break-words">{file.name}</span>
              {selectedFileId === file.id ? (
                <span className="ml-2 text-xs text-[var(--foundation-color-text-subtle)]">(selected)</span>
              ) : null}
            </button>
          )
        },
        {
          key: "type",
          header: "Type",
          render: (file) => formatFileNullable(file.extension ?? file.mimeType ?? (file.isFolder ? "Folder" : null))
        },
        {
          key: "size",
          header: "Size",
          render: (file) => formatFileSize(file.sizeBytes)
        },
        {
          key: "created",
          header: "Created",
          render: (file) => formatFileDateTime(file.createdAtUtc, dateTime)
        },
        {
          key: "updated",
          header: "Updated",
          render: (file) => formatFileDateTime(file.updatedAtUtc, dateTime)
        },
        {
          key: "owner",
          header: "Owner / scope",
          render: (file) => (
            <div>
              <p>{formatFileNullable(file.ownerName ?? file.companyName)}</p>
              <p className="text-xs text-[var(--foundation-color-text-subtle)]">{formatFileNullable(file.group)}</p>
            </div>
          )
        },
        {
          key: "status",
          header: "Status",
          render: (file) => (
            <StatusBadge label={fileStatusLabel(file.status)} severity={fileStatusSeverity(file.status)} />
          )
        },
        {
          key: "actions",
          header: "Actions",
          render: (file) => (
            <div className="flex flex-wrap gap-2">
              <Button
                icon={<Download className="h-4 w-4" />}
                isLoading={isDownloadingFileId === file.id}
                size="sm"
                type="button"
                variant="secondary"
                disabled={!canDownload}
                onClick={() => onDownload(file)}
              >
                Download
              </Button>
              {onArchive ? (
                <Button
                  icon={<Archive className="h-4 w-4" />}
                  isLoading={isArchivingFileId === file.id}
                  size="sm"
                  type="button"
                  variant="danger"
                  disabled={!canArchive}
                  onClick={() => onArchive(file)}
                >
                  Archive
                </Button>
              ) : null}
            </div>
          )
        }
      ]}
    />
  );
}
