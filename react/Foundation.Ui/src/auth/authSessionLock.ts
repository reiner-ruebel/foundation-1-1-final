// Session mutations share one origin/storage-key lock across tabs where Web Locks
// is available. The fallback serializes this runtime only; server validation and
// stale-source guards still fail closed on platforms without cross-tab locks.
const localQueues = new Map<string, Promise<void>>();

export async function withAuthSessionLock<T>(storageKey: string, action: () => Promise<T>): Promise<T> {
  const name = `foundation.auth-session:${storageKey}`;
  if (typeof navigator !== "undefined" && navigator.locks?.request) {
    return navigator.locks.request(name, () => action());
  }

  const result = (localQueues.get(name) ?? Promise.resolve()).then(action);
  const settled = result.then(() => undefined, () => undefined);
  localQueues.set(name, settled);
  try {
    return await result;
  } finally {
    if (localQueues.get(name) === settled) localQueues.delete(name);
  }
}
