import type { ApiClient } from "../api/apiClient";
import type { FoundationDataManifestDefinition } from "./dataManifestTypes";

export function listFoundationDataManifests(apiClient: ApiClient) {
  return apiClient.get<FoundationDataManifestDefinition[]>("/api/foundation/data-manifests");
}

export function getFoundationDataManifest(apiClient: ApiClient, manifestKey: string) {
  return apiClient.get<FoundationDataManifestDefinition>(
    `/api/foundation/data-manifests/${encodeURIComponent(manifestKey)}`
  );
}
