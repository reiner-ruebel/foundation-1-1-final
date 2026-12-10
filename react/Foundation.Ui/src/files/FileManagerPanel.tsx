import { Alert } from "../components/Alert";
import { Button } from "../components/Button";
import { Card } from "../components/Card";
import { LoadingState } from "../components/LoadingState";
import { TextInput } from "../components/TextInput";
import { FileListTable } from "./FileListTable";
import { FileUploadPanel } from "./FileUploadPanel";
import type { FoundationFileManagerPanelProps } from "./types";

export function FileManagerPanel({
  title = "File Manager",
  description = "Browse, upload, and download technical files.",
  files,
  totalCount,
  skip,
  take,
  searchText,
  group,
  defaultGroup = "Files",
  selectedFileId,
  isLoading = false,
  isUploading = false,
  isDownloadingFileId = null,
  isArchivingFileId = null,
  messages,
  permissions,
  unsupportedActionsNote,
  onSearchTextChange,
  onGroupChange,
  onRefresh,
  onUpload,
  onDownload,
  onArchive,
  onSelectFile,
  onPreviousPage,
  onNextPage
}: FoundationFileManagerPanelProps) {
  const canGoPrevious = skip > 0;
  const canGoNext = skip + take < totalCount;

  return (
    <div className="grid gap-4 xl:grid-cols-[360px_minmax(0,1fr)]">
      <FileUploadPanel
        canUpload={permissions?.canUpload}
        defaultGroup={defaultGroup}
        isUploading={isUploading}
        onUpload={onUpload}
      />

      <div className="grid content-start gap-4">
        {messages?.error ? <Alert severity="error" title="File Manager action failed" message={messages.error} /> : null}
        {messages?.success ? <Alert severity="success" title="File Manager update" message={messages.success} /> : null}

        <Card
          title={title}
          description={description}
          actions={
            <Button type="button" variant="secondary" isLoading={isLoading} onClick={onRefresh}>
              Refresh
            </Button>
          }
        >
          <div className="grid gap-4">
            <div className="grid gap-3 md:grid-cols-2">
              <TextInput
                label="Search files"
                placeholder="Name, title, description, owner..."
                value={searchText}
                onChange={(event) => onSearchTextChange(event.target.value)}
              />
              <TextInput
                label="Group / scope"
                placeholder={defaultGroup}
                value={group}
                onChange={(event) => onGroupChange(event.target.value)}
              />
            </div>

            {unsupportedActionsNote ? (
              <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-neutral-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]">
                {unsupportedActionsNote}
              </div>
            ) : null}

            {isLoading ? <LoadingState label="Loading files" /> : null}

            <FileListTable
              files={files}
              isArchivingFileId={isArchivingFileId}
              isDownloadingFileId={isDownloadingFileId}
              permissions={permissions}
              selectedFileId={selectedFileId}
              onArchive={onArchive}
              onDownload={onDownload}
              onSelectFile={onSelectFile}
            />

            <div className="flex flex-wrap items-center justify-between gap-3 text-sm text-[var(--foundation-color-text-muted)]">
              <span>
                Showing {files.length ? skip + 1 : 0}-{skip + files.length} of {totalCount}
              </span>
              <div className="flex gap-2">
                <Button type="button" variant="secondary" size="sm" disabled={!canGoPrevious} onClick={onPreviousPage}>
                  Previous
                </Button>
                <Button type="button" variant="secondary" size="sm" disabled={!canGoNext} onClick={onNextPage}>
                  Next
                </Button>
              </div>
            </div>
          </div>
        </Card>
      </div>
    </div>
  );
}
