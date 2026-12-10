import type { ApiClient } from "../api/apiClient";
import type {
  FoundationResolvedSettingDto,
  FoundationSettingDefinitionDto,
  FoundationSettingValueDto,
  FoundationSettingValueUpdateRequest
} from "./settingsTypes";

export type FoundationSettingsTransport = Pick<ApiClient, "get" | "request">;

export class FoundationSettingsClient {
  constructor(private readonly apiClient: FoundationSettingsTransport) {}

  getDefinitions(appId: string) {
    return this.apiClient.get<FoundationSettingDefinitionDto[]>(
      buildSettingsPath("/definitions", { appId })
    );
  }

  getResolvedSettings(appId: string, keys?: readonly string[] | null) {
    return this.apiClient.get<FoundationResolvedSettingDto[]>(
      buildSettingsPath("/resolved", { appId, keys })
    );
  }

  getOwnValues(appId: string) {
    return this.apiClient.get<FoundationSettingValueDto[]>(
      buildSettingsPath("/me", { appId })
    );
  }

  setOwnValue(appId: string, key: string, request: FoundationSettingValueUpdateRequest) {
    return this.apiClient.request<FoundationSettingValueDto>(
      buildSettingsPath(`/me/${encodeURIComponent(key)}`, { appId }),
      {
        method: "PUT",
        body: request
      }
    );
  }

  clearOwnValue(appId: string, key: string) {
    return this.apiClient.request<void>(
      buildSettingsPath(`/me/${encodeURIComponent(key)}`, { appId }),
      {
        method: "DELETE"
      }
    );
  }

  getGlobalValues(appId: string) {
    return this.apiClient.get<FoundationSettingValueDto[]>(
      buildSettingsPath("/global", { appId })
    );
  }

  setGlobalValue(appId: string, key: string, request: FoundationSettingValueUpdateRequest) {
    return this.apiClient.request<FoundationSettingValueDto>(
      buildSettingsPath(`/global/${encodeURIComponent(key)}`, { appId }),
      {
        method: "PUT",
        body: request
      }
    );
  }

  clearGlobalValue(appId: string, key: string) {
    return this.apiClient.request<void>(
      buildSettingsPath(`/global/${encodeURIComponent(key)}`, { appId }),
      {
        method: "DELETE"
      }
    );
  }
}

export function buildSettingsPath(
  endpoint: string,
  options: { appId: string; keys?: readonly string[] | null }
) {
  const query = new URLSearchParams();
  query.set("appId", options.appId);

  for (const key of options.keys ?? []) {
    if (key.trim()) {
      query.append("keys", key.trim());
    }
  }

  const normalizedEndpoint = endpoint.startsWith("/") ? endpoint : `/${endpoint}`;
  return `/api/foundation/settings${normalizedEndpoint}?${query.toString()}`;
}
