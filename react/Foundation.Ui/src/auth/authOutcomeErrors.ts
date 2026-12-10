import { getApiErrorMessage } from "../api/apiErrors";

const terminalContextPattern = /(?:link|token|session|activation value|reset value).*(?:invalid|expired|already (?:used|being used)|unavailable|missing)|(?:invalid|expired|already (?:used|being used)|unavailable|missing).*(?:link|token|session|activation value|reset value)/i;

export function getSafeAuthOutcomeMessage(_error: unknown, fallback: string) {
  // Public auth responses are deliberately mapped by the calling flow. Raw
  // server detail is never an allow-listed presentation value: even text that
  // looks friendly can contain an identifier, token, URL, or provider detail.
  return fallback;
}

export function isTerminalAuthContextError(error: unknown) {
  return terminalContextPattern.test(getApiErrorMessage(error));
}
