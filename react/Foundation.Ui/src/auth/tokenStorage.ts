import type { StoredAuthSession, TokenResultDto } from "./authTypes";
import { createClientAuthFlowId } from "./authSessionContinuity";

export function requireAuthStorageKey(storageKey: string) {
  if (typeof storageKey !== "string" || storageKey.trim().length === 0) {
    throw new Error("AuthProvider requires a non-empty application-scoped storage key.");
  }

  return storageKey;
}

export function readStoredAuthSession(storageKey: string): StoredAuthSession | null {
  requireAuthStorageKey(storageKey);
  const raw = window.localStorage.getItem(storageKey);
  if (!raw) {
    return null;
  }

  try {
    const value = JSON.parse(raw) as StoredAuthSession;
    return value?.accessToken ? value : null;
  } catch {
    return null;
  }
}

export function writeStoredAuthSession(
  storageKey: string,
  token: TokenResultDto,
  impersonationContext?: StoredAuthSession["impersonationContext"],
  // Explicit login/impersonation writes mint a new flow by default. Maintenance
  // writes must explicitly preserve the old marker (null preserves legacy).
  clientAuthFlowId: string | null | undefined = createClientAuthFlowId()
) {
  requireAuthStorageKey(storageKey);
  const session: StoredAuthSession = {
    accessToken: token.accessToken,
    clientAuthFlowId: clientAuthFlowId ?? undefined,
    refreshToken: token.refreshToken,
    expiresAtUtc: token.expiresAtUtc,
    refreshTokenExpiresAtUtc: token.refreshTokenExpiresAtUtc,
    sessionExpiresAtUtc: token.sessionExpiresAtUtc,
    tokenType: token.tokenType,
    impersonationContext: impersonationContext ?? null
  };

  window.localStorage.setItem(storageKey, JSON.stringify(session));
  return session;
}

export function clearStoredAuthSession(storageKey: string) {
  requireAuthStorageKey(storageKey);
  window.localStorage.removeItem(storageKey);
}
