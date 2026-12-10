type ImportMetaWithEnv = ImportMeta & {
  env?: Record<string, string | undefined>;
};

const configuredBaseUrl =
  (import.meta as ImportMetaWithEnv).env?.VITE_PORTAL_API_BASE_URL?.trim() ?? "";

/**
 * Resolves every Foundation HTTP or realtime endpoint against the host
 * application's configured API base. Keeping this boundary shared prevents a
 * hub from silently targeting the UI origin while normal API calls target a
 * separate API host.
 */
export function buildFoundationApiUrl(path: string) {
  return resolveFoundationApiUrl(path, configuredBaseUrl);
}

/** Pure resolver used by all API transports and kept internal to this module. */
export function resolveFoundationApiUrl(path: string, baseUrl: string) {
  if (/^https?:\/\//i.test(path)) {
    return path;
  }

  const normalizedPath = path.startsWith("/") ? path : `/${path}`;

  if (!baseUrl.trim()) {
    return normalizedPath;
  }

  return `${baseUrl.trim().replace(/\/+$/, "")}${normalizedPath}`;
}
