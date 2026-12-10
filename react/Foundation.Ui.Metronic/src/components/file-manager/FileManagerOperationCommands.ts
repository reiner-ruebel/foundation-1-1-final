import { useCallback, useState } from "react";
import type { MetronicFileManagerInteractionController } from "./FileManagerInteractionController";

/**
 * Generic, host-neutral commands presented by the File Manager. Hosts receive
 * opaque resource IDs only and must authorize every request server-side.
 */
export type MetronicFileManagerOperationKind =
  | "create-folder"
  | "rename"
  | "copy"
  | "move"
  | "delete";

export type MetronicFileManagerOperationRequest = {
  kind: MetronicFileManagerOperationKind;
  sourceIds: string[];
  targetId?: string;
  name?: string;
};

export type MetronicFileManagerOperationOutcome =
  | "success"
  | "conflict"
  | "rejected"
  | "forbidden"
  | "failed"
  | "partial";

/**
 * A bounded outcome code is intentional: browser callers must never receive
 * provider diagnostics, storage identifiers, or native paths.
 */
export type MetronicFileManagerOperationResult = {
  outcome: MetronicFileManagerOperationOutcome;
  code?: "cycle" | "invalid" | "unavailable";
};

/**
 * Optional presentation boundary for a host that has one-item reversible
 * recycle support. The identifiers remain opaque and are only UI hints; the
 * host must independently authorize the terminal request.
 */
export type MetronicFileManagerRecyclePresentation = {
  eligibleSourceIds: readonly string[];
};

/** Optional host label for irreversible logical removal. */
export type MetronicFileManagerRemovePresentation = {
  eligibleSourceIds: readonly string[];
};

export type MetronicFileManagerOperationCommands = {
  /** Capabilities are hints for presentation only and are not authority. */
  capabilities: Readonly<Record<string, readonly MetronicFileManagerOperationKind[]>>;
  /** Current explicit authorized paste/create destination, represented opaquely. */
  currentTargetId: string | null;
  /**
   * Optional host-owned compatibility hint for a clipboard source and target.
   * It can suppress structurally unsupported cross-workspace paste actions;
   * the server must still authorize every source and the target.
   */
  canPaste?: (request: {
    kind: "copy" | "move";
    sourceIds: readonly string[];
    targetId: string;
  }) => boolean;
  /** When supplied, Recycle is limited to one of these currently presented opaque items. */
  recyclePresentation?: MetronicFileManagerRecyclePresentation;
  /** When supplied, Delete is presented as irreversible Remove for these opaque items. */
  removePresentation?: MetronicFileManagerRemovePresentation;
  execute: (request: MetronicFileManagerOperationRequest) => Promise<MetronicFileManagerOperationResult>;
};

export type MetronicFileManagerOperationFeedback = {
  description: string;
  title: string;
  variant: "destructive" | "success" | "warning";
};

export type MetronicFileManagerOperationDialog =
  | { kind: "create-folder"; targetId: string }
  | { kind: "rename"; sourceId: string; value: string }
  | null;

export type MetronicFileManagerOperationController = {
  deleteSourceIds: string[] | null;
  dialog: MetronicFileManagerOperationDialog;
  isPending: boolean;
  isRecycleLimitedToOne: boolean;
  deleteActionLabel: "Delete" | "Recycle" | "Remove";
  can: (resourceId: string | null | undefined, kind: MetronicFileManagerOperationKind) => boolean;
  canPasteHere: boolean;
  clearDelete: () => void;
  closeDialog: () => void;
  copyOnly: (sourceId: string) => void;
  copySelected: () => void;
  cutOnly: (sourceId: string) => void;
  cutSelected: () => void;
  executeDelete: () => Promise<MetronicFileManagerOperationResult | null>;
  executeDialog: (name: string) => Promise<MetronicFileManagerOperationResult | null>;
  pasteHere: () => Promise<MetronicFileManagerOperationResult | null>;
  requestDelete: (sourceIds: readonly string[]) => void;
  requestNewFolder: () => void;
  requestRename: (sourceId: string, value: string) => void;
};

/**
 * This controller composes the existing one-selection interaction controller.
 * It never persists state, selects a target itself, mutates content
 * optimistically, or performs a browser request.
 */
export function useMetronicFileManagerOperationCommands(
  commands: MetronicFileManagerOperationCommands | undefined,
  selection: MetronicFileManagerInteractionController,
  onTerminalResult?: (request: MetronicFileManagerOperationRequest, result: MetronicFileManagerOperationResult) => void
): MetronicFileManagerOperationController {
  const [dialog, setDialog] = useState<MetronicFileManagerOperationDialog>(null);
  const [deleteSourceIds, setDeleteSourceIds] = useState<string[] | null>(null);
  const [isPending, setIsPending] = useState(false);

  const can = useCallback((resourceId: string | null | undefined, kind: MetronicFileManagerOperationKind) => {
    if (!resourceId || !commands?.capabilities[resourceId]?.includes(kind)) {
      return false;
    }

    const deletePresentation = commands.removePresentation ?? commands.recyclePresentation;
    return kind !== "delete" || !deletePresentation || deletePresentation.eligibleSourceIds.includes(resourceId);
  }, [commands]);

  const execute = useCallback(async (request: MetronicFileManagerOperationRequest) => {
    if (!commands || isPending) {
      return null;
    }

    setIsPending(true);
    try {
      const result = await commands.execute(request);
      const safeResult = isMetronicFileManagerOperationResult(result)
        ? result
        : { outcome: "failed" as const };
      if (safeResult.outcome === "success" && request.kind === "move") {
        selection.clearClipboard();
      }
      if (safeResult.outcome === "success" && request.kind === "copy") {
        selection.clearClipboard();
      }
      onTerminalResult?.(request, safeResult);
      return safeResult;
    } catch {
      const result: MetronicFileManagerOperationResult = { outcome: "failed" };
      onTerminalResult?.(request, result);
      return result;
    } finally {
      setIsPending(false);
    }
  }, [commands, isPending, onTerminalResult, selection]);

  const canPasteHere = (() => {
    const clipboard = selection.clipboard;
    const targetId = commands?.currentTargetId;
    if (!clipboard?.sourceIds.length || !targetId) return false;
    const kind = clipboard.kind === "copy" ? "copy" : "move";
    return can(targetId, kind) && (commands.canPaste?.({
      kind,
      sourceIds: clipboard.sourceIds,
      targetId
    }) ?? true);
  })();

  return {
    deleteSourceIds,
    dialog,
    isPending,
    isRecycleLimitedToOne: Boolean(commands?.recyclePresentation && !commands?.removePresentation),
    deleteActionLabel: commands?.removePresentation ? "Remove" : commands?.recyclePresentation ? "Recycle" : "Delete",
    can,
    canPasteHere,
    clearDelete: () => setDeleteSourceIds(null),
    closeDialog: () => !isPending && setDialog(null),
    copyOnly: (sourceId) => selection.copyOnly(sourceId),
    copySelected: () => selection.copySelected(),
    cutOnly: (sourceId) => selection.cutOnly(sourceId),
    cutSelected: () => selection.cutSelected(),
    executeDelete: async () => {
      if (!deleteSourceIds?.length) return null;
      const result = await execute({ kind: "delete", sourceIds: deleteSourceIds });
      if (result) setDeleteSourceIds(null);
      return result;
    },
    executeDialog: async (name) => {
      if (!dialog || !isSafeMetronicFileManagerName(name)) return null;
      const request = dialog.kind === "create-folder"
        ? { kind: "create-folder" as const, sourceIds: [], targetId: dialog.targetId, name: name.trim() }
        : { kind: "rename" as const, sourceIds: [dialog.sourceId], name: name.trim() };
      const result = await execute(request);
      if (result) setDialog(null);
      return result;
    },
    pasteHere: async () => {
      const clipboard = selection.clipboard;
      if (!clipboard?.sourceIds.length || !commands?.currentTargetId) return null;
      const kind = clipboard.kind === "copy" ? "copy" : "move";
      if (!canPasteHere) return null;
      return execute({ kind, sourceIds: clipboard.sourceIds, targetId: commands.currentTargetId });
    },
    requestDelete: (sourceIds) => {
      if (commands?.recyclePresentation && !commands.removePresentation && sourceIds.length !== 1) {
        return;
      }
      const allowed = sourceIds.filter((id) => can(id, "delete"));
      if (allowed.length === sourceIds.length && allowed.length) setDeleteSourceIds([...allowed]);
    },
    requestNewFolder: () => {
      if (commands?.currentTargetId && can(commands.currentTargetId, "create-folder")) {
        setDialog({ kind: "create-folder", targetId: commands.currentTargetId });
      }
    },
    requestRename: (sourceId, value) => {
      if (can(sourceId, "rename")) setDialog({ kind: "rename", sourceId, value });
    }
  };
}

export function getMetronicFileManagerOperationFeedback(
  request: MetronicFileManagerOperationRequest,
  result: MetronicFileManagerOperationResult
): MetronicFileManagerOperationFeedback {
  if (result.outcome === "success") {
    return { title: `${operationLabel(request.kind)} complete`, description: "The operation completed successfully.", variant: "success" };
  }
  if (result.outcome === "partial") {
    return { title: "Some changes completed", description: "Refresh the folder to see the current authorized result.", variant: "warning" };
  }
  if (result.code === "cycle") {
    return { title: "Operation not completed", description: "Can’t copy a folder into itself or one of its subfolders.", variant: "warning" };
  }
  if (result.outcome === "conflict") {
    return { title: "Conflict", description: "The folder changed before this request could be completed.", variant: "warning" };
  }
  if (result.outcome === "forbidden" || result.outcome === "rejected") {
    return { title: "Operation not allowed", description: "Your current access does not allow this request.", variant: "warning" };
  }
  return { title: "Operation failed", description: "The request could not be completed. Refresh and try again.", variant: "destructive" };
}

export function isSafeMetronicFileManagerName(value: string) {
  const name = value.trim();
  return Boolean(name && name.length <= 128 && name !== "." && name !== ".." &&
    !/[\\/:%\u0000-\u001f]/.test(name));
}

function isMetronicFileManagerOperationResult(value: unknown): value is MetronicFileManagerOperationResult {
  return Boolean(value && typeof value === "object" &&
    ["success", "conflict", "rejected", "forbidden", "failed", "partial"].includes((value as { outcome?: unknown }).outcome as string));
}

function operationLabel(kind: MetronicFileManagerOperationKind) {
  return ({
    "create-folder": "Create folder",
    rename: "Rename",
    copy: "Copy",
    move: "Move",
    delete: "Recycle"
  } as const)[kind];
}
