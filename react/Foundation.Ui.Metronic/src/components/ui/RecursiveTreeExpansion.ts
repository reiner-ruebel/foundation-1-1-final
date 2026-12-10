import { getMetronicTreeChildLoadState, type MetronicTreeChildRequestContext, type MetronicTreeNode } from "./Tree";

export type MetronicRecursiveTreeExpansionProgress = {
  discoveredCount: number;
  expandedCount: number;
  expandedNodeIds: string[];
  loadedCount: number;
};
export type MetronicRecursiveTreeExpansionResult = MetronicRecursiveTreeExpansionProgress & {
  expandedNodeIds: string[];
  failedNodeIds: string[];
  limitReached: boolean;
};

export async function expandMetronicTreeRecursively(options: {
  initialExpandedNodeIds?: readonly string[];
  items: readonly MetronicTreeNode[];
  maxConcurrency?: number;
  maxNodeCount?: number;
  onProgress?: (progress: MetronicRecursiveTreeExpansionProgress) => void;
  requestChildren: (node: MetronicTreeNode, context: MetronicTreeChildRequestContext) => Promise<readonly MetronicTreeNode[] | void> | readonly MetronicTreeNode[] | void;
  signal: AbortSignal;
}): Promise<MetronicRecursiveTreeExpansionResult> {
  const concurrency = Math.max(1, Math.min(8, Math.floor(options.maxConcurrency ?? 4)));
  const maxNodeCount = Math.max(1, Math.floor(options.maxNodeCount ?? 2_000));
  const expanded = new Set(options.initialExpandedNodeIds ?? []);
  const failed = new Set<string>();
  const visited = new Set<string>();
  let frontier = [...options.items];
  let loadedCount = 0;
  let limitReached = false;
  const progress = () => options.onProgress?.({
    discoveredCount: visited.size + frontier.length,
    expandedCount: expanded.size,
    expandedNodeIds: [...expanded],
    loadedCount
  });

  while (frontier.length > 0 && !limitReached) {
    throwIfAborted(options.signal);
    const next: MetronicTreeNode[] = [];
    for (let offset = 0; offset < frontier.length && !limitReached; offset += concurrency) {
      const results = await Promise.all(frontier.slice(offset, offset + concurrency).map(async (node) => {
        throwIfAborted(options.signal);
        if (visited.has(node.id)) return [] as readonly MetronicTreeNode[];
        if (visited.size >= maxNodeCount) {
          limitReached = true;
          return [] as readonly MetronicTreeNode[];
        }
        visited.add(node.id);
        const state = getMetronicTreeChildLoadState(node);
        if ((!node.hasChildren && !node.children?.length) || state === "loaded-empty") return [] as readonly MetronicTreeNode[];
        expanded.add(node.id);
        if (state === "loaded") return node.children ?? [];
        try {
          const children = await options.requestChildren(node, { signal: options.signal });
          loadedCount += 1;
          return children ?? [];
        } catch (reason) {
          if (options.signal.aborted) throw reason;
          failed.add(node.id);
          return [] as readonly MetronicTreeNode[];
        } finally {
          progress();
        }
      }));
      results.forEach((children) => next.push(...children));
    }
    frontier = next;
    progress();
  }

  return { discoveredCount: visited.size, expandedCount: expanded.size, expandedNodeIds: [...expanded], failedNodeIds: [...failed], limitReached, loadedCount };
}

function throwIfAborted(signal: AbortSignal) {
  if (signal.aborted) throw signal.reason ?? new DOMException("The operation was aborted.", "AbortError");
}
