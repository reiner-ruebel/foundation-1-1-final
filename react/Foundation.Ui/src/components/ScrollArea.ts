/**
 * Theme-aware scrollbar styling for an element that already owns overflow.
 * It intentionally does not force overflow so it can be combined with
 * responsive or axis-specific layout classes.
 */
export const foundationScrollbarClassName = [
  "[scrollbar-width:thin]",
  "[scrollbar-color:var(--foundation-color-scrollbar-thumb)_var(--foundation-color-scrollbar-track)]",
  "[&::-webkit-scrollbar]:h-[var(--foundation-scrollbar-size)]",
  "[&::-webkit-scrollbar]:w-[var(--foundation-scrollbar-size)]",
  "[&::-webkit-scrollbar-track]:bg-[var(--foundation-color-scrollbar-track)]",
  "[&::-webkit-scrollbar-thumb]:rounded-full",
  "[&::-webkit-scrollbar-thumb]:bg-[var(--foundation-color-scrollbar-thumb)]",
  "[&::-webkit-scrollbar-thumb:hover]:bg-[var(--foundation-color-scrollbar-thumb-hover)]"
].join(" ");

/** Standard Foundation-owned application scroll region. */
export const foundationScrollAreaClassName = `overflow-auto ${foundationScrollbarClassName}`;

/**
 * Opt-in containment for a genuinely independent scroll boundary such as an
 * open modal or sheet. Generic application scroll regions intentionally chain
 * to their nearest scrollable ancestor.
 */
export const foundationScrollBoundaryClassName = "overscroll-contain";
