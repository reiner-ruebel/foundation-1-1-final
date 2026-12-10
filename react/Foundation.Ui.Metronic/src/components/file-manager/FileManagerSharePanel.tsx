import { useId, useRef, useState, type MouseEvent } from "react";
import { useFoundationMetronicDateTime } from "../../dateTime/MetronicDateTime";
import { MetronicButton } from "../ui/Button";
import { MetronicCheckboxField } from "../ui/Checkbox";
import { MetronicConfirmationModal } from "../ui/Confirmation";
import { MetronicInputField } from "../ui/Input";
import { MetronicSelectField } from "../ui/Select";

export type MetronicFileManagerShareMode = "read-only" | "full";
export type MetronicFileManagerShareState = "open" | "confirmed" | "declined" | "parked" | "revoked" | "expired";

export type MetronicFileManagerShareGrant = {
  id: string;
  state: MetronicFileManagerShareState;
  mode: MetronicFileManagerShareMode;
  expiresAtUtc: string;
  /** Host-owned last durable grant change used only for participant-history presentation policy. */
  updatedAtUtc?: string | null;
  /** Host-supplied creator-only submitted reference; this is never a lookup result. */
  submittedReference?: string | null;
  /** Host-supplied identity only after explicit receipt consent. */
  receiptRecipientLabel?: string | null;
  /** Host-supplied label needed by the recipient's consent decision. */
  grantorLabel?: string | null;
  sourceKind?: "file" | "folder" | null;
  /** Safe host label for the shared item in either participant's list. */
  sourceLabel?: string | null;
  /** Recipient-only opaque virtual workspace identifier for a confirmed grant. */
  workspaceId?: string | null;
};

export type MetronicFileManagerShareEvent = {
  grantId: string;
  code: string;
  occurredAtUtc: string;
  actorLabel?: string | null;
};

/** Host-defined, recipient-neutral feedback after a share submission. */
export type MetronicFileManagerShareCreateFeedback = {
  tone: "success" | "error";
  title: string;
  message?: string;
  clearRecipient?: boolean;
};

export type MetronicFileManagerSharePanelProps = {
  creatorGrants: readonly MetronicFileManagerShareGrant[];
  incomingGrants: readonly MetronicFileManagerShareGrant[];
  onCreate?: (input: { recipientReference: string; mode: MetronicFileManagerShareMode }) => MetronicFileManagerShareCreateFeedback | void | Promise<MetronicFileManagerShareCreateFeedback | void>;
  onTransition?: (grant: MetronicFileManagerShareGrant, action: "accept" | "decline" | "park" | "reopen" | "revoke", receiptConsent?: boolean) => void | Promise<void>;
  onOpen?: (grant: MetronicFileManagerShareGrant) => void | Promise<void>;
  /** Clears only the host's participant-facing terminal history projection. The host remains authoritative for persistence and bounded failure feedback. */
  onClearHistory?: () => void | Promise<void>;
  sourceLabel?: string;
  /** Host-supplied label for the exact source shown in the creator's request list. */
  creatorSourceLabel?: string;
  recipientReferenceLabel?: string;
  recipientReferenceHelp?: string;
  operatorEvents?: readonly MetronicFileManagerShareEvent[];
  operatorEventsLabel?: string;
  /** Keeps the compact access summary visible while hiding the manager until requested. */
  collapsible?: boolean;
  defaultExpanded?: boolean;
  /** Receives recipient-neutral feedback for a host toast or other transient surface. */
  onCreateFeedback?: (feedback: MetronicFileManagerShareCreateFeedback) => void;
  /** Removes the outer card treatment when the panel is composed within a modal. */
  surface?: "card" | "plain";
  /** Lets a host modal supply the sole title and description. */
  showHeader?: boolean;
};

/** Reusable, host-neutral consent manager. It has no directory/search/link or
 * route knowledge: hosts provide opaque grants and submit callbacks only. */
export function MetronicFileManagerSharePanel({ creatorGrants, incomingGrants, onCreate, onTransition, onOpen, onClearHistory, sourceLabel = "selected resource", creatorSourceLabel, recipientReferenceLabel = "Recipient reference", recipientReferenceHelp = "Enter one exact recipient reference you already know.", operatorEvents = [], operatorEventsLabel = "Share activity", collapsible = false, defaultExpanded = true, onCreateFeedback, surface = "card", showHeader = true }: MetronicFileManagerSharePanelProps) {
  const dateTime = useFoundationMetronicDateTime();
  const recipientId = useId();
  const modeId = useId();
  const contentId = useId();
  const [recipientReference, setRecipientReference] = useState("");
  const [mode, setMode] = useState<MetronicFileManagerShareMode>("read-only");
  const [submitting, setSubmitting] = useState(false);
  const [expanded, setExpanded] = useState(defaultExpanded);
  const [historyExpanded, setHistoryExpanded] = useState(false);
  const [historyClearConfirmationOpen, setHistoryClearConfirmationOpen] = useState(false);
  const [clearingHistory, setClearingHistory] = useState(false);
  const transitionOrigin = useRef<HTMLElement | null>(null);
  const creatorWorkingGrants = creatorGrants.filter((grant) => !isTerminalShareState(grant.state));
  const incomingWorkingGrants = incomingGrants.filter((grant) => !isTerminalShareState(grant.state));
  const creatorHistoryGrants = creatorGrants.filter((grant) => isTerminalShareState(grant.state));
  const incomingHistoryGrants = incomingGrants.filter((grant) => isTerminalShareState(grant.state));
  const historyCount = creatorHistoryGrants.length + incomingHistoryGrants.length;

  const create = async () => {
    const value = recipientReference.trim();
    if (!value || !onCreate) return;
    setSubmitting(true);
    try {
      const feedback = await onCreate({ recipientReference: value, mode });
      if (feedback) {
        onCreateFeedback?.(feedback);
        if (feedback.clearRecipient) setRecipientReference("");
      } else {
        setRecipientReference("");
      }
    } catch {
      onCreateFeedback?.({ tone: "error", title: "The share request could not be submitted.", message: "Try again after checking the selected item and exact recipient reference." });
    }
    finally { setSubmitting(false); }
  };

  const transition = async (grant: MetronicFileManagerShareGrant, action: "accept" | "decline" | "park" | "reopen" | "revoke", consent?: boolean) => {
    try { await onTransition?.(grant, action, consent); }
    finally { transitionOrigin.current?.focus(); transitionOrigin.current = null; }
  };

  const clearHistory = async () => {
    if (!onClearHistory || clearingHistory) return;
    setClearingHistory(true);
    try {
      await onClearHistory();
      setHistoryClearConfirmationOpen(false);
      setHistoryExpanded(false);
    } catch {
      // The host owns bounded failure feedback. Keep the confirmation available
      // so the user can retry without losing the current history projection.
    } finally {
      setClearingHistory(false);
    }
  };

  const contentVisible = !collapsible || expanded;

  return <section className={surface === "card" ? "mt-5 rounded-xl border border-border bg-card p-5" : undefined} aria-labelledby={showHeader ? "file-manager-share-heading" : undefined} aria-label={showHeader ? undefined : "Manage access controls"}>
    {showHeader ? <div className="flex flex-wrap items-start justify-between gap-3">
      <div><h2 id="file-manager-share-heading" className="text-base font-semibold">Internal access</h2><p className="mt-1 text-sm text-muted-foreground">Share {sourceLabel} with someone whose exact reference you already know. Requests expire after seven days and require acceptance.</p></div>
      {collapsible ? <MetronicButton type="button" variant="outline" aria-controls={contentId} aria-expanded={expanded} onClick={() => setExpanded((current) => !current)}>{expanded ? "Hide access" : "Manage access"}</MetronicButton> : null}
    </div> : null}
    {contentVisible ? <div id={contentId}>
      {onCreate ? <div className="mt-4 grid gap-3 md:grid-cols-[minmax(0,1fr)_12rem_auto] md:items-end">
        <MetronicInputField id={recipientId} label={recipientReferenceLabel} value={recipientReference} onChange={(event) => setRecipientReference(event.target.value)} autoComplete="off" />
        <MetronicSelectField id={modeId} label="Access" value={mode} onValueChange={(value) => setMode(value as MetronicFileManagerShareMode)} items={[{ value: "read-only", label: "Read-only" }, { value: "full", label: "Full access" }]} />
        <MetronicButton type="button" disabled={!recipientReference.trim() || submitting} onClick={() => void create()}>Send share request</MetronicButton>
      </div> : null}
      {onCreate && recipientReferenceHelp ? <p className="mt-2 text-xs text-muted-foreground">{recipientReferenceHelp}</p> : null}
      <ShareList heading="Requests you manage" grants={creatorWorkingGrants} creatorSourceLabel={creatorSourceLabel} onTransition={transition} onTransitionOrigin={(element) => { transitionOrigin.current = element; }} />
      <ShareList heading="Shared with you" grants={incomingWorkingGrants} onTransition={transition} onTransitionOrigin={(element) => { transitionOrigin.current = element; }} onOpen={onOpen} incoming />
      {historyCount ? <section className="mt-5" aria-labelledby="file-manager-share-history-heading">
        <div className="flex flex-wrap items-center justify-between gap-3"><h3 id="file-manager-share-history-heading" className="text-sm font-semibold">Share history</h3><div className="flex flex-wrap items-center gap-2"><MetronicButton type="button" variant="outline" size="sm" aria-expanded={historyExpanded} onClick={() => setHistoryExpanded((current) => !current)}>{historyExpanded ? "Hide history" : `Show history (${historyCount})`}</MetronicButton>{onClearHistory ? <MetronicButton type="button" variant="outline" size="sm" disabled={clearingHistory} onClick={() => setHistoryClearConfirmationOpen(true)}>Clear history</MetronicButton> : null}</div></div>
        {historyExpanded ? <><ShareList heading="Requests you managed" grants={creatorHistoryGrants} creatorSourceLabel={creatorSourceLabel} /><ShareList heading="Previously shared with you" grants={incomingHistoryGrants} incoming /></> : null}
      </section> : null}
      {operatorEvents.length ? <section className="mt-5" aria-labelledby="file-manager-share-events-heading"><h3 id="file-manager-share-events-heading" className="text-sm font-semibold">{operatorEventsLabel}</h3><ul className="mt-2 space-y-2" aria-label={operatorEventsLabel}>{operatorEvents.map((event) => <li key={`${event.grantId}-${event.code}-${event.occurredAtUtc}`} className="rounded-lg border border-border px-3 py-2 text-sm"><span className="font-medium">{event.code}</span><span className="text-muted-foreground"> · {dateTime.formatDateTime(event.occurredAtUtc)}{event.actorLabel ? ` · ${event.actorLabel}` : ""}</span></li>)}</ul></section> : null}
    </div> : null}
    <MetronicConfirmationModal
      confirmLabel="Clear history"
      consequence="Open, confirmed, and parked shares are unchanged. The underlying share grants, activity, and audit records are retained for authorized audit use."
      description="Remove every declined, revoked, and expired incoming and managed share currently shown in your history."
      isSubmitting={clearingHistory}
      onConfirm={() => void clearHistory()}
      onOpenChange={(open) => { if (!clearingHistory) setHistoryClearConfirmationOpen(open); }}
      open={historyClearConfirmationOpen}
      title="Clear share history?"
    />
  </section>;
}

export function MetronicFileManagerSharedViewBanner({ grantorLabel, mode }: { grantorLabel: string; mode: MetronicFileManagerShareMode }) {
  return <div className="mb-4 rounded-lg border border-primary/30 bg-primary/5 px-4 py-3 text-sm" role="status"><span className="font-semibold">Shared by {grantorLabel}.</span> {mode === "read-only" ? "This view permits browsing and downloading only." : "You can work within this shared subtree and copy items to or from your own workspace."}</div>;
}

/** The gate is presentation-only; Foundation still evaluates each action. */
export function getMetronicFileManagerSharedActionGate(mode: MetronicFileManagerShareMode) {
  return mode === "read-only" ? { browse: true, download: true, mutate: false, share: false } : { browse: true, download: true, mutate: true, share: false };
}

function ShareList({ heading, grants, creatorSourceLabel, incoming = false, onTransition, onTransitionOrigin, onOpen }: { heading: string; grants: readonly MetronicFileManagerShareGrant[]; creatorSourceLabel?: string; incoming?: boolean; onTransition?: MetronicFileManagerSharePanelProps["onTransition"]; onTransitionOrigin?: (element: HTMLElement) => void; onOpen?: MetronicFileManagerSharePanelProps["onOpen"] }) {
  const dateTime = useFoundationMetronicDateTime();
  const transition = (event: MouseEvent<HTMLButtonElement>, grant: MetronicFileManagerShareGrant, action: "accept" | "decline" | "park" | "reopen" | "revoke", consent?: boolean) => { onTransitionOrigin?.(event.currentTarget); void onTransition?.(grant, action, consent); };
  return <div className="mt-5"><h3 className="text-sm font-semibold">{heading}</h3>{grants.length === 0 ? <p className="mt-2 text-sm text-muted-foreground">None.</p> : <ul className="mt-2 space-y-2">{grants.map((grant) => {
    const sharedItemLabel = grant.sourceLabel
      ? `Shared item: ${grant.sourceKind === "folder" ? "Folder" : "File"}: ${grant.sourceLabel}`
      : !incoming && creatorSourceLabel ? `Shared item: ${creatorSourceLabel}` : null;
    return <li key={grant.id} className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border px-3 py-2 text-sm"><div><div className="font-medium">{incoming ? `Shared by ${grant.grantorLabel ?? "an authorized user"}` : grant.receiptRecipientLabel ?? grant.submittedReference ?? "Submitted recipient"}</div>{sharedItemLabel ? <div className="text-muted-foreground">{sharedItemLabel}</div> : null}<div className="text-muted-foreground">{grant.mode === "read-only" ? "Read-only" : "Full access"} · {labelState(grant.state)} · expires {dateTime.formatDateTime(grant.expiresAtUtc)}</div></div><div className="flex items-center gap-2">{incoming && grant.state === "open" ? <IncomingOpenGrantActions grant={grant} onTransition={onTransition} onTransitionOrigin={onTransitionOrigin} /> : null}{incoming && grant.state === "confirmed" && grant.workspaceId ? <MetronicButton size="sm" onClick={() => void onOpen?.(grant)}>Open</MetronicButton> : null}{!incoming && grant.state === "confirmed" ? <MetronicButton size="sm" variant="outline" onClick={(event) => transition(event, grant, "park")}>Park</MetronicButton> : null}{!incoming && grant.state === "parked" ? <MetronicButton size="sm" variant="outline" onClick={(event) => transition(event, grant, "reopen")}>Reopen</MetronicButton> : null}{!incoming && (grant.state === "open" || grant.state === "confirmed" || grant.state === "parked") ? <MetronicButton size="sm" variant="outline" onClick={(event) => transition(event, grant, "revoke")}>Revoke</MetronicButton> : null}</div></li>;
  })}</ul>}</div>;
}

function IncomingOpenGrantActions({ grant, onTransition, onTransitionOrigin }: { grant: MetronicFileManagerShareGrant; onTransition?: MetronicFileManagerSharePanelProps["onTransition"]; onTransitionOrigin?: (element: HTMLElement) => void }) {
  const receiptId = useId();
  const [receiptConsent, setReceiptConsent] = useState(true);
  const transition = (event: MouseEvent<HTMLButtonElement>, action: "accept" | "decline", consent?: boolean) => {
    onTransitionOrigin?.(event.currentTarget);
    void onTransition?.(grant, action, consent);
  };
  return <>
    <MetronicCheckboxField id={receiptId} label="Send receipt" checked={receiptConsent} onCheckedChange={(value) => setReceiptConsent(value === true)} />
    <MetronicButton size="sm" onClick={(event) => transition(event, "accept", receiptConsent)}>Accept</MetronicButton>
    <MetronicButton size="sm" variant="outline" onClick={(event) => transition(event, "decline")}>Decline</MetronicButton>
  </>;
}

function labelState(state: MetronicFileManagerShareState) { return state === "open" ? "Awaiting response" : state[0].toUpperCase() + state.slice(1); }

function isTerminalShareState(state: MetronicFileManagerShareState) {
  return state === "declined" || state === "revoked" || state === "expired";
}
