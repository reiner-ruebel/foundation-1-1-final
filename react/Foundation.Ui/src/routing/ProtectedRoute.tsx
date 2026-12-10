import { Navigate } from "react-router-dom";
import { Fragment, type ReactNode } from "react";
import { Alert } from "../components/Alert";
import { Button } from "../components/Button";
import { LoadingState } from "../components/LoadingState";
import { createFoundationThemeStyle } from "../theme/themeUtils";
import type { FoundationAppManifest } from "../types/appManifest";
import { useAuth } from "../auth/useAuth";

export function ProtectedRoute({
  children,
  manifest
}: {
  children: ReactNode;
  manifest: FoundationAppManifest;
}) {
  const auth = useAuth();

  if (auth.status === "checking") {
    return (
      <main
        className="flex min-h-screen items-center justify-center bg-[var(--foundation-color-background)] p-6"
        data-foundation-theme={manifest.appId}
        style={createFoundationThemeStyle(manifest.theme)}
      >
        <LoadingState label="Restoring session" />
      </main>
    );
  }

  if (auth.status === "error") {
    return (
      <main
        className="flex min-h-screen items-center justify-center bg-[var(--foundation-color-background)] p-6"
        data-foundation-theme={manifest.appId}
        style={createFoundationThemeStyle(manifest.theme)}
      >
        <div className="w-full max-w-xl">
          <Alert
            severity="error"
            title="Session check failed"
            message={auth.error ?? "The current session could not be verified."}
          />
          <Button className="mt-4" onClick={auth.retrySessionRestore}>
            Retry
          </Button>
        </div>
      </main>
    );
  }

  if (auth.status !== "authenticated") {
    return <Navigate to={manifest.defaultUnauthenticatedRoute} replace />;
  }

  // Authoritative entitlement/context changes also invalidate local form state
  // when React batches the verification result without a checking render.
  return <Fragment key={auth.sessionIdentity}>{children}</Fragment>;
}
