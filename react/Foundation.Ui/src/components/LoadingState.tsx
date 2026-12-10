import { cn } from "../utilities/cn";

export function LoadingState({ label = "Loading", fullScreen = false }: { label?: string; fullScreen?: boolean }) {
  return (
    <div className={cn("flex items-center justify-center gap-3 text-sm text-[var(--foundation-color-text-muted)]", fullScreen && "min-h-screen")}>
      <span className="h-5 w-5 animate-spin rounded-full border-2 border-[var(--foundation-color-primary)] border-t-transparent" />
      <span>{label}</span>
    </div>
  );
}
