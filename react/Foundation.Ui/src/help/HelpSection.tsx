import { Alert } from "../components/Alert";
import { EmptyState } from "../components/EmptyState";
import { usePermissions } from "../auth/usePermissions";
import { HelpTopicCard } from "./HelpTopicCard";
import type { FoundationHelpSection as FoundationHelpSectionModel } from "./helpTypes";

type HelpSectionProps = {
  section: FoundationHelpSectionModel;
  showLocked?: boolean;
};

export function HelpSection({ section, showLocked = false }: HelpSectionProps) {
  const permissions = usePermissions();
  const access = permissions.evaluate(section.required);

  if (!access.allowed) {
    if (!showLocked) {
      return null;
    }

    return (
      <Alert
        severity="info"
        title={section.title}
        message={section.lockedMessage ?? access.reason ?? "This help section is available to users with additional access."}
      />
    );
  }

  return (
    <section id={section.id} className="grid gap-4 scroll-mt-20">
      <div>
        <h2 className="text-lg font-semibold text-[var(--foundation-color-text)]">{section.title}</h2>
        {section.description ? (
          <p className="mt-1 max-w-3xl text-sm leading-6 text-[var(--foundation-color-text-muted)]">{section.description}</p>
        ) : null}
      </div>
      {section.topics.length ? (
        <div className="grid gap-4 lg:grid-cols-2">
          {section.topics.map((topic) => (
            <HelpTopicCard key={topic.id} topic={topic} />
          ))}
        </div>
      ) : (
        <EmptyState title="No help topics yet" description="Help topics can be added to this section." />
      )}
    </section>
  );
}
