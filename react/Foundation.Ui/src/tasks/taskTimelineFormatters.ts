import { createFoundationDateTimeFormatter, type FoundationDateTimeFormatter } from "../dateTime/FoundationDateTime";

const fallbackDateTime = createFoundationDateTimeFormatter();

export function formatTaskDateTime(
  value?: string | null,
  formatter: FoundationDateTimeFormatter = fallbackDateTime
) {
  if (!value) {
    return null;
  }

  return formatter.formatDateTime(value);
}
