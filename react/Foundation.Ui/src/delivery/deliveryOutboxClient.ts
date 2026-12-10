import type { ApiClient } from "../api/apiClient";
import type {
  FoundationDeliveryOutboxDownload,
  FoundationDeliveryOutboxMessageDetailDto,
  FoundationDeliveryOutboxMessageDto
} from "./deliveryTypes";

export type FoundationDeliveryOutboxClientLike = {
  listMessages: () => Promise<FoundationDeliveryOutboxMessageDto[]>;
  getMessage: (messageId: string) => Promise<FoundationDeliveryOutboxMessageDetailDto>;
  downloadMessage: (messageId: string) => Promise<FoundationDeliveryOutboxDownload>;
};

export class FoundationDeliveryOutboxClient implements FoundationDeliveryOutboxClientLike {
  constructor(private readonly apiClient: ApiClient) {}

  listMessages() {
    return this.apiClient.get<FoundationDeliveryOutboxMessageDto[]>("/api/foundation/delivery/outbox");
  }

  getMessage(messageId: string) {
    return this.apiClient.get<FoundationDeliveryOutboxMessageDetailDto>(
      `/api/foundation/delivery/outbox/${encodeURIComponent(messageId)}`
    );
  }

  downloadMessage(messageId: string) {
    return this.apiClient.download(`/api/foundation/delivery/outbox/${encodeURIComponent(messageId)}/download`);
  }
}
