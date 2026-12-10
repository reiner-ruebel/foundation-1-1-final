export function formatAdminActionTraceBoolean(value: boolean) {
  return value ? "true" : "false";
}

export function formatAdminActionTraceLabel(...values: Array<string | null | undefined>) {
  return values.find((value) => value?.trim())?.trim().slice(0, 120) ?? "";
}

export function formatAdminActionTraceMutationKeys(entries: ReadonlyArray<readonly [string, unknown]>) {
  return entries
    .filter(([, value]) => Boolean(value))
    .map(([key]) => key)
    .join(",");
}
