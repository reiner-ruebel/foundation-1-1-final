import { buildFoundationApiUrl } from "./apiConfig";
import { ApiError, type ApiProblemDetails } from "./apiErrors";
import type { TokenResultDto } from "../auth/authTypes";

type RequestOptions = {
  method?: string;
  body?: unknown;
  auth?: boolean;
  retryOnUnauthorized?: boolean;
  signal?: AbortSignal;
};

export type ApiDownloadOptions = {
  auth?: boolean;
  retryOnUnauthorized?: boolean;
  signal?: AbortSignal;
};

export type ApiDownloadResult = {
  blob: Blob;
  fileName: string | null;
  mimeType: string | null;
};

/** Browser request progress only. It does not describe server-side processing. */
export type ApiMultipartProgress = {
  loadedBytes: number;
  percent: number | null;
  totalBytes: number | null;
};

export type ApiMultipartOptions = {
  auth?: boolean;
  onProgress?: (progress: ApiMultipartProgress) => void;
  retryOnUnauthorized?: boolean;
  signal?: AbortSignal;
};

export type ApiClientAuthHooks = {
  getAccessToken: () => string | null;
  getAccessTokenExpiresAtUtc?: () => string | null;
  getAuthSessionVersion?: () => ApiClientAuthSessionVersion;
  getRefreshToken: () => string | null;
  isAuthSessionCurrent?: (source: ApiClientAuthSessionSource) => boolean;
  runWithSessionLock?: <T>(action: () => Promise<T>) => Promise<T>;
  synchronizeAuthSession?: () => void;
  onTokenRefreshed: (token: TokenResultDto, sourceRefreshToken: string) => void;
  onUnauthorized: () => void;
};

export type ApiClientAuthSessionSource = {
  accessToken: string | null;
  refreshToken: string | null;
  sessionVersion: ApiClientAuthSessionVersion;
};

export type ApiClientAuthSessionVersion = string | number | null;

export class ApiClient {
  private refreshPromise: Promise<RefreshAttemptResult> | null = null;

  constructor(private readonly authHooks: ApiClientAuthHooks) {}

  /**
   * Supplies a current in-memory bearer token to an authenticated realtime
   * transport, refreshing through the shared session path when expiry is near.
   * Callers must use it only as an accessTokenFactory so tokens are read at
   * connection/restart time and never copied into component state or storage.
   */
  async getAccessTokenForRealtimeTransport() {
    const source = this.getAuthSessionSource();
    if (!this.isAuthSessionCurrent(source)) return null;
    const currentToken = this.authHooks.getAccessToken();
    if (!currentToken || !accessTokenNeedsRefresh(this.authHooks.getAccessTokenExpiresAtUtc?.())) {
      return currentToken;
    }

    const refresh = await this.tryRefresh(source);
    if (this.refreshAppliesToCurrentSession(refresh)) {
      return this.authHooks.getAccessToken();
    }

    this.notifyUnauthorized(refresh.source);
    return null;
  }

  async get<TResponse>(path: string, options?: Omit<RequestOptions, "method" | "body">) {
    return this.request<TResponse>(path, { ...options, method: "GET" });
  }

  async post<TResponse>(path: string, body?: unknown, options?: Omit<RequestOptions, "method" | "body">) {
    return this.request<TResponse>(path, { ...options, method: "POST", body });
  }

  async postForm<TResponse>(path: string, formData: FormData, options?: Omit<RequestOptions, "method" | "body">) {
    return this.requestWithBody<TResponse>(path, formData, {
      ...options,
      method: "POST"
    });
  }

  /**
   * Posts a normal browser multipart body with upload progress. The supplied
   * FormData is retried at most once after a successful token refresh; callers
   * must still treat the returned server response as the final outcome.
   */
  async postMultipart<TResponse>(
    path: string,
    formData: FormData,
    options: ApiMultipartOptions = {}
  ): Promise<TResponse> {
    throwIfMultipartAborted(options.signal);
    const auth = options.auth ?? true;
    const retryOnUnauthorized = options.retryOnUnauthorized ?? true;
    const requestSource = this.getAuthSessionSource();
    this.assertRequestSessionCurrent(requestSource, auth);
    const response = await this.sendMultipart(path, formData, options, auth);

    if (response.status === 401 && auth && retryOnUnauthorized && this.isAuthSessionCurrent(requestSource)) {
      throwIfMultipartAborted(options.signal);
      const refresh = await this.tryRefresh(requestSource);
      if (this.refreshAppliesToCurrentSession(refresh)) {
        throwIfMultipartAborted(options.signal);
        const retry = await this.sendMultipart(path, formData, { ...options, retryOnUnauthorized: false }, auth);
        return this.parseResponse<TResponse>(retry);
      }

      this.notifyUnauthorized(refresh.source);
    }

    return this.parseResponse<TResponse>(response);
  }

  async download(path: string, options?: ApiDownloadOptions): Promise<ApiDownloadResult> {
    return this.downloadWithBody(path, undefined, { ...options, method: "GET" });
  }

  async postDownload(path: string, body?: unknown, options?: ApiDownloadOptions): Promise<ApiDownloadResult> {
    return this.downloadWithBody(path, body, { ...options, method: "POST" });
  }

  private async downloadWithBody(path: string, body: unknown, options: RequestOptions) {
    const auth = options?.auth ?? true;
    const retryOnUnauthorized = options?.retryOnUnauthorized ?? true;
    const requestSource = this.getAuthSessionSource();
    this.assertRequestSessionCurrent(requestSource, auth);
    const response = await this.sendRaw(path, { ...options, body }, auth);

    if (response.status === 401 && auth && retryOnUnauthorized && this.isAuthSessionCurrent(requestSource)) {
      const refresh = await this.tryRefresh(requestSource);
      if (this.refreshAppliesToCurrentSession(refresh)) {
        const retry = await this.sendRaw(
          path,
          { ...options, body, retryOnUnauthorized: false },
          auth
        );
        return this.parseDownloadResponse(retry);
      }

      this.notifyUnauthorized(refresh.source);
    }

    return this.parseDownloadResponse(response);
  }

  async request<TResponse>(path: string, options: RequestOptions = {}): Promise<TResponse> {
    return this.requestWithBody<TResponse>(path, options.body, options);
  }

  private async requestWithBody<TResponse>(
    path: string,
    bodyValue: unknown,
    options: RequestOptions = {}
  ): Promise<TResponse> {
    const auth = options.auth ?? true;
    const retryOnUnauthorized = options.retryOnUnauthorized ?? true;
    // Capture before sending: a delayed old-actor 401 must never refresh or
    // replay its request using a replacement actor's session.
    const requestSource = this.getAuthSessionSource();
    this.assertRequestSessionCurrent(requestSource, auth);
    const response = await this.sendRaw(path, { ...options, body: bodyValue }, auth);

    if (response.status === 401 && auth && retryOnUnauthorized && this.isAuthSessionCurrent(requestSource)) {
      const refresh = await this.tryRefresh(requestSource);
      if (this.refreshAppliesToCurrentSession(refresh)) {
        const retry = await this.sendRaw(path, { ...options, body: bodyValue, retryOnUnauthorized: false }, auth);
        return this.parseResponse<TResponse>(retry);
      }

      this.notifyUnauthorized(refresh.source);
    }

    return this.parseResponse<TResponse>(response);
  }

  private async sendRaw(path: string, options: RequestOptions, auth: boolean) {
    const headers = new Headers({ Accept: "application/json" });

    let body: BodyInit | undefined;
    if (options.body !== undefined) {
      if (options.body instanceof FormData) {
        body = options.body;
      } else {
        headers.set("Content-Type", "application/json");
        body = JSON.stringify(options.body);
      }
    }

    if (auth) {
      const token = this.authHooks.getAccessToken();
      if (token) {
        headers.set("Authorization", `Bearer ${token}`);
      }
    }

    return fetch(buildFoundationApiUrl(path), {
      method: options.method ?? "GET",
      headers,
      body,
      signal: options.signal
    });
  }

  private sendMultipart(
    path: string,
    formData: FormData,
    options: ApiMultipartOptions,
    auth: boolean
  ): Promise<Response> {
    return new Promise((resolve, reject) => {
      if (options.signal?.aborted) {
        reject(createMultipartAbortError());
        return;
      }

      const request = new XMLHttpRequest();
      let completed = false;
      let sent = false;

      const finish = (callback: () => void) => {
        if (completed) return;
        completed = true;
        options.signal?.removeEventListener("abort", abort);
        callback();
      };
      const abort = () => {
        if (completed) return;
        const shouldAbortRequest = sent;
        finish(() => reject(createMultipartAbortError()));
        if (shouldAbortRequest) request.abort();
      };

      request.open("POST", buildFoundationApiUrl(path), true);
      request.responseType = "text";
      request.setRequestHeader("Accept", "application/json");
      if (auth) {
        const token = this.authHooks.getAccessToken();
        if (token) {
          request.setRequestHeader("Authorization", `Bearer ${token}`);
        }
      }

      request.upload.onprogress = (event) => {
        options.onProgress?.({
          loadedBytes: event.loaded,
          percent: event.lengthComputable && event.total > 0 ? Math.min(100, Math.round((event.loaded / event.total) * 100)) : null,
          totalBytes: event.lengthComputable ? event.total : null
        });
      };
      request.onload = () => finish(() => {
        const headers = new Headers();
        request.getAllResponseHeaders().trim().split(/[\r\n]+/).filter(Boolean).forEach((line) => {
          const separator = line.indexOf(":");
          if (separator > 0) headers.append(line.slice(0, separator), line.slice(separator + 1).trim());
        });
        const status = request.status || 520;
        resolve(new Response(request.responseText ?? "", { headers, status, statusText: request.statusText }));
      });
      request.onerror = () => finish(() => reject(new TypeError("The multipart request could not be completed.")));
      request.onabort = () => finish(() => reject(createMultipartAbortError()));
      options.signal?.addEventListener("abort", abort, { once: true });
      if (options.signal?.aborted) {
        abort();
        return;
      }

      request.send(formData);
      sent = true;
    });
  }

  private async parseResponse<TResponse>(response: Response): Promise<TResponse> {
    if (response.status === 204) {
      return undefined as TResponse;
    }

    const text = await response.text();
    const payload = text ? parseJson(text) : undefined;

    if (!response.ok) {
      const problem = isProblemDetails(payload) ? payload : undefined;
      const message =
        problem?.detail ||
        problem?.title ||
        response.statusText ||
        `The API returned HTTP ${response.status}.`;

      throw new ApiError(message, response.status, problem, resolveRetryAfterSeconds(response, problem));
    }

    return payload as TResponse;
  }

  private async parseDownloadResponse(response: Response) {
    if (!response.ok) {
      await this.parseResponse<never>(response);
    }

    const blob = await response.blob();
    const disposition = response.headers.get("content-disposition");
    return {
      blob,
      fileName: getFileNameFromContentDisposition(disposition),
      mimeType: response.headers.get("content-type")?.split(";", 1)[0]?.trim() || blob.type || null
    };
  }

  private async tryRefresh(source = this.getAuthSessionSource()) {
    if (this.refreshPromise) {
      return this.refreshPromise;
    }

    const attempt = async (): Promise<RefreshAttemptResult> => {
      // A sibling may have changed the stored session while this lock queued.
      if (!this.isAuthSessionCurrent(source)) return { refreshed: false, source };
      const currentAccessToken = this.authHooks.getAccessToken();
      if (currentAccessToken && currentAccessToken !== source.accessToken) {
        // The same generation already received a current token. A late old-token
        // 401 must not rotate again and invalidate another in-flight retry.
        return { refreshed: true, source };
      }
      return { refreshed: Boolean(source.refreshToken) && await this.performRefresh(source.refreshToken!), source };
    };
    const refreshPromise = this.authHooks.runWithSessionLock
      ? this.authHooks.runWithSessionLock(attempt)
      : attempt();
    this.refreshPromise = refreshPromise;
    try {
      return await refreshPromise;
    } finally {
      if (this.refreshPromise === refreshPromise) {
        this.refreshPromise = null;
      }
    }
  }

  private getAuthSessionSource(): ApiClientAuthSessionSource {
    return {
      accessToken: this.authHooks.getAccessToken(),
      refreshToken: this.authHooks.getRefreshToken(),
      sessionVersion: this.authHooks.getAuthSessionVersion?.() ?? null
    };
  }

  private assertRequestSessionCurrent(source: ApiClientAuthSessionSource, auth: boolean) {
    // Reconcile only after capturing the initiating actor. An action from a stale
    // view must not be sent using a sibling's newly discovered replacement actor.
    if (auth && !this.isAuthSessionCurrent(source)) {
      throw new ApiError("The session changed. Try again from the current session.", 401);
    }
  }

  private notifyUnauthorized(source: ApiClientAuthSessionSource) {
    if (this.isAuthSessionCurrent(source)) {
      this.authHooks.onUnauthorized();
    }
  }

  private refreshAppliesToCurrentSession(refresh: RefreshAttemptResult) {
    return refresh.refreshed && this.isAuthSessionCurrent(refresh.source);
  }

  private isAuthSessionCurrent(source: ApiClientAuthSessionSource) {
    this.authHooks.synchronizeAuthSession?.();
    if (this.authHooks.getAuthSessionVersion) {
      return Object.is(this.authHooks.getAuthSessionVersion(), source.sessionVersion);
    }

    return this.authHooks.isAuthSessionCurrent?.(source) ?? true;
  }

  private async performRefresh(refreshToken: string) {
    const response = await this.sendRaw(
      "/api/foundation/auth/refresh",
      {
        method: "POST",
        body: { refreshToken },
        retryOnUnauthorized: false
      },
      false
    );

    if (!response.ok) {
      return false;
    }

    const token = await this.parseResponse<TokenResultDto>(response);
    if (!token?.accessToken) {
      return false;
    }

    this.authHooks.synchronizeAuthSession?.();
    this.authHooks.onTokenRefreshed(token, refreshToken);
    return true;
  }
}

type RefreshAttemptResult = {
  refreshed: boolean;
  source: ApiClientAuthSessionSource;
};

function throwIfMultipartAborted(signal: AbortSignal | undefined) {
  if (signal?.aborted) {
    throw createMultipartAbortError();
  }
}

function createMultipartAbortError() {
  return new DOMException("The multipart request was aborted.", "AbortError");
}

function resolveRetryAfterSeconds(response: Response, problem: ApiProblemDetails | undefined) {
  const headerValue = response.headers.get("retry-after")?.trim();
  const headerSeconds = headerValue && /^\d+$/.test(headerValue) ? Number.parseInt(headerValue, 10) : undefined;
  const problemSeconds = Number.isFinite(problem?.retryAfterSeconds) ? Math.floor(problem!.retryAfterSeconds!) : undefined;
  const seconds = headerSeconds ?? problemSeconds;
  return seconds && seconds > 0 ? seconds : undefined;
}

function getFileNameFromContentDisposition(value: string | null) {
  if (!value) {
    return null;
  }

  const utf8Match = /filename\*=UTF-8''([^;]+)/i.exec(value);
  if (utf8Match?.[1]) {
    try {
      return decodeURIComponent(utf8Match[1].trim().replace(/^"|"$/g, ""));
    } catch {
      return null;
    }
  }

  const quotedMatch = /filename="([^"]+)"/i.exec(value);
  if (quotedMatch?.[1]) {
    return quotedMatch[1];
  }

  const plainMatch = /filename=([^;]+)/i.exec(value);
  return plainMatch?.[1]?.trim() ?? null;
}

function parseJson(text: string) {
  try {
    return JSON.parse(text) as unknown;
  } catch {
    return undefined;
  }
}

function isProblemDetails(value: unknown): value is ApiProblemDetails {
  return typeof value === "object" && value !== null;
}

function accessTokenNeedsRefresh(expiresAtUtc: string | null | undefined) {
  if (!expiresAtUtc) {
    return false;
  }

  const expiresAt = Date.parse(expiresAtUtc);
  return Number.isFinite(expiresAt) && expiresAt <= Date.now() + 30_000;
}
