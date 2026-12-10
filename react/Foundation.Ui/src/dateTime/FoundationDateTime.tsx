import { createContext, useContext, useMemo, type ReactNode } from "react";

export type FoundationDateTimeDisplayPolicy = {
  locale?: string | string[];
  timeZone?: string;
  calendar?: string;
  hourCycle?: "h11" | "h12" | "h23" | "h24";
};

export type FoundationDateTimeInput = Date | string | number | null | undefined;

export type FoundationDateTimeFormatter = {
  policy: Readonly<FoundationDateTimeDisplayPolicy>;
  formatDate: (value: FoundationDateTimeInput, emptyValue?: string) => string;
  formatTime: (value: FoundationDateTimeInput, emptyValue?: string) => string;
  formatDateTime: (value: FoundationDateTimeInput, emptyValue?: string) => string;
  formatDateTimeLocalInput: (value: FoundationDateTimeInput) => string;
  parseDateTimeLocalInputToUtc: (value: string) => string | null;
  formatDateTimeFieldTitle: (title: string) => string;
};

const defaultFormatter = createFoundationDateTimeFormatter();
const FoundationDateTimeContext = createContext<FoundationDateTimeFormatter>(defaultFormatter);

export function FoundationDateTimeProvider({
  children,
  policy
}: {
  children: ReactNode;
  policy?: FoundationDateTimeDisplayPolicy;
}) {
  const formatter = useMemo(
    () => createFoundationDateTimeFormatter(policy),
    [policy?.calendar, policy?.hourCycle, policy?.locale, policy?.timeZone]
  );

  return <FoundationDateTimeContext.Provider value={formatter}>{children}</FoundationDateTimeContext.Provider>;
}

export function useFoundationDateTime() {
  return useContext(FoundationDateTimeContext);
}

export function createFoundationDateTimeFormatter(
  policy: FoundationDateTimeDisplayPolicy = {}
): FoundationDateTimeFormatter {
  const resolvedPolicy = Object.freeze({ ...policy });
  const commonOptions: Intl.DateTimeFormatOptions = {
    calendar: policy.calendar,
    timeZone: policy.timeZone
  };
  const dateFormatter = new Intl.DateTimeFormat(policy.locale, {
    ...commonOptions,
    day: "2-digit",
    month: "2-digit",
    year: "numeric"
  });
  const timeFormatter = new Intl.DateTimeFormat(policy.locale, {
    ...commonOptions,
    hour: "2-digit",
    hourCycle: policy.hourCycle,
    minute: "2-digit"
  });
  const localInputFormatter = new Intl.DateTimeFormat("en-CA", {
    ...commonOptions,
    day: "2-digit",
    hour: "2-digit",
    hourCycle: "h23",
    minute: "2-digit",
    month: "2-digit",
    year: "numeric"
  });
  const usesUtcEquivalentTimeZone = policy.timeZone
    ? isUtcEquivalentTimeZone(policy.timeZone, policy.calendar)
    : false;

  const formatDate = (value: FoundationDateTimeInput, emptyValue = "-") => {
    const parsed = parseDateTimeInput(value);
    return parsed ? dateFormatter.format(parsed) : fallbackValue(value, emptyValue);
  };
  const formatTime = (value: FoundationDateTimeInput, emptyValue = "-") => {
    const parsed = parseDateTimeInput(value);
    return parsed ? timeFormatter.format(parsed) : fallbackValue(value, emptyValue);
  };

  return {
    policy: resolvedPolicy,
    formatDate,
    formatTime,
    formatDateTime(value, emptyValue = "-") {
      const parsed = parseDateTimeInput(value);
      return parsed
        ? `${dateFormatter.format(parsed)}, ${timeFormatter.format(parsed)}`
        : fallbackValue(value, emptyValue);
    },
    formatDateTimeLocalInput(value) {
      const parsed = parseDateTimeInput(value);
      if (!parsed) return "";
      const parts = getNumericParts(localInputFormatter, parsed);
      return parts ? `${parts.year}-${parts.month}-${parts.day}T${parts.hour}:${parts.minute}` : "";
    },
    parseDateTimeLocalInputToUtc(value) {
      return parseDateTimeLocalInputToUtc(value, policy);
    },
    formatDateTimeFieldTitle(title) {
      return policy.timeZone && !usesUtcEquivalentTimeZone
        ? title.replace(/\s*\(UTC\)\s*$/i, "")
        : title;
    }
  };
}

function isUtcEquivalentTimeZone(timeZone: string, calendar?: string) {
  try {
    const formatter = new Intl.DateTimeFormat("en", {
      calendar,
      timeZone,
      timeZoneName: "longOffset"
    });

    return [new Date("2026-01-15T12:00:00Z"), new Date("2026-07-15T12:00:00Z")].every((value) => {
      const offset = formatter.formatToParts(value).find((part) => part.type === "timeZoneName")?.value;
      return offset === "GMT" || offset === "GMT+00:00";
    });
  } catch {
    return false;
  }
}

function parseDateTimeInput(value: FoundationDateTimeInput) {
  if (value === null || value === undefined || value === "") return null;
  const date = value instanceof Date ? value : new Date(value);
  return Number.isNaN(date.getTime()) ? null : date;
}

function fallbackValue(value: FoundationDateTimeInput, emptyValue: string) {
  return value === null || value === undefined || value === "" ? emptyValue : String(value);
}

function getNumericParts(formatter: Intl.DateTimeFormat, value: Date) {
  const values = Object.fromEntries(
    formatter
      .formatToParts(value)
      .filter((part) => part.type !== "literal")
      .map((part) => [part.type, part.value])
  );
  const { day, hour, minute, month, year } = values;
  return day && hour && minute && month && year ? { day, hour, minute, month, year } : null;
}

function parseDateTimeLocalInputToUtc(value: string, policy: FoundationDateTimeDisplayPolicy) {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})(?::(\d{2}))?$/.exec(value.trim());
  if (!match) return null;

  const parts = {
    year: Number(match[1]),
    month: Number(match[2]),
    day: Number(match[3]),
    hour: Number(match[4]),
    minute: Number(match[5]),
    second: Number(match[6] ?? "0")
  };
  const naiveUtc = Date.UTC(parts.year, parts.month - 1, parts.day, parts.hour, parts.minute, parts.second);
  if (!isValidCalendarDate(parts, naiveUtc)) return null;

  if (!policy.timeZone) {
    const local = new Date(parts.year, parts.month - 1, parts.day, parts.hour, parts.minute, parts.second);
    return Number.isNaN(local.getTime()) ? null : local.toISOString();
  }

  const comparisonFormatter = new Intl.DateTimeFormat("en-CA", {
    calendar: policy.calendar,
    day: "2-digit",
    hour: "2-digit",
    hourCycle: "h23",
    minute: "2-digit",
    month: "2-digit",
    second: "2-digit",
    timeZone: policy.timeZone,
    year: "numeric"
  });
  const target = `${match[1]}-${match[2]}-${match[3]}T${match[4]}:${match[5]}:${match[6] ?? "00"}`;

  // Resolve the civil time without consulting the device time zone. Iteration
  // finds the normal offset; the bounded scan makes DST overlaps deterministic
  // (earliest matching instant) and rejects skipped/nonexistent civil times.
  let candidate = naiveUtc;
  for (let attempt = 0; attempt < 3; attempt += 1) {
    const observed = getComparableLocalValue(comparisonFormatter, new Date(candidate));
    if (!observed) return null;
    const observedUtc = comparableLocalValueToUtc(observed);
    candidate += naiveUtc - observedUtc;
  }

  const matches: number[] = [];
  for (let deltaMinutes = -180; deltaMinutes <= 180; deltaMinutes += 1) {
    const instant = candidate + deltaMinutes * 60_000;
    if (getComparableLocalValue(comparisonFormatter, new Date(instant)) === target) {
      matches.push(instant);
    }
  }

  return matches.length ? new Date(Math.min(...matches)).toISOString() : null;
}

function getComparableLocalValue(formatter: Intl.DateTimeFormat, value: Date) {
  const values = Object.fromEntries(
    formatter
      .formatToParts(value)
      .filter((part) => part.type !== "literal")
      .map((part) => [part.type, part.value])
  );
  const { day, hour, minute, month, second, year } = values;
  return day && hour && minute && month && second && year
    ? `${year}-${month}-${day}T${hour}:${minute}:${second}`
    : null;
}

function comparableLocalValueToUtc(value: string) {
  const [datePart, timePart] = value.split("T");
  const [year, month, day] = datePart.split("-").map(Number);
  const [hour, minute, second] = timePart.split(":").map(Number);
  return Date.UTC(year, month - 1, day, hour, minute, second);
}

function isValidCalendarDate(
  parts: { year: number; month: number; day: number; hour: number; minute: number; second: number },
  value: number
) {
  const date = new Date(value);
  return date.getUTCFullYear() === parts.year
    && date.getUTCMonth() === parts.month - 1
    && date.getUTCDate() === parts.day
    && date.getUTCHours() === parts.hour
    && date.getUTCMinutes() === parts.minute
    && date.getUTCSeconds() === parts.second;
}
