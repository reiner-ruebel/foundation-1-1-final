import type { ApiClient } from "../api/apiClient";
import type {
  FoundationTableDefinition,
  FoundationTableExportDispatchResponse,
  FoundationTableExportRequest,
  FoundationTableExportResponse,
  FoundationTableQueryRequest,
  FoundationTableQueryResult
} from "./tableQueryTypes";

export function getFoundationTableDefinition(apiClient: ApiClient, tableKey: string) {
  return apiClient.get<FoundationTableDefinition>(`/api/foundation/tables/${encodeURIComponent(tableKey)}/definition`);
}

export function queryFoundationTable(apiClient: ApiClient, tableKey: string, request: FoundationTableQueryRequest) {
  return apiClient.post<FoundationTableQueryResult>(
    `/api/foundation/tables/${encodeURIComponent(tableKey)}/query`,
    request
  );
}

export function exportFoundationTable(apiClient: ApiClient, tableKey: string, request: FoundationTableExportRequest) {
  return apiClient.post<FoundationTableExportResponse>(
    `/api/foundation/tables/${encodeURIComponent(tableKey)}/export`,
    request
  );
}

export function dispatchFoundationTableExport(apiClient: ApiClient, tableKey: string, request: FoundationTableExportRequest) {
  return apiClient.post<FoundationTableExportDispatchResponse>(
    `/api/foundation/tables/${encodeURIComponent(tableKey)}/export`,
    request
  );
}

export function downloadFoundationTableDirect(apiClient: ApiClient, tableKey: string, request: FoundationTableExportRequest) {
  return apiClient.postDownload(
    `/api/foundation/tables/${encodeURIComponent(tableKey)}/export/download`,
    request
  );
}

export function isFoundationTableExportOperationReceipt(
  response: FoundationTableExportDispatchResponse
): response is Extract<FoundationTableExportDispatchResponse, { operationId: string }> {
  return "operationId" in response && typeof response.operationId === "string";
}

export function downloadFoundationTableArtifact(apiClient: ApiClient, response: FoundationTableExportResponse) {
  const downloadUrl = response.downloadUrl?.trim();
  const path = downloadUrl || `/api/foundation/artifacts/${encodeURIComponent(response.artifactId)}/download`;
  return apiClient.download(path);
}
