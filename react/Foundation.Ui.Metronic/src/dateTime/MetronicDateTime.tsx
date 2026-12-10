import {
  createFoundationDateTimeFormatter,
  type FoundationDateTimeDisplayPolicy,
  type FoundationDateTimeFormatter
} from "@corvendor/foundation-ui";
import { createContext, useContext, useMemo, type ReactNode } from "react";

const defaultFormatter = createFoundationDateTimeFormatter();
const MetronicDateTimeContext = createContext<FoundationDateTimeFormatter>(defaultFormatter);

export function FoundationMetronicDateTimeProvider({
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

  return <MetronicDateTimeContext.Provider value={formatter}>{children}</MetronicDateTimeContext.Provider>;
}

export function useFoundationMetronicDateTime() {
  return useContext(MetronicDateTimeContext);
}
