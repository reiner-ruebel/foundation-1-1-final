export type FoundationRealtimeConnection = {
  onclose: (callback: (error?: Error) => void) => void;
  start: () => Promise<void>;
  stop: () => Promise<void>;
};

const retryDelaysMilliseconds = [0, 2_000, 5_000, 10_000, 30_000] as const;

export function foundationRealtimeRetryDelay(failedAttemptCount: number) {
  const index = Math.max(0, Math.min(failedAttemptCount, retryDelaysMilliseconds.length - 1));
  return retryDelaysMilliseconds[index];
}

/**
 * Keeps one session-owned realtime connection alive until the caller disposes
 * it. SignalR does not retry an initial start, and a finite automatic retry
 * list permanently stops after a longer outage, so Foundation owns this
 * bounded, capped restart lifecycle for authenticated transports.
 */
export function keepFoundationRealtimeConnectionStarted(
  connection: FoundationRealtimeConnection,
  onConnected: () => void | Promise<void>
) {
  let disposed = false;
  let failedAttemptCount = 0;
  let restartTimer: ReturnType<typeof setTimeout> | null = null;
  let restartRequestedWhileStarting = false;
  let startPending = false;

  const scheduleRestart = () => {
    if (disposed || restartTimer !== null) {
      return;
    }
    if (startPending) {
      restartRequestedWhileStarting = true;
      return;
    }

    const delay = foundationRealtimeRetryDelay(failedAttemptCount++);
    restartTimer = setTimeout(() => {
      restartTimer = null;
      void start();
    }, delay);
  };

  const start = async () => {
    if (disposed || startPending) {
      return;
    }

    startPending = true;
    let failed = false;
    try {
      await connection.start();
      failedAttemptCount = 0;
    } catch {
      failed = true;
    } finally {
      startPending = false;
      if (failed || restartRequestedWhileStarting) {
        restartRequestedWhileStarting = false;
        scheduleRestart();
      }
    }

    if (!failed && !disposed) {
      try {
        await onConnected();
      } catch {
        // The connection is live. A consumer-specific reconciliation or
        // subscription failure must not start a second concurrent transport.
      }
    }
  };

  connection.onclose(scheduleRestart);
  void start();

  return () => {
    disposed = true;
    if (restartTimer !== null) {
      clearTimeout(restartTimer);
      restartTimer = null;
    }
    void connection.stop();
  };
}
