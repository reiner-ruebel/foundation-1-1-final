import type { PermissionRequirement } from "../auth/permissionModel";
import type { StatusSeverity } from "../components/StatusBadge";

export type FoundationHelpLink = {
  label: string;
  href: string;
};

export type FoundationHelpTopic = {
  id: string;
  title: string;
  summary: string;
  bullets?: string[];
  badgeLabel?: string;
  badgeSeverity?: StatusSeverity;
  links?: FoundationHelpLink[];
};

export type FoundationHelpSection = {
  id: string;
  title: string;
  description?: string;
  topics: FoundationHelpTopic[];
  required?: PermissionRequirement | null;
  lockedMessage?: string;
};
