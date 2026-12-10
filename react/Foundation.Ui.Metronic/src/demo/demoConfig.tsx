import { Boxes, LayoutDashboard, Route, ShieldCheck } from "lucide-react";
import { MetronicButton } from "../components/ui/Button";
import type { FoundationShellConfig } from "../contracts";

export const demoShellConfig: FoundationShellConfig = {
  appName: "Foundation",
  appSubtitle: "Metronic adapter",
  logo: "FM",
  navigation: [
    {
      id: "workspace",
      label: "Workspace",
      items: [
        {
          id: "smoke",
          label: "Shell smoke",
          href: "/metronic-smoke",
          icon: <LayoutDashboard aria-hidden="true" />
        },
        {
          id: "routes",
          label: "Route outlet",
          href: "/metronic-smoke",
          icon: <Route aria-hidden="true" />
        }
      ]
    },
    {
      id: "foundation",
      label: "Foundation contracts",
      items: [
        {
          id: "permissions",
          label: "Permission placeholder",
          icon: <ShieldCheck aria-hidden="true" />,
          disabled: true
        },
        {
          id: "artifacts",
          label: "Artifact placeholder",
          icon: <Boxes aria-hidden="true" />,
          disabled: true
        }
      ]
    }
  ],
  pageHeader: {
    eyebrow: "Adapter smoke",
    title: "Foundation Metronic shell",
    description: "A generic shell page for validating Metronic visual primitives against Foundation-facing contracts.",
    breadcrumbs: [
      { label: "Foundation" },
      { label: "UI" },
      { label: "Metronic shell" }
    ],
    actions: (
      <MetronicButton type="button" variant="secondary">
        Shell action
      </MetronicButton>
    )
  },
  user: {
    displayName: "Foundation Operator",
    email: "operator@example.local",
    initials: "FO",
    roleLabel: "Auth adapter stub"
  },
  onSignOut: () => undefined
};
