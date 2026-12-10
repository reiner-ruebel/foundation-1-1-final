import { useContext } from "react";
import { FoundationSettingsContext } from "./FoundationSettingsProvider";

export function useFoundationSettings() {
  const context = useContext(FoundationSettingsContext);
  if (!context) {
    throw new Error("useFoundationSettings must be used inside FoundationSettingsProvider.");
  }

  return context;
}
