import { useEffect, useId, useMemo, useReducer, useRef, useState, type ChangeEvent, type DragEvent, type KeyboardEvent } from "react";
import { UploadCloud, X } from "lucide-react";
import { MetronicButton } from "../ui/Button";
import { MetronicFileTypeIcon } from "../ui/FileTypeIcon";
import {
  MetronicModal,
  MetronicModalBody,
  MetronicModalContent,
  MetronicModalDescription,
  MetronicModalFooter,
  MetronicModalHeader,
  MetronicModalTitle
} from "../ui/Modal";
import { MetronicProgress } from "../ui/Progress";

export type MetronicFileManagerUploadProgress = {
  loadedBytes: number;
  percent: number | null;
  totalBytes: number | null;
};

export type MetronicFileManagerUploadPresentation = {
  allowedExtensions: readonly string[];
  allowedTypeLabels: readonly string[];
  destinationLabel: string;
  maxAggregateBytes: number;
  maxItemCount: number;
};

export type MetronicFileManagerUploadTerminalState = "accepted" | "cancelled" | "failed" | "forbidden" | "rejected";

export type MetronicFileManagerUploadResult = {
  acceptedCount?: number;
  state: Exclude<MetronicFileManagerUploadTerminalState, "cancelled">;
};

export type MetronicFileManagerUploadModalProps = {
  onOpenChange: (open: boolean) => void;
  onTerminal?: (result: MetronicFileManagerUploadResult | { state: "cancelled" }) => void | Promise<void>;
  onUpload: (
    files: readonly File[],
    context: { onProgress: (progress: MetronicFileManagerUploadProgress) => void; signal: AbortSignal }
  ) => Promise<MetronicFileManagerUploadResult>;
  open: boolean;
  presentation: MetronicFileManagerUploadPresentation;
  /** Optional invoking command for deterministic focus return after close. */
  returnFocusTarget?: HTMLElement | null;
};

type MetronicFileManagerUploadQueueEntry = {
  extension: string | null;
  file: File;
  id: string;
  preflight: "ready" | "type-not-allowed";
};

type MetronicFileManagerUploadPhase = "idle" | "refreshing" | "sending";
type MetronicFileManagerUploadTerminal = MetronicFileManagerUploadResult | { state: "cancelled" };
type MetronicFileManagerUploadDisplayTerminal = MetronicFileManagerUploadTerminal | { state: "refresh-failed" };

export type MetronicFileManagerUploadQueueState = {
  feedback: string | null;
  items: readonly MetronicFileManagerUploadQueueEntry[];
};

export type MetronicFileManagerUploadQueueAction =
  | { files: readonly File[]; kind: "add"; presentation: MetronicFileManagerUploadPresentation }
  | { id: string; kind: "remove"; presentation: MetronicFileManagerUploadPresentation }
  | { kind: "reset" }
  | { kind: "revalidate"; presentation: MetronicFileManagerUploadPresentation };

const emptyQueue: MetronicFileManagerUploadQueueState = { feedback: null, items: [] };

/**
 * Local metadata-only preflight. It never reads a selected file's content and
 * the host must still authorize and validate every submission on the server.
 */
export function reduceMetronicFileManagerUploadQueue(
  state: MetronicFileManagerUploadQueueState,
  action: MetronicFileManagerUploadQueueAction
): MetronicFileManagerUploadQueueState {
  if (action.kind === "reset") return emptyQueue;

  if (action.kind === "remove") {
    return validateQueue({ feedback: null, items: state.items.filter((item) => item.id !== action.id) }, action.presentation);
  }

  if (action.kind === "revalidate") {
    return validateQueue(state, action.presentation);
  }

  if (!action.files.length) {
    return { ...state, feedback: "Choose at least one file to add to the queue." };
  }

  const existing = new Set(state.items.map((item) => fileIdentity(item.file)));
  let duplicateIgnored = false;
  const additions = action.files.flatMap((file) => {
    const identity = fileIdentity(file);
    if (existing.has(identity)) {
      duplicateIgnored = true;
      return [];
    }
    existing.add(identity);
    return [{
      extension: extensionFor(file.name),
      file,
      id: `${identity}-${Math.random().toString(36).slice(2)}`,
      preflight: "ready" as const
    }];
  });
  const validated = validateQueue({ feedback: duplicateIgnored ? "Duplicate files were not added to the queue." : null, items: [...state.items, ...additions] }, action.presentation);
  return duplicateIgnored && !validated.feedback ? { ...validated, feedback: "Duplicate files were not added to the queue." } : validated;
}

/**
 * A host-neutral File Manager upload modal. Progress is limited to browser
 * request bytes and terminal results remain batch-level server outcomes.
 */
export function MetronicFileManagerUploadModal({
  onOpenChange,
  onTerminal,
  onUpload,
  open,
  presentation,
  returnFocusTarget
}: MetronicFileManagerUploadModalProps) {
  const inputId = useId();
  const pickerRef = useRef<HTMLInputElement>(null);
  const focusReturnRef = useRef<HTMLElement | null>(null);
  const abortRef = useRef<AbortController | null>(null);
  const [queue, dispatch] = useReducer(reduceMetronicFileManagerUploadQueue, emptyQueue);
  const [phase, setPhase] = useState<MetronicFileManagerUploadPhase>("idle");
  const [progress, setProgress] = useState<MetronicFileManagerUploadProgress | null>(null);
  const [terminal, setTerminal] = useState<MetronicFileManagerUploadDisplayTerminal | null>(null);

  const blockingFeedback = useMemo(() => queueBlockingFeedback(queue.items, presentation), [presentation, queue.items]);
  const queueFeedback = blockingFeedback ?? queue.feedback;
  const acceptedExtensions = useMemo(
    () => presentation.allowedExtensions.map(normalizeExtension).filter((extension): extension is string => Boolean(extension)),
    [presentation.allowedExtensions]
  );
  const aggregatePercent = progress?.percent ?? 0;
  const perFileProgress = useMemo(
    () => derivePerFileProgress(queue.items, progress?.percent ?? null),
    [progress?.percent, queue.items]
  );
  const isSending = phase === "sending";
  const isTerminalRefreshing = phase === "refreshing";
  const isRefreshFailed = terminal?.state === "refresh-failed";
  const canInteract = phase === "idle" && !isRefreshFailed;
  const canClose = phase === "idle" && !isRefreshFailed;

  useEffect(() => {
    dispatch({ kind: "revalidate", presentation });
  }, [presentation]);

  useEffect(() => {
    if (open) {
      focusReturnRef.current = returnFocusTarget ?? (document.activeElement instanceof HTMLElement ? document.activeElement : null);
      return;
    }

    if (phase === "idle") {
      dispatch({ kind: "reset" });
      setProgress(null);
      setTerminal(null);
    }
  }, [open, phase, returnFocusTarget]);

  useEffect(() => () => abortRef.current?.abort(), []);

  const addFiles = (files: FileList | readonly File[]) => {
    if (!canInteract) return;
    dispatch({ files: Array.from(files), kind: "add", presentation });
    setTerminal(null);
  };

  const onPickerChange = (event: ChangeEvent<HTMLInputElement>) => {
    if (event.target.files) addFiles(event.target.files);
    event.target.value = "";
  };

  const onDrop = (event: DragEvent<HTMLDivElement>) => {
    event.preventDefault();
    if (canInteract && event.dataTransfer.files.length) addFiles(event.dataTransfer.files);
  };

  const openPicker = () => {
    if (canInteract) pickerRef.current?.click();
  };

  const onPickerKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      openPicker();
    }
  };

  const close = () => {
    if (canClose) onOpenChange(false);
  };

  const submit = async () => {
    if (!canInteract) return;
    if (!queue.items.length) {
      dispatch({ files: [], kind: "add", presentation });
      return;
    }
    if (blockingFeedback) return;

    const controller = new AbortController();
    abortRef.current = controller;
    setPhase("sending");
    setTerminal(null);
    setProgress({ loadedBytes: 0, percent: 0, totalBytes: null });
    let result: MetronicFileManagerUploadResult | { state: "cancelled" };
    try {
      result = await onUpload(queue.items.map((item) => item.file), {
        signal: controller.signal,
        onProgress: setProgress
      });
      if (!isTerminalResult(result)) result = { state: "failed" };
    } catch (reason) {
      result = isAbortError(reason) ? { state: "cancelled" } : { state: "failed" };
    } finally {
      abortRef.current = null;
      setPhase("refreshing");
    }

    try {
      await onTerminal?.(result);
      if (result.state === "accepted") {
        dispatch({ kind: "reset" });
        setProgress(null);
      }
      setTerminal(result);
    } catch {
      setTerminal({ state: "refresh-failed" });
    } finally {
      setPhase("idle");
    }
  };

  const cancelRequest = () => {
    if (isSending) {
      abortRef.current?.abort();
      return;
    }
    close();
  };

  const terminalFeedback = terminal ? getTerminalFeedback(terminal) : null;

  return (
    <MetronicModal open={open} onOpenChange={(nextOpen) => { if (!nextOpen) close(); }}>
      <MetronicModalContent
        close={canClose}
        closeLabel="Close upload"
        disableDismiss={!canClose}
        size="md"
        onCloseAutoFocus={(event) => {
          event.preventDefault();
          focusReturnRef.current?.focus();
        }}
      >
        <MetronicModalHeader>
          <MetronicModalTitle>Upload files</MetronicModalTitle>
          <MetronicModalDescription>Upload to {presentation.destinationLabel}. {describeLimits(presentation)}</MetronicModalDescription>
        </MetronicModalHeader>
        <MetronicModalBody>
          <div className="grid min-w-0 gap-4" data-slot="file-manager-upload-modal">
            <input
              ref={pickerRef}
              accept={acceptedExtensions.join(",") || undefined}
              aria-label="Choose files to upload"
              className="sr-only"
              disabled={!canInteract}
              id={inputId}
              multiple
              type="file"
              onChange={onPickerChange}
            />
            <div
              aria-describedby={`${inputId}-help`}
              aria-label="Choose files or drop them here"
              aria-disabled={!canInteract}
              className={`flex min-h-36 max-w-full flex-col items-center justify-center gap-2 rounded-lg border border-dashed border-input bg-muted/30 px-4 py-6 text-center outline-none transition-colors focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 ${canInteract ? "cursor-pointer hover:bg-accent/40" : "cursor-default"}`}
              data-slot="file-manager-upload-dropzone"
              role="button"
              tabIndex={0}
              onClick={openPicker}
              onDragOver={(event) => event.preventDefault()}
              onDrop={onDrop}
              onKeyDown={onPickerKeyDown}
            >
              <UploadCloud aria-hidden="true" className="size-8 text-muted-foreground" />
              <span className="font-medium">Choose files or drop them here</span>
              <span className="text-sm text-muted-foreground" id={`${inputId}-help`}>Use Enter or Space to open the file picker.</span>
            </div>
            <p className="text-sm text-muted-foreground">Allowed types: {presentation.allowedTypeLabels.length ? presentation.allowedTypeLabels.join(", ") : "No file types are currently available."}</p>
            {queue.items.length ? (
              <ul aria-label="Selected files" className="divide-y divide-border overflow-hidden rounded-lg border border-border">
                {queue.items.map((item, index) => <QueueItem key={item.id} item={item} isRefreshing={isTerminalRefreshing} isSending={isSending} sentPercent={perFileProgress[index]} showRemove={!isTerminalRefreshing && !isRefreshFailed} onRemove={() => dispatch({ id: item.id, kind: "remove", presentation })} />)}
              </ul>
            ) : <p className="text-sm text-muted-foreground">No files selected.</p>}
            {isSending ? (
              <div aria-label="Browser request progress" className="grid gap-2" data-slot="file-manager-upload-progress">
                <div className="flex justify-between gap-3 text-sm"><span>Browser request progress</span><span>{progress?.percent === null ? "Sending" : `${aggregatePercent}%`}</span></div>
                <MetronicProgress value={aggregatePercent} />
                <p className="text-xs text-muted-foreground">This shows browser request progress only. Server checks and availability are confirmed by the final response.</p>
              </div>
            ) : null}
            {isTerminalRefreshing ? <p aria-live="polite" className="rounded-md bg-muted px-3 py-2 text-sm" data-slot="file-manager-upload-refreshing">Refreshing the current folder before another action can be taken.</p> : null}
            {queueFeedback ? <p aria-live="polite" className="rounded-md bg-warning/10 px-3 py-2 text-sm text-warning-foreground" data-slot="file-manager-upload-preflight">{queueFeedback}</p> : null}
            {terminalFeedback ? <p aria-live="polite" className="rounded-md bg-muted px-3 py-2 text-sm" data-slot="file-manager-upload-terminal">{terminalFeedback}</p> : null}
          </div>
        </MetronicModalBody>
        <MetronicModalFooter>
          {terminal && terminal.state !== "accepted" && terminal.state !== "refresh-failed" ? <MetronicButton disabled={Boolean(blockingFeedback) || !queue.items.length} type="button" onClick={() => void submit()}>Retry all files</MetronicButton> : null}
          {terminal?.state === "accepted" ? <MetronicButton type="button" onClick={close}>Close</MetronicButton> : null}
          {!terminal && !isTerminalRefreshing ? <MetronicButton type="button" variant="outline" onClick={cancelRequest}>{isSending ? "Cancel upload" : "Cancel"}</MetronicButton> : null}
          {!terminal && phase === "idle" ? <MetronicButton disabled={Boolean(blockingFeedback) || !queue.items.length} type="button" onClick={() => void submit()}>Upload</MetronicButton> : null}
        </MetronicModalFooter>
      </MetronicModalContent>
    </MetronicModal>
  );
}

function QueueItem({
  isRefreshing,
  isSending,
  item,
  onRemove,
  sentPercent,
  showRemove
}: {
  isRefreshing: boolean;
  isSending: boolean;
  item: MetronicFileManagerUploadQueueEntry;
  onRemove: () => void;
  sentPercent: number | null;
  showRemove: boolean;
}) {
  return (
    <li className="flex min-w-0 items-center gap-3 px-3 py-2" data-slot="file-manager-upload-queue-item">
      <MetronicFileTypeIcon extension={item.extension} mimeType={item.file.type} size="sm" />
      <div className="min-w-0 flex-1">
        <p className="truncate text-sm font-medium" title={item.file.name}>{item.file.name}</p>
        <p className="text-xs text-muted-foreground">{formatBytes(item.file.size)} · {item.preflight === "ready" ? isSending ? sentPercent === null ? "Sending in this browser request" : `${sentPercent}% sent in this browser request` : isRefreshing ? "Refreshing the current folder" : "Ready" : "Type not allowed"}</p>
      </div>
      {showRemove ? <MetronicButton aria-label={`Remove ${item.file.name}`} disabled={isSending} mode="icon" size="sm" type="button" variant="ghost" onClick={onRemove}>
        <X aria-hidden="true" />
      </MetronicButton> : null}
    </li>
  );
}

function validateQueue(
  state: MetronicFileManagerUploadQueueState,
  presentation: MetronicFileManagerUploadPresentation
): MetronicFileManagerUploadQueueState {
  const allowed = new Set(presentation.allowedExtensions.map(normalizeExtension).filter((extension): extension is string => Boolean(extension)));
  return {
    ...state,
    items: state.items.map((item) => ({
      ...item,
      preflight: allowed.has(normalizeExtension(item.extension) ?? "") ? "ready" : "type-not-allowed"
    }))
  };
}

function queueBlockingFeedback(
  items: readonly MetronicFileManagerUploadQueueEntry[],
  presentation: MetronicFileManagerUploadPresentation
) {
  const allowed = new Set(presentation.allowedExtensions.map(normalizeExtension).filter((extension): extension is string => Boolean(extension)));
  if (items.some((item) => !allowed.has(normalizeExtension(item.extension) ?? ""))) return "Remove files whose declared extension is not allowed.";
  if (items.length > presentation.maxItemCount) return `Choose no more than ${presentation.maxItemCount} files for one request.`;
  const aggregateBytes = items.reduce((total, item) => total + item.file.size, 0);
  if (aggregateBytes > presentation.maxAggregateBytes) return `Selected files exceed the ${formatBytes(presentation.maxAggregateBytes)} request limit.`;
  return null;
}

function getTerminalFeedback(result: MetronicFileManagerUploadDisplayTerminal) {
  if (result.state === "refresh-failed") return "The current folder could not be refreshed. No further upload action is available.";
  if (result.state === "accepted") return result.acceptedCount === 1 ? "One file was accepted." : `${result.acceptedCount ?? 0} files were accepted.`;
  if (result.state === "cancelled") return "The browser request was cancelled. The current folder has been refreshed.";
  if (result.state === "forbidden") return "You no longer have permission to upload to this folder.";
  if (result.state === "rejected") return "The selected batch was not accepted.";
  return "The upload could not be completed.";
}

function isTerminalResult(value: MetronicFileManagerUploadResult): value is MetronicFileManagerUploadResult {
  return value.state === "accepted" || value.state === "rejected" || value.state === "forbidden" || value.state === "failed";
}

function isAbortError(reason: unknown) {
  return reason instanceof DOMException && reason.name === "AbortError";
}

function describeLimits(presentation: MetronicFileManagerUploadPresentation) {
  return `Up to ${presentation.maxItemCount} files and ${formatBytes(presentation.maxAggregateBytes)} total per request.`;
}

function derivePerFileProgress(items: readonly MetronicFileManagerUploadQueueEntry[], aggregatePercent: number | null) {
  if (aggregatePercent === null) return items.map(() => null);
  const aggregateBytes = items.reduce((total, item) => total + item.file.size, 0);
  if (aggregateBytes <= 0) return items.map(() => 0);

  const sentAcrossFiles = aggregateBytes * Math.max(0, Math.min(100, aggregatePercent)) / 100;
  let sentBefore = 0;
  return items.map((item) => {
    const sentForItem = Math.max(0, Math.min(item.file.size, sentAcrossFiles - sentBefore));
    sentBefore += item.file.size;
    return item.file.size > 0 ? Math.round((sentForItem / item.file.size) * 100) : 100;
  });
}

function extensionFor(fileName: string) {
  const index = fileName.lastIndexOf(".");
  return index > 0 && index < fileName.length - 1 ? fileName.slice(index) : null;
}

function normalizeExtension(extension: string | null | undefined) {
  const normalized = extension?.trim().toLocaleLowerCase();
  return normalized ? normalized.startsWith(".") ? normalized : `.${normalized}` : null;
}

function fileIdentity(file: File) {
  return `${file.name}\u0000${file.size}\u0000${file.lastModified}\u0000${file.type}`;
}

function formatBytes(bytes: number) {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${Math.ceil(bytes / 1024)} KiB`;
  return `${Math.round((bytes / (1024 * 1024)) * 10) / 10} MiB`;
}
