import { useCallback, useEffect, useMemo } from "react";
import { getResolvedSettingValue } from "./settingsValue";
import type { FoundationResolvedSettingResult, FoundationSettingValueType } from "./settingsTypes";
import { useFoundationSettings } from "./useFoundationSettings";

export function useResolvedSetting<TValue = unknown>(
  key: string,
  fallback: TValue
): FoundationResolvedSettingResult<TValue>;
export function useResolvedSetting(
  key: string
): FoundationResolvedSettingResult<unknown | null>;
export function useResolvedSetting<TValue = unknown>(
  key: string,
  fallback?: TValue
): FoundationResolvedSettingResult<TValue | null> {
  const settings = useFoundationSettings();
  const setting = settings.getResolvedSetting(key);

  useEffect(() => {
    void settings.refreshResolvedSettings([key]).catch(() => undefined);
  }, [key, settings.refreshResolvedSettings]);

  const refresh = useCallback(
    () => settings.refreshResolvedSettings([key]).then(() => undefined),
    [key, settings]
  );

  const setOwnOverride = useCallback(
    (valueJson: string, expectedValueType?: FoundationSettingValueType | null) =>
      settings.setOwnOverride(key, valueJson, expectedValueType),
    [key, settings]
  );

  const clearOwnOverride = useCallback(
    () => settings.clearOwnOverride(key),
    [key, settings]
  );

  const setGlobalDefault = useCallback(
    (valueJson: string, expectedValueType?: FoundationSettingValueType | null) =>
      settings.setGlobalDefault(key, valueJson, expectedValueType),
    [key, settings]
  );

  const clearGlobalDefault = useCallback(
    () => settings.clearGlobalDefault(key),
    [key, settings]
  );

  const value = useMemo(
    () => getResolvedSettingValue(setting, fallback ?? null),
    [fallback, setting]
  );

  return {
    key,
    setting,
    value,
    valueJson: setting?.effectiveValueJson ?? null,
    source: setting?.source ?? null,
    isLoading: settings.isLoading,
    status: settings.status,
    error: settings.error,
    refresh,
    setOwnOverride,
    clearOwnOverride,
    setGlobalDefault,
    clearGlobalDefault
  };
}
