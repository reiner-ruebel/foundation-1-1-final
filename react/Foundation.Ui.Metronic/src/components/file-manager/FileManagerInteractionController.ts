import { useEffect, useMemo, useReducer, useRef } from "react";

/**
 * Opaque, in-memory interaction state for an authorized File Manager result.
 *
 * This controller deliberately knows nothing about names, paths, hosts,
 * permissions, or operations. Clipboard intent is only a future copy/cut
 * request; it neither selects a paste target nor executes an operation.
 * Nothing here reads or writes browser or server storage.
 */
export type MetronicFileManagerClipboardIntent = {
  kind: "copy" | "cut";
  sourceIds: string[];
};

export type MetronicFileManagerInteractionState = {
  authorizedResourceIds: string[];
  selectedIds: string[];
  clipboard: MetronicFileManagerClipboardIntent | null;
};

export type MetronicFileManagerInteractionAction =
  | { type: "reconcile"; authorizedResourceIds: readonly string[]; sessionChanged?: boolean }
  | { type: "replace-selection"; selectedIds: readonly string[] }
  | { type: "toggle"; resourceId: string }
  | { type: "select-range"; resourceId: string }
  | { type: "select-all" }
  | { type: "select-none" }
  | { type: "invert-selection" }
  | { type: "copy-selected" }
  | { type: "cut-selected" }
  | { type: "replace-and-capture"; kind: MetronicFileManagerClipboardIntent["kind"]; selectedIds: readonly string[] }
  | { type: "clear-clipboard" };

export type MetronicFileManagerInteractionController = {
  authorizedResourceIds: string[];
  selectedIds: string[];
  clipboard: MetronicFileManagerClipboardIntent | null;
  replaceSelection: (selectedIds: readonly string[]) => void;
  toggle: (resourceId: string) => void;
  selectRange: (resourceId: string) => void;
  selectAll: () => void;
  selectNone: () => void;
  invertSelection: () => void;
  copySelected: () => void;
  copyOnly: (resourceId: string) => void;
  cutSelected: () => void;
  cutOnly: (resourceId: string) => void;
  clearClipboard: () => void;
};

export type UseMetronicFileManagerInteractionOptions = {
  /** The current, ordered authorized result IDs. */
  authorizedResourceIds: readonly string[];
  /** An opaque folder ID that triggers current-result selection reconciliation. */
  currentFolderId?: string | null;
  /** An opaque host session token compared only in memory. */
  sessionIdentity?: string | null;
};

export function createMetronicFileManagerInteractionState(
  authorizedResourceIds: readonly string[]
): MetronicFileManagerInteractionState {
  return {
    authorizedResourceIds: normalizeAuthorizedIds(authorizedResourceIds),
    selectedIds: [],
    clipboard: null
  };
}

export function reduceMetronicFileManagerInteraction(
  state: MetronicFileManagerInteractionState,
  action: MetronicFileManagerInteractionAction
): MetronicFileManagerInteractionState {
  switch (action.type) {
    case "reconcile":
      return reconcile(
        state,
        action.authorizedResourceIds,
        Boolean(action.sessionChanged),
        Boolean(action.sessionChanged)
      );
    case "replace-selection":
      return { ...state, selectedIds: selectAuthorized(state.authorizedResourceIds, action.selectedIds) };
    case "toggle":
      return toggle(state, action.resourceId);
    case "select-range":
      return selectRange(state, action.resourceId);
    case "select-all":
      return { ...state, selectedIds: [...state.authorizedResourceIds] };
    case "select-none":
      return { ...state, selectedIds: [] };
    case "invert-selection":
      return {
        ...state,
        selectedIds: state.authorizedResourceIds.filter((resourceId) => !state.selectedIds.includes(resourceId))
      };
    case "copy-selected":
      return captureClipboard(state, "copy");
    case "cut-selected":
      return captureClipboard(state, "cut");
    case "replace-and-capture":
      return replaceAndCaptureClipboard(state, action.selectedIds, action.kind);
    case "clear-clipboard":
      return state.clipboard ? { ...state, clipboard: null } : state;
  }
}

/**
 * React adapter for the controller. The supplied session token is compared
 * locally only and is never included in the controller's public state.
 */
export function useMetronicFileManagerInteraction({
  authorizedResourceIds,
  currentFolderId,
  sessionIdentity
}: UseMetronicFileManagerInteractionOptions): MetronicFileManagerInteractionController {
  const [state, dispatch] = useReducer(
    reduceMetronicFileManagerInteraction,
    authorizedResourceIds,
    createMetronicFileManagerInteractionState
  );
  const previousSessionIdentity = useRef(sessionIdentity);

  useEffect(() => {
    const sessionChanged = previousSessionIdentity.current !== sessionIdentity;
    previousSessionIdentity.current = sessionIdentity;
    dispatch({ type: "reconcile", authorizedResourceIds, sessionChanged });
  }, [authorizedResourceIds, currentFolderId, sessionIdentity]);

  return useMemo(() => ({
    authorizedResourceIds: state.authorizedResourceIds,
    selectedIds: state.selectedIds,
    clipboard: state.clipboard,
    replaceSelection: (selectedIds) => dispatch({ type: "replace-selection", selectedIds }),
    toggle: (resourceId) => dispatch({ type: "toggle", resourceId }),
    selectRange: (resourceId) => dispatch({ type: "select-range", resourceId }),
    selectAll: () => dispatch({ type: "select-all" }),
    selectNone: () => dispatch({ type: "select-none" }),
    invertSelection: () => dispatch({ type: "invert-selection" }),
    copySelected: () => dispatch({ type: "copy-selected" }),
    copyOnly: (resourceId) => dispatch({ type: "replace-and-capture", kind: "copy", selectedIds: [resourceId] }),
    cutSelected: () => dispatch({ type: "cut-selected" }),
    cutOnly: (resourceId) => dispatch({ type: "replace-and-capture", kind: "cut", selectedIds: [resourceId] }),
    clearClipboard: () => dispatch({ type: "clear-clipboard" })
  }), [state]);
}

function reconcile(
  state: MetronicFileManagerInteractionState,
  authorizedResourceIds: readonly string[],
  clearClipboard: boolean,
  clearSelection: boolean
): MetronicFileManagerInteractionState {
  const authorized = normalizeAuthorizedIds(authorizedResourceIds);
  const selectedIds = clearSelection ? [] : selectAuthorized(authorized, state.selectedIds);
  // Clipboard IDs are opaque, in-memory intent. A new folder result cannot
  // establish that a source became unavailable, so only an opaque session
  // change, an explicit clear, or a terminal operation may discard them.
  const clipboard = clearClipboard ? null : state.clipboard;

  if (sameIds(state.authorizedResourceIds, authorized) &&
      sameIds(state.selectedIds, selectedIds) &&
      sameClipboard(state.clipboard, clipboard)) {
    return state;
  }

  return {
    authorizedResourceIds: authorized,
    selectedIds,
    clipboard
  };
}

function toggle(state: MetronicFileManagerInteractionState, resourceId: string): MetronicFileManagerInteractionState {
  if (!state.authorizedResourceIds.includes(resourceId)) {
    return state;
  }

  const selectedIds = state.selectedIds.includes(resourceId)
    ? state.selectedIds.filter((selectedId) => selectedId !== resourceId)
    : [...state.selectedIds, resourceId];
  return { ...state, selectedIds: selectAuthorized(state.authorizedResourceIds, selectedIds) };
}

function selectRange(state: MetronicFileManagerInteractionState, resourceId: string): MetronicFileManagerInteractionState {
  const activatedIndex = state.authorizedResourceIds.indexOf(resourceId);
  if (activatedIndex < 0) {
    return state;
  }

  const anchorIndex = findNearestAnchor(state.authorizedResourceIds, state.selectedIds, activatedIndex);
  if (anchorIndex < 0) {
    return { ...state, selectedIds: selectAuthorized(state.authorizedResourceIds, [...state.selectedIds, resourceId]) };
  }

  const start = Math.min(anchorIndex, activatedIndex);
  const end = Math.max(anchorIndex, activatedIndex);
  return {
    ...state,
    selectedIds: selectAuthorized(state.authorizedResourceIds, [
      ...state.selectedIds,
      ...state.authorizedResourceIds.slice(start, end + 1)
    ])
  };
}

function findNearestAnchor(authorizedResourceIds: readonly string[], selectedIds: readonly string[], activatedIndex: number) {
  let nearestIndex = -1;
  let nearestDistance = Number.POSITIVE_INFINITY;

  for (let index = 0; index < authorizedResourceIds.length; index += 1) {
    if (index === activatedIndex || !selectedIds.includes(authorizedResourceIds[index])) {
      continue;
    }

    const distance = Math.abs(index - activatedIndex);
    if (distance < nearestDistance || (distance === nearestDistance && index < nearestIndex)) {
      nearestIndex = index;
      nearestDistance = distance;
    }
  }

  return nearestIndex;
}

function captureClipboard(state: MetronicFileManagerInteractionState, kind: MetronicFileManagerClipboardIntent["kind"]): MetronicFileManagerInteractionState {
  const sourceIds = selectAuthorized(state.authorizedResourceIds, state.selectedIds);
  return sourceIds.length ? { ...state, clipboard: { kind, sourceIds } } : state;
}

function replaceAndCaptureClipboard(
  state: MetronicFileManagerInteractionState,
  selectedIds: readonly string[],
  kind: MetronicFileManagerClipboardIntent["kind"]
): MetronicFileManagerInteractionState {
  const sourceIds = selectAuthorized(state.authorizedResourceIds, selectedIds);
  return sourceIds.length
    ? { ...state, selectedIds: sourceIds, clipboard: { kind, sourceIds } }
    : { ...state, selectedIds: sourceIds };
}

function normalizeAuthorizedIds(resourceIds: readonly string[]) {
  return [...new Set(resourceIds)];
}

function selectAuthorized(authorizedResourceIds: readonly string[], selectedIds: readonly string[]) {
  const selected = new Set(selectedIds);
  return authorizedResourceIds.filter((resourceId) => selected.has(resourceId));
}

function sameClipboard(
  first: MetronicFileManagerClipboardIntent | null,
  second: MetronicFileManagerClipboardIntent | null
) {
  return first === second || Boolean(first && second && first.kind === second.kind && sameIds(first.sourceIds, second.sourceIds));
}

function sameIds(first: readonly string[], second: readonly string[]) {
  return first.length === second.length && first.every((id, index) => id === second[index]);
}
