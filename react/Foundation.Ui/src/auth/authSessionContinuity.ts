import type { CurrentUserDto, StoredAuthSession } from "./authTypes";

// Presentation continuity only. Neither unsigned JWT parsing nor this marker
// authorizes requests; the API and authoritative me/context remain mandatory.
const flowPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;
const volatileClaims = new Set(["exp", "iat", "nbf", "jti", "foundation_session_id", "foundation_session_expires_at"]);

export function createClientAuthFlowId() {
  return globalThis.crypto?.randomUUID?.();
}

export function isSameVerifiedAuthFlow(verified: StoredAuthSession, candidate: StoredAuthSession) {
  if (!verified.clientAuthFlowId || !flowPattern.test(verified.clientAuthFlowId) ||
      candidate.clientAuthFlowId !== verified.clientAuthFlowId) return false;
  const before = securityPayload(verified.accessToken);
  const after = securityPayload(candidate.accessToken);
  return before !== null && after !== null && before === after &&
    sameImpersonationIdentity(verified.impersonationContext, candidate.impersonationContext);
}

export function sameVerifiedUser(before: CurrentUserDto, after: CurrentUserDto) {
  return Boolean(before.userId) && before.userId === after.userId &&
    (before.currentCompanyId ?? null) === (after.currentCompanyId ?? null) &&
    sameSet(before.roles, after.roles) && sameSet(before.permissions, after.permissions) &&
    sameSet(before.permissionNames, after.permissionNames);
}

export function sameImpersonationIdentity(before: StoredAuthSession["impersonationContext"], after: StoredAuthSession["impersonationContext"]) {
  const identity = (context: StoredAuthSession["impersonationContext"]) => {
    if (!context) return null;
    // Ignore display labels only; preserve every other (including unknown) field.
    const { originalActorLabel: _actor, effectiveSubjectLabel: _subject, ...rest } = context;
    return rest;
  };
  return canonical(identity(before)) === canonical(identity(after));
}

function sameSet(before: string[] | null | undefined, after: string[] | null | undefined) {
  const normalize = (value: string[] | null | undefined) => value == null ? "[]" :
    Array.isArray(value) && value.every(item => typeof item === "string") ? JSON.stringify([...new Set(value)].sort()) : null;
  const first = normalize(before);
  return first !== null && first === normalize(after);
}

function securityPayload(token: string) {
  try {
    const parts = token.split(".");
    if (parts.length !== 3 || !parts.every(Boolean) || !/^[A-Za-z0-9_-]+$/.test(parts[1])) return null;
    const encoded = parts[1].replace(/-/g, "+").replace(/_/g, "/");
    const bytes = Uint8Array.from(atob(encoded + "=".repeat((4 - encoded.length % 4) % 4)), char => char.charCodeAt(0));
    const payload: unknown = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(bytes));
    if (!payload || typeof payload !== "object" || Array.isArray(payload)) return null;
    const claims = payload as Record<string, unknown>;
    if (typeof claims.sub !== "string" || !claims.sub || typeof claims.foundation_session_id !== "string" || !claims.foundation_session_id) return null;
    return canonical(Object.fromEntries(Object.entries(claims).filter(([name]) => !volatileClaims.has(name))));
  } catch {
    return null;
  }
}

function canonical(value: unknown): string {
  if (Array.isArray(value)) return `[${value.map(canonical).join(",")}]`;
  if (value && typeof value === "object") return `{${Object.entries(value).sort(([a], [b]) => a.localeCompare(b)).map(([key, item]) => `${JSON.stringify(key)}:${canonical(item)}`).join(",")}}`;
  return JSON.stringify(value);
}
