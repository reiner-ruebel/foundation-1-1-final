import { ChevronLeft, ChevronRight } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { cn } from "../../lib/cn";
import { MetronicButton } from "./Button";

export type MetronicDateRangePresetOption = {
  label: string;
  value: string;
};

export type MetronicDateRangeCalendarProps = {
  from?: string;
  label: string;
  locale?: string | string[];
  onRangeChange: (from: string, to: string) => void;
  onPresetChange?: (value: string) => void;
  presets?: readonly MetronicDateRangePresetOption[];
  timeZone?: string;
  to?: string;
};

/** Inclusive, dependency-free two-month calendar used by Foundation filters. */
export function MetronicDateRangeCalendar({
  from = "",
  label,
  locale,
  onRangeChange,
  onPresetChange,
  presets = [],
  timeZone,
  to = ""
}: MetronicDateRangeCalendarProps) {
  const today = foundationTodayToken(timeZone);
  const initialMonth = useMemo(() => startOfCalendarMonth(isCalendarToken(from) ? from : today), [from, today]);
  const [visibleMonth, setVisibleMonth] = useState(initialMonth);

  useEffect(() => {
    if (isCalendarToken(from)) setVisibleMonth(startOfCalendarMonth(from));
  }, [from]);

  const selectDate = (token: string) => {
    if (!isCalendarToken(from) || isCalendarToken(to)) {
      onRangeChange(token, "");
      return;
    }
    if (token < from) {
      onRangeChange(token, from);
      return;
    }
    onRangeChange(from, token);
  };

  return (
    <fieldset className="grid gap-3" data-slot="date-range-calendar">
      <legend className="text-sm font-medium text-foreground">{label}</legend>
      <div className="overflow-x-auto rounded-lg border border-border bg-background p-3 foundation-scroll-boundary">
        <div className="min-w-[36rem]">
          <div className="grid grid-cols-[2rem_1fr_1fr_2rem] items-center gap-3 pb-3">
            <MetronicButton aria-label="Previous month" mode="icon" size="sm" type="button" variant="ghost" onClick={() => setVisibleMonth(addCalendarMonths(visibleMonth, -1))}>
              <ChevronLeft aria-hidden="true" />
            </MetronicButton>
            <p className="text-center text-sm font-semibold">{formatCalendarMonth(visibleMonth, locale)}</p>
            <p className="text-center text-sm font-semibold">{formatCalendarMonth(addCalendarMonths(visibleMonth, 1), locale)}</p>
            <MetronicButton aria-label="Next month" mode="icon" size="sm" type="button" variant="ghost" onClick={() => setVisibleMonth(addCalendarMonths(visibleMonth, 1))}>
              <ChevronRight aria-hidden="true" />
            </MetronicButton>
          </div>
          <div className="grid grid-cols-2 gap-5">
            <CalendarMonth month={visibleMonth} selectedFrom={from} selectedTo={to} today={today} onSelect={selectDate} />
            <CalendarMonth month={addCalendarMonths(visibleMonth, 1)} selectedFrom={from} selectedTo={to} today={today} onSelect={selectDate} />
          </div>
        </div>
      </div>
      {presets.length > 0 ? (
        <div className="flex flex-wrap gap-1.5" aria-label={`${label} presets`}>
          {presets.map((preset) => (
            <MetronicButton key={preset.value} size="sm" type="button" variant="ghost" onClick={() => onPresetChange?.(preset.value)}>
              {preset.label}
            </MetronicButton>
          ))}
        </div>
      ) : null}
      <p className="text-xs text-muted-foreground" aria-live="polite">
        {isCalendarToken(from) && isCalendarToken(to)
          ? `Inclusive range: ${formatCalendarDayLabel(from)} to ${formatCalendarDayLabel(to)}`
          : isCalendarToken(from)
            ? `Range starts ${formatCalendarDayLabel(from)}. Choose an end date.`
            : "Choose an inclusive start and end date."}
      </p>
    </fieldset>
  );
}

function CalendarMonth({ month, onSelect, selectedFrom, selectedTo, today }: {
  month: string;
  onSelect: (token: string) => void;
  selectedFrom: string;
  selectedTo: string;
  today: string;
}) {
  const days = calendarMonthGrid(month);
  const monthPrefix = month.slice(0, 7);
  const tabStop = selectedFrom.startsWith(monthPrefix)
    ? selectedFrom
    : today.startsWith(monthPrefix)
      ? today
      : startOfCalendarMonth(month);
  return (
    <div data-calendar-month={monthPrefix}>
      <div className="grid grid-cols-7 pb-1 text-center text-xs font-medium text-muted-foreground" aria-hidden="true">
        {['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'].map((day) => <span key={day}>{day}</span>)}
      </div>
      <div className="grid grid-cols-7 gap-y-1" role="grid" aria-label={formatCalendarMonth(month)}>
        {days.map((token) => {
          const outside = !token.startsWith(monthPrefix);
          const start = token === selectedFrom;
          const end = token === selectedTo;
          const inRange = Boolean(selectedFrom && selectedTo && token >= selectedFrom && token <= selectedTo);
          const selected = start || end || inRange;
          return (
            <div aria-selected={selected} className="grid place-items-center" key={token} role="gridcell">
              <button
                aria-label={formatCalendarDayLabel(token)}
                aria-pressed={selected}
                className={cn(
                  "inline-flex size-8 items-center justify-center rounded-md text-xs outline-none transition hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring",
                  outside && "text-muted-foreground/55",
                  inRange && "bg-primary/10 text-foreground",
                  (start || end) && "bg-primary text-primary-foreground hover:bg-primary",
                  token === today && !start && !end && "font-semibold text-primary"
                )}
                data-date={token}
                tabIndex={token === tabStop ? 0 : -1}
                type="button"
                onClick={() => onSelect(token)}
                onKeyDown={(event) => {
                  const delta = event.key === "ArrowLeft" ? -1 : event.key === "ArrowRight" ? 1 : event.key === "ArrowUp" ? -7 : event.key === "ArrowDown" ? 7 : 0;
                  if (!delta) return;
                  event.preventDefault();
                  const target = addCalendarDays(token, delta);
                  event.currentTarget.closest('[data-slot="date-range-calendar"]')?.querySelector<HTMLButtonElement>(`button[data-date="${target}"]`)?.focus();
                }}
              >
                {Number(token.slice(8, 10))}
              </button>
            </div>
          );
        })}
      </div>
    </div>
  );
}

function foundationTodayToken(timeZone?: string) {
  const parts = Object.fromEntries(new Intl.DateTimeFormat("en-CA", {
    day: "2-digit", month: "2-digit", timeZone, year: "numeric"
  }).formatToParts(new Date()).filter((part) => part.type !== "literal").map((part) => [part.type, part.value]));
  return `${parts.year}-${parts.month}-${parts.day}`;
}

function isCalendarToken(value: string) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const parsed = calendarTokenToDate(value);
  return formatCalendarToken(parsed) === value;
}

function startOfCalendarMonth(token: string) { return `${token.slice(0, 7)}-01`; }
function calendarTokenToDate(token: string) {
  const [year, month, day] = token.split("-").map(Number);
  return new Date(Date.UTC(year, month - 1, day));
}
function formatCalendarToken(date: Date) {
  return `${date.getUTCFullYear()}-${String(date.getUTCMonth() + 1).padStart(2, "0")}-${String(date.getUTCDate()).padStart(2, "0")}`;
}
function addCalendarMonths(token: string, count: number) {
  const date = calendarTokenToDate(token);
  date.setUTCMonth(date.getUTCMonth() + count, 1);
  return formatCalendarToken(date);
}
function addCalendarDays(token: string, count: number) {
  const date = calendarTokenToDate(token);
  date.setUTCDate(date.getUTCDate() + count);
  return formatCalendarToken(date);
}
function calendarMonthGrid(month: string) {
  const first = calendarTokenToDate(startOfCalendarMonth(month));
  first.setUTCDate(first.getUTCDate() - ((first.getUTCDay() + 6) % 7));
  return Array.from({ length: 42 }, (_, index) => {
    const date = new Date(first.getTime());
    date.setUTCDate(first.getUTCDate() + index);
    return formatCalendarToken(date);
  });
}
function formatCalendarMonth(token: string, locale?: string | string[]) {
  return new Intl.DateTimeFormat(locale, { month: "long", timeZone: "UTC", year: "numeric" }).format(calendarTokenToDate(token));
}
function formatCalendarDayLabel(token: string) {
  return new Intl.DateTimeFormat("en-GB", { day: "numeric", month: "long", timeZone: "UTC", year: "numeric" }).format(calendarTokenToDate(token));
}
