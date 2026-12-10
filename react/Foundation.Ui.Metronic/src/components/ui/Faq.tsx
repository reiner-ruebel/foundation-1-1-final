import type { ReactNode } from "react";
import { cn } from "../../lib/cn";
import {
  MetronicAccordion,
  MetronicAccordionContent,
  MetronicAccordionItem,
  MetronicAccordionTrigger
} from "./Accordion";
import { MetronicStateNotice } from "./StateNotice";

export type MetronicFaqItem = {
  answer: ReactNode;
  id: string;
  question: ReactNode;
};

export type MetronicFaqProps = {
  className?: string;
  description?: ReactNode;
  emptyDescription?: ReactNode;
  emptyTitle?: string;
  heading?: ReactNode;
  items: MetronicFaqItem[];
  variant?: "card" | "plain";
};

export function MetronicFaq({
  className,
  description,
  emptyDescription = "No help topics are available.",
  emptyTitle = "No help content",
  heading,
  items,
  variant = "card"
}: MetronicFaqProps) {
  const isCard = variant === "card";

  return (
    <section
      className={cn(
        "space-y-4",
        isCard && "mx-auto w-full max-w-4xl rounded-lg border border-border bg-background p-5 shadow-sm",
        className
      )}
      data-slot="faq"
    >
      {heading || description ? (
        <div className={cn("space-y-1", isCard && "border-b border-border pb-4")}>
          {heading ? <h3 className="text-base font-semibold text-foreground">{heading}</h3> : null}
          {description ? <p className="max-w-3xl text-sm leading-6 text-muted-foreground">{description}</p> : null}
        </div>
      ) : null}
      {items.length ? (
        <MetronicAccordion collapsible type="single" variant={isCard ? "default" : "outline"}>
          {items.map((item) => (
            <MetronicAccordionItem key={item.id} value={item.id}>
              <MetronicAccordionTrigger>{item.question}</MetronicAccordionTrigger>
              <MetronicAccordionContent>{item.answer}</MetronicAccordionContent>
            </MetronicAccordionItem>
          ))}
        </MetronicAccordion>
      ) : (
        <MetronicStateNotice kind="empty" title={emptyTitle}>
          {emptyDescription}
        </MetronicStateNotice>
      )}
    </section>
  );
}
