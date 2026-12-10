import { useCallback, useEffect, useMemo, useState } from "react";
import type { ApiError } from "../api/apiErrors";
import { getApiErrorMessage } from "../api/apiErrors";
import {
  createDefaultFoundationTablePreferenceValue,
  createFoundationTablePreferenceSaveRequest,
  normalizeFoundationTablePreferenceValue,
  type FoundationTablePreferenceManifest,
  type FoundationTablePreferenceValue,
  type FoundationTableSavedPreference
} from "./tablePreferences";
import { FoundationUiPreferenceClient, type FoundationUiPreferenceDto } from "./tablePreferenceClient";

export type FoundationTablePreferenceStatus = "idle" | "loading" | "ready" | "saving" | "resetting" | "error";

export type UseFoundationTablePreferenceOptions = {
  client: FoundationUiPreferenceClient;
  manifest: FoundationTablePreferenceManifest;
  autoLoad?: boolean;
};

export function useFoundationTablePreference({
  client,
  manifest,
  autoLoad = true
}: UseFoundationTablePreferenceOptions) {
  const [savedPreference, setSavedPreference] = useState<FoundationTableSavedPreference | null>(null);
  const [value, setValue] = useState<FoundationTablePreferenceValue>(() =>
    createDefaultFoundationTablePreferenceValue(manifest)
  );
  const [status, setStatus] = useState<FoundationTablePreferenceStatus>("idle");
  const [error, setError] = useState<string | null>(null);

  const normalized = useMemo(
    () => normalizeFoundationTablePreferenceValue(manifest, savedPreference),
    [manifest, savedPreference]
  );

  const load = useCallback(async () => {
    setStatus("loading");
    setError(null);

    try {
      const loaded = await client.getPreference(manifest.scope, manifest.key);
      const nextSaved = toSavedPreference(loaded);
      const next = normalizeFoundationTablePreferenceValue(manifest, nextSaved);
      setSavedPreference(nextSaved);
      setValue(next.value);
      setStatus("ready");
      return next;
    } catch (loadError) {
      setError(toPreferenceErrorMessage(loadError));
      setStatus("error");
      throw loadError;
    }
  }, [client, manifest]);

  const save = useCallback(
    async (nextValue: Partial<FoundationTablePreferenceValue>) => {
      const request = createFoundationTablePreferenceSaveRequest(manifest, nextValue);
      setStatus("saving");
      setError(null);

      try {
        const saved = await client.savePreference(manifest.scope, manifest.key, request);
        const nextSaved = toSavedPreference(saved);
        const next = normalizeFoundationTablePreferenceValue(manifest, nextSaved);
        setSavedPreference(nextSaved);
        setValue(next.value);
        setStatus("ready");
        return next;
      } catch (saveError) {
        setError(toPreferenceErrorMessage(saveError));
        setStatus("error");
        throw saveError;
      }
    },
    [client, manifest]
  );

  const reset = useCallback(async () => {
    setStatus("resetting");
    setError(null);

    try {
      await client.resetPreference(manifest.scope, manifest.key);
      const defaults = createDefaultFoundationTablePreferenceValue(manifest);
      setSavedPreference(null);
      setValue(defaults);
      setStatus("ready");
      return defaults;
    } catch (resetError) {
      setError(toPreferenceErrorMessage(resetError));
      setStatus("error");
      throw resetError;
    }
  }, [client, manifest]);

  useEffect(() => {
    if (autoLoad) {
      void load();
    }
  }, [autoLoad, load]);

  return {
    value,
    savedPreference,
    status,
    error,
    isLoading: status === "loading",
    isSaving: status === "saving",
    isResetting: status === "resetting",
    isCompatible: normalized.isCompatible,
    compatibilityReason: normalized.reason,
    load,
    save,
    reset,
    setValue
  };
}

function toSavedPreference(
  preference: FoundationUiPreferenceDto | undefined | null
): FoundationTableSavedPreference | null {
  return preference
    ? {
        scope: preference.scope,
        key: preference.key,
        version: preference.version,
        value: preference.value
      }
    : null;
}

function toPreferenceErrorMessage(error: unknown) {
  const apiError = error as ApiError | undefined;
  return apiError?.message || getApiErrorMessage(error);
}
