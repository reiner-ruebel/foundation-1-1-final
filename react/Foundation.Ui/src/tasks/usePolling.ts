import { useEffect, useRef } from "react";

type UsePollingOptions = {
  enabled: boolean;
  intervalMs?: number;
  onPoll: () => Promise<void> | void;
  stopWhen?: () => boolean;
};

export function usePolling({ enabled, intervalMs = 5000, onPoll, stopWhen }: UsePollingOptions) {
  const pollRef = useRef(onPoll);
  const stopWhenRef = useRef(stopWhen);
  const isPollingRef = useRef(false);

  useEffect(() => {
    pollRef.current = onPoll;
    stopWhenRef.current = stopWhen;
  }, [onPoll, stopWhen]);

  useEffect(() => {
    if (!enabled || stopWhenRef.current?.()) {
      return;
    }

    let isDisposed = false;

    const tick = async () => {
      if (isDisposed || isPollingRef.current || stopWhenRef.current?.()) {
        return;
      }

      isPollingRef.current = true;
      try {
        await pollRef.current();
      } finally {
        isPollingRef.current = false;
      }
    };

    const handle = window.setInterval(() => {
      void tick();
    }, intervalMs);

    return () => {
      isDisposed = true;
      window.clearInterval(handle);
    };
  }, [enabled, intervalMs]);
}
