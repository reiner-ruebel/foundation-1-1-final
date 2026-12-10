import { ExternalLink } from "lucide-react";
import { Card } from "../components/Card";
import { StatusBadge } from "../components/StatusBadge";
import type { FoundationHelpTopic } from "./helpTypes";

export function HelpTopicCard({ topic }: { topic: FoundationHelpTopic }) {
  return (
    <Card
      className="h-full"
      actions={
        topic.badgeLabel ? <StatusBadge label={topic.badgeLabel} severity={topic.badgeSeverity ?? "neutral"} /> : null
      }
    >
      <div className="grid gap-3">
        <div>
          <h3 className="text-base font-semibold text-[var(--foundation-color-text)]">{topic.title}</h3>
          <p className="mt-2 text-sm leading-6 text-[var(--foundation-color-text-muted)]">{topic.summary}</p>
        </div>
        {topic.bullets?.length ? (
          <ul className="grid gap-2 text-sm leading-6 text-[var(--foundation-color-text-muted)]">
            {topic.bullets.map((bullet) => (
              <li key={bullet} className="flex gap-2">
                <span className="mt-2 h-1.5 w-1.5 shrink-0 rounded-full bg-[var(--foundation-color-primary)]" />
                <span>{bullet}</span>
              </li>
            ))}
          </ul>
        ) : null}
        {topic.links?.length ? (
          <div className="flex flex-wrap gap-2 pt-1">
            {topic.links.map((link) => (
              <a
                key={`${topic.id}-${link.href}`}
                className="inline-flex h-8 items-center gap-2 rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] px-3 text-sm font-medium text-[var(--foundation-color-text)] hover:bg-[var(--foundation-color-surface-muted)]"
                href={link.href}
              >
                {link.label}
                <ExternalLink className="h-3.5 w-3.5" />
              </a>
            ))}
          </div>
        ) : null}
      </div>
    </Card>
  );
}
