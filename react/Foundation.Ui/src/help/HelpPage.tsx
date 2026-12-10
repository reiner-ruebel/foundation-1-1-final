import { PageHeader } from "../components/PageHeader";
import { HelpQuickLinks } from "./HelpQuickLinks";
import { HelpSection } from "./HelpSection";
import type { FoundationHelpLink, FoundationHelpSection } from "./helpTypes";

type HelpPageProps = {
  eyebrow?: string;
  title: string;
  description?: string;
  sections: FoundationHelpSection[];
  quickLinks?: FoundationHelpLink[];
  showLockedSections?: boolean;
};

export function HelpPage({
  eyebrow = "Help",
  title,
  description,
  sections,
  quickLinks = [],
  showLockedSections = false
}: HelpPageProps) {
  return (
    <div className="grid gap-6">
      <PageHeader
        eyebrow={eyebrow}
        title={title}
        description={description}
        actions={<HelpQuickLinks links={quickLinks} />}
      />
      {sections.map((section) => (
        <HelpSection key={section.id} section={section} showLocked={showLockedSections} />
      ))}
    </div>
  );
}
