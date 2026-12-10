import type { ApiClient } from "../api/apiClient";

export type FoundationUiPreferenceDto<TValue = unknown> = {
  id: string;
  scope: string;
  key: string;
  version: string;
  value: TValue;
  createdAtUtc: string;
  updatedAtUtc: string;
};

export type FoundationUiPreferenceSaveRequest<TValue = unknown> = {
  version: string;
  value: TValue;
};

export type FoundationUiPreferenceTransport = Pick<ApiClient, "get" | "request">;

export class FoundationUiPreferenceClient {
  constructor(private readonly apiClient: FoundationUiPreferenceTransport) {}

  getPreference<TValue = unknown>(scope: string, key: string) {
    return this.apiClient.get<FoundationUiPreferenceDto<TValue> | undefined>(
      buildFoundationUiPreferencePath(scope, key)
    );
  }

  savePreference<TValue = unknown>(
    scope: string,
    key: string,
    request: FoundationUiPreferenceSaveRequest<TValue>
  ) {
    return this.apiClient.request<FoundationUiPreferenceDto<TValue>>(
      buildFoundationUiPreferencePath(scope, key),
      {
        method: "PUT",
        body: request
      }
    );
  }

  resetPreference(scope: string, key: string) {
    return this.apiClient.request<void>(
      buildFoundationUiPreferencePath(scope, key),
      {
        method: "DELETE"
      }
    );
  }
}

export function buildFoundationUiPreferencePath(scope: string, key: string) {
  return `/api/foundation/preferences/${encodeURIComponent(scope)}/${encodeURIComponent(key)}`;
}
