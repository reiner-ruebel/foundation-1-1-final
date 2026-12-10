export type FoundationDeliveryOutboxMessageDto = {
  messageId: string;
  messageType: string;
  recipient: string;
  subject: string;
  createdAtUtc: string;
  expiresAtUtc?: string | null;
  isExpired: boolean;
  hasResetUrl: boolean;
  hasActionUrl?: boolean | null;
  actionLabel?: string | null;
};

export type FoundationDeliveryOutboxMessageDetailDto = FoundationDeliveryOutboxMessageDto & {
  resetUrl?: string | null;
  actionUrl?: string | null;
  metadata?: Record<string, string | null | undefined> | null;
};

export type FoundationDeliveryOutboxDownload = {
  blob: Blob;
  fileName: string | null;
};
