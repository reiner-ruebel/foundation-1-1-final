export type FoundationSettingScope = "User" | "Global";

export type FoundationSettingValueType = "Boolean" | "String" | "Enum" | "Number" | "Json";

export type FoundationSettingSource = "ManifestDefault" | "GlobalDefault" | "UserOverride";

export type FoundationSettingDefinitionDto = {
  appId: string;
  key: string;
  namespace?: string | null;
  category?: string | null;
  displayName: string;
  description?: string | null;
  valueType: FoundationSettingValueType;
  defaultValueJson?: string | null;
  allowedValues: string[];
  allowUserOverride: boolean;
  allowGlobalDefault: boolean;
  isSensitive: boolean;
  sortOrder: number;
  canUpdateOwn: boolean;
  canUpdateGlobal: boolean;
};

export type FoundationSettingValueDto = {
  id: string;
  appId: string;
  key: string;
  scope: FoundationSettingScope;
  userId?: string | null;
  valueJson?: string | null;
  valueType: FoundationSettingValueType;
  updatedByUserId?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
};

export type FoundationResolvedSettingDto = {
  definition: FoundationSettingDefinitionDto;
  effectiveValueJson?: string | null;
  source: FoundationSettingSource;
  userOverrideValueJson?: string | null;
  globalDefaultValueJson?: string | null;
};

export type FoundationSettingValueUpdateRequest = {
  valueJson?: string | null;
  expectedValueType?: FoundationSettingValueType | null;
};

export type FoundationSettingsStatus = "idle" | "loading" | "ready" | "error";

export type FoundationResolvedSettingResult<TValue = unknown> = {
  key: string;
  setting: FoundationResolvedSettingDto | null;
  value: TValue;
  valueJson: string | null;
  source: FoundationSettingSource | null;
  isLoading: boolean;
  status: FoundationSettingsStatus;
  error: string | null;
  refresh: () => Promise<void>;
  setOwnOverride: (
    valueJson: string,
    expectedValueType?: FoundationSettingValueType | null
  ) => Promise<FoundationSettingValueDto>;
  clearOwnOverride: () => Promise<void>;
  setGlobalDefault: (
    valueJson: string,
    expectedValueType?: FoundationSettingValueType | null
  ) => Promise<FoundationSettingValueDto>;
  clearGlobalDefault: () => Promise<void>;
};
