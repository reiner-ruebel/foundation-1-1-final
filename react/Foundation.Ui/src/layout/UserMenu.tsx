import { LogOut, UserCircle } from "lucide-react";
import { useNavigate } from "react-router-dom";
import { Button } from "../components/Button";
import { useAuth } from "../auth/useAuth";
import type { FoundationAppManifest } from "../types/appManifest";

export function UserMenu({ manifest }: { manifest: FoundationAppManifest }) {
  const auth = useAuth();
  const navigate = useNavigate();
  const userLabel = auth.user?.displayName || auth.user?.userName || auth.user?.email || "Current user";

  const logout = async () => {
    await auth.logout();
    navigate(manifest.defaultUnauthenticatedRoute, { replace: true });
  };

  return (
    <div className="flex items-center gap-3">
      <div className="hidden text-right sm:block">
        <p className="text-sm font-medium text-[var(--foundation-color-text)]">{userLabel}</p>
        <p className="text-xs text-[var(--foundation-color-text-subtle)]">{auth.user?.currentCompanyName ?? manifest.companyName}</p>
      </div>
      <UserCircle className="h-8 w-8 text-[var(--foundation-color-text-subtle)]" />
      <Button variant="ghost" size="sm" icon={<LogOut className="h-4 w-4" />} onClick={logout}>
        Logout
      </Button>
    </div>
  );
}
