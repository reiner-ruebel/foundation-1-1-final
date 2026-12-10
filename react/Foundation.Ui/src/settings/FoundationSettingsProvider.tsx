import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode
} from "react";
import { getApiErrorMessage } from "../api/apiErrors";
import { AuthContext } from "../auth/AuthProvider";
import { FoundationSettingsClient } from "./settingsClient";
import type {
  FoundationResolvedSettingDto,
  FoundationSettingDefinitionDto,
  FoundationSettingsStatus,
  FoundationSettingValueDto,
  FoundationSettingValueType
} from "./settingsTypes";

export type FoundationSettingsClientLike = {
  getDefinitions: (appId: string) => Promise<FoundationSettingDefinitionDto[]>;
  getResolvedSettings: (appId: string, keys?: readonly string[] | null) => Promise<FoundationResolvedSettingDto[]>;
  getOwnValues: (appId: string) => Promise<FoundationSettingValueDto[]>;
  setOwnValue: (
    appId: string,
    key: string,
    request: { valueJson?: string | null; expectedValueType?: FoundationSettingValueType | null }
  ) => Promise<FoundationSettingValueDto>;
  clearOwnValue: (appId: string, key: string) => Promise<void>;
  getGlobalValues: (appId: string) => Promise<FoundationSettingValueDto[]>;
  setGlobalValue: (
    appId: string,
    key: string,
    request: { valueJson?: string | null; expectedValueType?: FoundationSettingValueType | null }
  ) => Promise<FoundationSettingValueDto>;
  clearGlobalValue: (appId: string, key: string) => Promise<void>;
};

export type FoundationSettingsContextValue = {
  appId: string;
  status: FoundationSettingsStatus;
  isLoading: boolean;
  error: string | null;
  definitions: FoundationSettingDefinitionDto[];
  resolvedSettings: Record<string, FoundationResolvedSettingDto>;
  getResolvedSetting: (key: string) => FoundationResolvedSettingDto | null;
  refreshDefinitions: () => Promise<FoundationSettingDefinitionDto[]>;
  refreshResolvedSettings: (keys?: readonly string[] | null) => Promise<FoundationResolvedSettingDto[]>;
  refresh: (keys?: readonly string[] | null) => Promise<void>;
  setOwnOverride: (
    key: string,
    valueJson: string,
    expectedValueType?: FoundationSettingValueType | null
  ) => Promise<FoundationSettingValueDto>;
  clearOwnOverride: (key: string) => Promise<void>;
  setGlobalDefault: (
    key: string,
    valueJson: string,
    expectedValueType?: FoundationSettingValueType | null
  ) => Promise<FoundationSettingValueDto>;
  clearGlobalDefault: (key: string) => Promise<void>;
};

export const FoundationSettingsContext = createContext<FoundationSettingsContextValue | null>(null);

export type FoundationSettingsProviderProps = {
  appId: string;
  children: ReactNode;
  initialKeys?: readonly string[];
  autoLoad?: boolean;
  client?: FoundationSettingsClientLike;
};

export function FoundationSettingsProvider({
  appId,
  children,
  initialKeys,
  autoLoad = true,
  client
}: FoundationSettingsProviderProps) {
  const authContext = useContext(AuthContext);
  const settingsClient = useMemo<FoundationSettingsClientLike>(() => {
    if (client) {
      return client;
    }

    if (!authContext?.apiClient) {
      throw new Error("FoundationSettingsProvider requires AuthProvider or a settings client.");
    }

    return new FoundationSettingsClient(authContext.apiClient);
  }, [authContext?.apiClient, client]);

  const [status, setStatus] = useState<FoundationSettingsStatus>("idle");
  const [error, setError] = useState<string | null>(null);
  const [definitions, setDefinitions] = useState<FoundationSettingDefinitionDto[]>([]);
  const [resolvedSettings, setResolvedSettings] = useState<Record<string, FoundationResolvedSettingDto>>({});

  const run = useCallback(async <TResult,>(action: () => Promise<TResult>) => {
    setStatus("loading");
    setError(null);

    try {
      const result = await action();
      setStatus("ready");
      return result;
    } catch (loadError) {
      const message = getApiErrorMessage(loadError);
      setError(message);
      setStatus("error");
      throw loadError;
    }
  }, []);

  const refreshDefinitions = useCallback(
    () =>
      run(async () => {
        const items = await settingsClient.getDefinitions(appId);
        setDefinitions(items);
        return items;
      }),
    [appId, run, settingsClient]
  );

  const refreshResolvedSettings = useCallback(
    (keys?: readonly string[] | null) =>
      run(async () => {
        const items = await settingsClient.getResolvedSettings(appId, keys);
        setResolvedSettings((current) => {
          const next = keys?.length ? { ...current } : {};
          for (const item of items) {
            next[item.definition.key] = item;
          }

          return next;
        });
        return items;
      }),
    [appId, run, settingsClient]
  );

  const refresh = useCallback(
    async (keys?: readonly string[] | null) => {
      await refreshDefinitions();
      await refreshResolvedSettings(keys);
    },
    [refreshDefinitions, refreshResolvedSettings]
  );

  const setOwnOverride = useCallback(
    async (key: string, valueJson: string, expectedValueType?: FoundationSettingValueType | null) => {
      const value = await run(() =>
        settingsClient.setOwnValue(appId, key, { valueJson, expectedValueType })
      );
      await refreshResolvedSettings([key]);
      return value;
    },
    [appId, refreshResolvedSettings, run, settingsClient]
  );

  const clearOwnOverride = useCallback(
    async (key: string) => {
      await run(() => settingsClient.clearOwnValue(appId, key));
      await refreshResolvedSettings([key]);
    },
    [appId, refreshResolvedSettings, run, settingsClient]
  );

  const setGlobalDefault = useCallback(
    async (key: string, valueJson: string, expectedValueType?: FoundationSettingValueType | null) => {
      const value = await run(() =>
        settingsClient.setGlobalValue(appId, key, { valueJson, expectedValueType })
      );
      await refreshResolvedSettings([key]);
      return value;
    },
    [appId, refreshResolvedSettings, run, settingsClient]
  );

  const clearGlobalDefault = useCallback(
    async (key: string) => {
      await run(() => settingsClient.clearGlobalValue(appId, key));
      await refreshResolvedSettings([key]);
    },
    [appId, refreshResolvedSettings, run, settingsClient]
  );

  const getResolvedSetting = useCallback(
    (key: string) => resolvedSettings[key] ?? null,
    [resolvedSettings]
  );

  useEffect(() => {
    if (!autoLoad) {
      return;
    }

    let isDisposed = false;
    void refresh(initialKeys).catch(() => {
      if (isDisposed) {
        return;
      }
    });

    return () => {
      isDisposed = true;
    };
  }, [autoLoad, initialKeys, refresh]);

  const value = useMemo<FoundationSettingsContextValue>(
    () => ({
      appId,
      status,
      isLoading: status === "loading",
      error,
      definitions,
      resolvedSettings,
      getResolvedSetting,
      refreshDefinitions,
      refreshResolvedSettings,
      refresh,
      setOwnOverride,
      clearOwnOverride,
      setGlobalDefault,
      clearGlobalDefault
    }),
    [
      appId,
      clearGlobalDefault,
      clearOwnOverride,
      definitions,
      error,
      getResolvedSetting,
      refresh,
      refreshDefinitions,
      refreshResolvedSettings,
      resolvedSettings,
      setGlobalDefault,
      setOwnOverride,
      status
    ]
  );

  return <FoundationSettingsContext.Provider value={value}>{children}</FoundationSettingsContext.Provider>;
}
