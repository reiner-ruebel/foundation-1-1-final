import type { FoundationResolvedSettingDto } from "./settingsTypes";

export function parseSettingValue<TValue>(
  valueJson: string | null | undefined,
  fallback: TValue
): TValue {
  if (valueJson === null || valueJson === undefined || valueJson === "") {
    return fallback;
  }

  try {
    return JSON.parse(valueJson) as TValue;
  } catch {
    return fallback;
  }
}

export function getResolvedSettingValue<TValue>(
  setting: FoundationResolvedSettingDto | null | undefined,
  fallback: TValue
) {
  return parseSettingValue(setting?.effectiveValueJson, fallback);
}

export function stringifySettingValue(value: unknown) {
  return JSON.stringify(value);
}
