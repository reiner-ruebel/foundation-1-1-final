import { Copy, Download, Eye, EyeOff, RefreshCw } from "lucide-react";
import { useCallback, useEffect, useMemo, useState } from "react";
import { getApiErrorMessage } from "../api/apiErrors";
import { useAuth } from "../auth/useAuth";
import { Alert } from "../components/Alert";
import { BasicTable, type BasicTableColumn } from "../components/BasicTable";
import { Button } from "../components/Button";
import { Card } from "../components/Card";
import { LoadingState } from "../components/LoadingState";
import { StatusBadge } from "../components/StatusBadge";
import { TextInput } from "../components/TextInput";
import { useFoundationDateTime } from "../dateTime/FoundationDateTime";
import { FoundationDeliveryOutboxClient, type FoundationDeliveryOutboxClientLike } from "./deliveryOutboxClient";
import type {
  FoundationDeliveryOutboxMessageDetailDto,
  FoundationDeliveryOutboxMessageDto
} from "./deliveryTypes";

export type FoundationDeliveryOutboxPanelProps = {
  className?: string;
  client?: FoundationDeliveryOutboxClientLike;
};

export function FoundationDeliveryOutboxPanel({ className, client: providedClient }: FoundationDeliveryOutboxPanelProps) {
  const { apiClient } = useAuth();
  const dateTime = useFoundationDateTime();
  const client = useMemo(
    () => providedClient ?? new FoundationDeliveryOutboxClient(apiClient),
    [apiClient, providedClient]
  );
  const [messages, setMessages] = useState<FoundationDeliveryOutboxMessageDto[]>([]);
  const [selectedMessage, setSelectedMessage] = useState<FoundationDeliveryOutboxMessageDetailDto | null>(null);
  const [isActionUrlVisible, setIsActionUrlVisible] = useState(false);
  const [isLoading, setIsLoading] = useState(true);
  const [isLoadingDetail, setIsLoadingDetail] = useState(false);
  const [isDownloading, setIsDownloading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const refresh = useCallback(async () => {
    setIsLoading(true);
    setError(null);
    setNotice(null);

    try {
      setMessages(await client.listMessages());
    } catch (requestError) {
      setError(getApiErrorMessage(requestError));
    } finally {
      setIsLoading(false);
    }
  }, [client]);

  useEffect(() => {
    void refresh();
  }, [refresh]);

  const openMessage = useCallback(
    async (messageId: string) => {
      setIsLoadingDetail(true);
      setError(null);
      setNotice(null);
      setIsActionUrlVisible(false);

      try {
        setSelectedMessage(await client.getMessage(messageId));
      } catch (requestError) {
        setError(getApiErrorMessage(requestError));
      } finally {
        setIsLoadingDetail(false);
      }
    },
    [client]
  );

  const columns = useMemo<BasicTableColumn<FoundationDeliveryOutboxMessageDto>[]>(
    () => [
      {
        key: "recipient",
        header: "Recipient",
        render: (row) => (
          <div>
            <div className="font-medium text-[var(--foundation-color-text)]">{row.recipient || "-"}</div>
            <div className="text-xs text-[var(--foundation-color-text-subtle)]">{row.subject || "-"}</div>
          </div>
        )
      },
      { key: "messageType", header: "Type", render: (row) => formatMessageType(row.messageType) },
      { key: "createdAtUtc", header: "Created", render: (row) => dateTime.formatDateTime(row.createdAtUtc) },
      { key: "expiresAtUtc", header: "Expires", render: (row) => dateTime.formatDateTime(row.expiresAtUtc) },
      {
        key: "status",
        header: "Status",
        render: (row) => (
          <div className="flex flex-wrap gap-2">
            <StatusBadge
              label={row.isExpired ? "Expired" : "Available"}
              severity={row.isExpired ? "warning" : "success"}
            />
            {hasMessageActionUrl(row) ? <StatusBadge label={getMessageActionLabel(row)} severity="info" /> : null}
          </div>
        )
      },
      {
        key: "actions",
        header: "Actions",
        render: (row) => (
          <Button
            type="button"
            variant="secondary"
            size="sm"
            disabled={isLoadingDetail}
            data-testid={`foundation-delivery-outbox-open-${row.messageId}`}
            onClick={() => void openMessage(row.messageId)}
          >
            Open
          </Button>
        )
      }
    ],
    [dateTime, isLoadingDetail, openMessage]
  );

  const copyActionLink = async () => {
    const actionUrl = selectedMessage ? getMessageActionUrl(selectedMessage) : null;

    if (!actionUrl) {
      setError("This outbox message does not include an action link.");
      return;
    }

    if (!navigator.clipboard?.writeText) {
      setError("Clipboard access is not available in this browser.");
      return;
    }

    try {
      await navigator.clipboard.writeText(actionUrl);
      setNotice("Action link copied.");
    } catch (copyError) {
      setError(getApiErrorMessage(copyError));
    }
  };

  const downloadMessage = async () => {
    if (!selectedMessage) {
      return;
    }

    setIsDownloading(true);
    setError(null);
    setNotice(null);

    try {
      const download = await client.downloadMessage(selectedMessage.messageId);
      const url = URL.createObjectURL(download.blob);
      const anchor = document.createElement("a");
      anchor.href = url;
      anchor.download = download.fileName || `foundation-delivery-${selectedMessage.messageId}.json`;
      document.body.appendChild(anchor);
      anchor.click();
      anchor.remove();
      URL.revokeObjectURL(url);
      setNotice("Outbox message downloaded.");
    } catch (requestError) {
      setError(getApiErrorMessage(requestError));
    } finally {
      setIsDownloading(false);
    }
  };

  return (
    <Card
      className={className}
      title="Delivery outbox"
      description="Inspect local non-production delivery messages for sandbox support."
      actions={
        <Button
          type="button"
          variant="secondary"
          size="sm"
          icon={<RefreshCw className="size-4" aria-hidden="true" />}
          isLoading={isLoading}
          data-testid="foundation-delivery-outbox-refresh"
          onClick={() => void refresh()}
        >
          Refresh
        </Button>
      }
    >
      <div className="grid gap-4" data-testid="foundation-delivery-outbox-panel">
        {error ? <Alert severity="error" title="Delivery outbox request failed" message={error} /> : null}
        {notice ? <Alert severity="success" message={notice} /> : null}
        {isLoading && messages.length === 0 ? <LoadingState label="Loading delivery outbox" /> : null}
        {!isLoading || messages.length > 0 ? (
          <BasicTable
            columns={columns}
            rows={messages}
            getRowKey={(row) => row.messageId}
            emptyTitle="No delivery messages"
          />
        ) : null}

        {selectedMessage ? (
          <section className="grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] p-4">
            {(() => {
              const actionUrl = getMessageActionUrl(selectedMessage);
              const actionLabel = getMessageActionLabel(selectedMessage);

              return (
                <>
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div>
                <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Message detail</h3>
                <p className="text-xs text-[var(--foundation-color-text-subtle)]">{selectedMessage.messageId}</p>
              </div>
              <StatusBadge
                label={selectedMessage.isExpired ? "Expired" : "Available"}
                severity={selectedMessage.isExpired ? "warning" : "success"}
              />
            </div>

            <dl className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
              <Detail label="Recipient" value={selectedMessage.recipient} />
              <Detail label="Subject" value={selectedMessage.subject} />
              <Detail label="Created" value={dateTime.formatDateTime(selectedMessage.createdAtUtc)} />
              <Detail label="Expires" value={dateTime.formatDateTime(selectedMessage.expiresAtUtc)} />
            </dl>

            <div className="grid gap-2">
              {actionUrl && isActionUrlVisible ? (
                <TextInput
                  label={actionLabel}
                  value={actionUrl}
                  readOnly
                  data-testid="foundation-delivery-outbox-action-url"
                />
              ) : (
                <div
                  className="rounded-[var(--foundation-radius-panel)] border border-dashed border-[var(--foundation-color-border-strong)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]"
                  data-testid="foundation-delivery-outbox-action-url-hidden"
                >
                  {actionUrl ? `${actionLabel} hidden` : "No action link on this message"}
                </div>
              )}

              <div className="flex flex-wrap gap-2">
                <Button
                  type="button"
                  size="sm"
                  icon={<Copy className="size-4" aria-hidden="true" />}
                  disabled={!actionUrl}
                  data-testid="foundation-delivery-outbox-copy"
                  onClick={() => void copyActionLink()}
                >
                  Copy action link
                </Button>
                <Button
                  type="button"
                  variant="secondary"
                  size="sm"
                  icon={isActionUrlVisible ? <EyeOff className="size-4" aria-hidden="true" /> : <Eye className="size-4" aria-hidden="true" />}
                  disabled={!actionUrl}
                  data-testid="foundation-delivery-outbox-toggle-url"
                  onClick={() => setIsActionUrlVisible((current) => !current)}
                >
                  {isActionUrlVisible ? "Hide action link" : "Show action link"}
                </Button>
                <Button
                  type="button"
                  variant="secondary"
                  size="sm"
                  icon={<Download className="size-4" aria-hidden="true" />}
                  isLoading={isDownloading}
                  data-testid="foundation-delivery-outbox-download"
                  onClick={() => void downloadMessage()}
                >
                  Download JSON
                </Button>
              </div>
            </div>
                </>
              );
            })()}
          </section>
        ) : null}
      </div>
    </Card>
  );
}

function hasMessageActionUrl(message: FoundationDeliveryOutboxMessageDto) {
  return message.hasActionUrl === true || message.hasResetUrl === true;
}

function getMessageActionUrl(message: FoundationDeliveryOutboxMessageDetailDto) {
  return message.actionUrl || message.resetUrl || null;
}

function getMessageActionLabel(message: FoundationDeliveryOutboxMessageDto) {
  if (message.actionLabel) {
    return message.actionLabel;
  }

  if (message.messageType.toLocaleLowerCase().includes("activation")) {
    return "Activation link";
  }

  return message.hasResetUrl ? "Reset link" : "Action link";
}

function Detail({ label, value }: { label: string; value: string }) {
  return (
    <div className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3">
      <dt className="text-xs font-semibold uppercase text-[var(--foundation-color-text-subtle)]">{label}</dt>
      <dd className="mt-1 break-words text-sm font-medium text-[var(--foundation-color-text)]">{value || "-"}</dd>
    </div>
  );
}

function formatMessageType(value: string) {
  const segment = value.split(".").filter(Boolean).at(-1) ?? value;
  return segment
    .replace(/([a-z])([A-Z])/g, "$1 $2")
    .replace(/[-_]+/g, " ")
    .replace(/\b\w/g, (letter) => letter.toUpperCase());
}
