import { useEffect, useMemo } from "react";
import { useFoundationSettings } from "./useFoundationSettings";

export function useResolvedSettings(keys?: readonly string[] | null) {
  const settings = useFoundationSettings();
  const keySignature = keys?.filter(Boolean).join("\u0000") ?? "";
  const normalizedKeys = useMemo(
    () => (keySignature ? keySignature.split("\u0000") : null),
    [keySignature]
  );

  useEffect(() => {
    void settings.refreshResolvedSettings(normalizedKeys).catch(() => undefined);
  }, [keySignature, normalizedKeys, settings.refreshResolvedSettings]);

  const resolved = useMemo(() => {
    if (!normalizedKeys) {
      return settings.resolvedSettings;
    }

    return Object.fromEntries(
      normalizedKeys.map((key) => [key, settings.resolvedSettings[key] ?? null])
    );
  }, [keySignature, normalizedKeys, settings.resolvedSettings]);

  return {
    resolved,
    definitions: settings.definitions,
    isLoading: settings.isLoading,
    status: settings.status,
    error: settings.error,
    refresh: () => settings.refreshResolvedSettings(normalizedKeys)
  };
}
