import { RefreshCw, RotateCcw, Save } from "lucide-react";
import { useMemo, useState } from "react";
import { getApiErrorMessage } from "../api/apiErrors";
import { Alert } from "../components/Alert";
import { Button } from "../components/Button";
import { Card } from "../components/Card";
import { EmptyState } from "../components/EmptyState";
import { FoundationOutcomeDialog } from "../components/FoundationOutcomeDialog";
import { LoadingState } from "../components/LoadingState";
import { SelectInput } from "../components/SelectInput";
import { StatusBadge, type StatusSeverity } from "../components/StatusBadge";
import { TextInput } from "../components/TextInput";
import { cn } from "../utilities/cn";
import type { FoundationMutationOutcomePresentation } from "../types/appManifest";
import {
  FoundationSettingsProvider,
  type FoundationSettingsClientLike
} from "./FoundationSettingsProvider";
import type {
  FoundationResolvedSettingDto,
  FoundationSettingDefinitionDto,
  FoundationSettingSource,
  FoundationSettingValueType
} from "./settingsTypes";
import { parseSettingValue } from "./settingsValue";
import { useFoundationSettings } from "./useFoundationSettings";

type FoundationSettingEditScope = "own" | "global";

type FoundationSettingsMessage = {
  key?: string;
  text: string;
  severity: "success" | "error";
};

export type FoundationSettingsPageProps = {
  appId: string;
  title?: string;
  description?: string;
  emptyDescription?: string;
  definitionKeys?: readonly string[];
  initialKeys?: readonly string[];
  client?: FoundationSettingsClientLike;
  className?: string;
  outcomePresentation?: FoundationMutationOutcomePresentation;
};

export type FoundationSettingsPanelProps = Omit<FoundationSettingsPageProps, "appId" | "client" | "initialKeys">;

export function FoundationSettingsPage({
  appId,
  initialKeys,
  client,
  title,
  description,
  emptyDescription,
  definitionKeys,
  className,
  outcomePresentation
}: FoundationSettingsPageProps) {
  return (
    <FoundationSettingsProvider appId={appId} initialKeys={initialKeys} client={client}>
      <FoundationSettingsPanel
        title={title}
        description={description}
        emptyDescription={emptyDescription}
        definitionKeys={definitionKeys}
        className={className}
        outcomePresentation={outcomePresentation}
      />
    </FoundationSettingsProvider>
  );
}

export function FoundationSettingsPanel({
  title = "Application settings",
  description = "Manage settings that affect your account or the shared application default.",
  emptyDescription = "No settings have been registered for this application.",
  definitionKeys,
  className,
  outcomePresentation = "inline"
}: FoundationSettingsPanelProps) {
  const settings = useFoundationSettings();
  const [draftValues, setDraftValues] = useState<Record<string, string>>({});
  const [scopes, setScopes] = useState<Record<string, FoundationSettingEditScope>>({});
  const [pendingAction, setPendingAction] = useState<string | null>(null);
  const [message, setMessage] = useState<FoundationSettingsMessage | null>(null);
  const [outcome, setOutcome] = useState<(FoundationSettingsMessage & {
    title: string;
    returnFocus: HTMLElement | null;
  }) | null>(null);
  const definitionKeysSignature = definitionKeys?.join("\u0000") ?? null;
  const filteredDefinitions = useMemo(
    () => filterDefinitions(settings.definitions, definitionKeys),
    [definitionKeys, definitionKeysSignature, settings.definitions]
  );
  const groupedDefinitions = useMemo(() => groupDefinitions(filteredDefinitions), [filteredDefinitions]);
  const isInitialLoading = settings.isLoading && filteredDefinitions.length === 0;

  function changeDraftValue(key: string, value: string) {
    setDraftValues((current) => ({ ...current, [key]: value }));
    setMessage(null);
  }

  function changeScope(key: string, scope: FoundationSettingEditScope) {
    setScopes((current) => ({ ...current, [key]: scope }));
    setMessage(null);
  }

  async function saveSetting(
    definition: FoundationSettingDefinitionDto,
    value: string,
    scope: FoundationSettingEditScope,
    returnFocus: HTMLElement | null
  ) {
    const actionKey = `${definition.key}:save:${scope}`;
    setPendingAction(actionKey);
    setMessage(null);

    try {
      const valueJson = serializeSettingValue(value, definition.valueType);
      if (scope === "global") {
        await settings.setGlobalDefault(definition.key, valueJson, definition.valueType);
      } else {
        await settings.setOwnOverride(definition.key, valueJson, definition.valueType);
      }

      setDraftValues((current) => removeKey(current, definition.key));
      const nextMessage: FoundationSettingsMessage = {
        key: definition.key,
        severity: "success",
        text: scope === "global" ? "Saved shared default." : "Saved your setting."
      };
      if (outcomePresentation === "dialog") {
        setOutcome({ ...nextMessage, title: "Setting saved", returnFocus });
      } else {
        setMessage(nextMessage);
      }
    } catch (error) {
      const nextMessage: FoundationSettingsMessage = {
        key: definition.key,
        severity: "error",
        text: getApiErrorMessage(error)
      };
      if (outcomePresentation === "dialog") {
        setOutcome({ ...nextMessage, title: "Setting update failed", returnFocus });
      } else {
        setMessage(nextMessage);
      }
    } finally {
      setPendingAction(null);
    }
  }

  async function clearSetting(
    definition: FoundationSettingDefinitionDto,
    scope: FoundationSettingEditScope,
    returnFocus: HTMLElement | null
  ) {
    const actionKey = `${definition.key}:clear:${scope}`;
    setPendingAction(actionKey);
    setMessage(null);

    try {
      if (scope === "global") {
        await settings.clearGlobalDefault(definition.key);
      } else {
        await settings.clearOwnOverride(definition.key);
      }

      setDraftValues((current) => removeKey(current, definition.key));
      const nextMessage: FoundationSettingsMessage = {
        key: definition.key,
        severity: "success",
        text: scope === "global" ? "Cleared shared default." : "Cleared your setting."
      };
      if (outcomePresentation === "dialog") {
        setOutcome({ ...nextMessage, title: "Setting reset", returnFocus });
      } else {
        setMessage(nextMessage);
      }
    } catch (error) {
      const nextMessage: FoundationSettingsMessage = {
        key: definition.key,
        severity: "error",
        text: getApiErrorMessage(error)
      };
      if (outcomePresentation === "dialog") {
        setOutcome({ ...nextMessage, title: "Setting reset failed", returnFocus });
      } else {
        setMessage(nextMessage);
      }
    } finally {
      setPendingAction(null);
    }
  }

  return (
    <div className={cn("grid gap-4", className)} data-testid="foundation-settings-page">
      <Card
        title={title}
        description={description}
        actions={
          <Button
            type="button"
            variant="secondary"
            size="sm"
            icon={<RefreshCw className="size-4" aria-hidden="true" />}
            isLoading={settings.isLoading}
            onClick={() => void settings.refresh().catch(() => undefined)}
          >
            Refresh
          </Button>
        }
      >
        <div className="grid gap-4">
          {settings.error ? (
            <Alert
              severity="error"
              title="Settings could not be loaded"
              message={settings.error}
            />
          ) : null}

          {message ? (
            <Alert
              severity={message.severity}
              message={message.text}
            />
          ) : null}

          {isInitialLoading ? <LoadingState label="Loading settings" /> : null}

          {!isInitialLoading && filteredDefinitions.length === 0 ? (
            <EmptyState title="No settings" description={emptyDescription} />
          ) : null}

          {filteredDefinitions.length > 0 ? (
            <div className="grid gap-5">
              {groupedDefinitions.map((group) => (
                <section key={group.category} className="grid gap-3">
                  <div className="flex items-center justify-between gap-3">
                    <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">
                      {group.category}
                    </h3>
                    <span className="text-xs text-[var(--foundation-color-text-subtle)]">
                      {group.items.length} {group.items.length === 1 ? "setting" : "settings"}
                    </span>
                  </div>
                  <div className="divide-y divide-[var(--foundation-color-border)] rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)]">
                    {group.items.map((definition) => {
                      const resolved = settings.resolvedSettings[definition.key] ?? null;
                      return (
                        <FoundationSettingField
                          key={definition.key}
                          definition={definition}
                          resolved={resolved}
                          draftValue={draftValues[definition.key]}
                          message={message?.key === definition.key ? message : null}
                          pendingAction={pendingAction}
                          scope={scopes[definition.key] ?? "own"}
                          onClear={clearSetting}
                          onDraftValueChange={changeDraftValue}
                          onSave={saveSetting}
                          onScopeChange={changeScope}
                        />
                      );
                    })}
                  </div>
                </section>
              ))}
            </div>
          ) : null}
        </div>
      </Card>
      <FoundationOutcomeDialog
        isOpen={outcome !== null}
        title={outcome?.title ?? ""}
        message={outcome?.text ?? ""}
        severity={outcome?.severity ?? "success"}
        returnFocus={outcome?.returnFocus ?? null}
        onConfirm={() => setOutcome(null)}
        testIdPrefix="foundation-settings-outcome"
      />
    </div>
  );
}

type FoundationSettingFieldProps = {
  definition: FoundationSettingDefinitionDto;
  resolved: FoundationResolvedSettingDto | null;
  draftValue?: string;
  scope: FoundationSettingEditScope;
  pendingAction: string | null;
  message: FoundationSettingsMessage | null;
  onDraftValueChange: (key: string, value: string) => void;
  onScopeChange: (key: string, scope: FoundationSettingEditScope) => void;
  onSave: (
    definition: FoundationSettingDefinitionDto,
    value: string,
    scope: FoundationSettingEditScope,
    returnFocus: HTMLElement | null
  ) => Promise<void>;
  onClear: (
    definition: FoundationSettingDefinitionDto,
    scope: FoundationSettingEditScope,
    returnFocus: HTMLElement | null
  ) => Promise<void>;
};

function FoundationSettingField({
  definition,
  resolved,
  draftValue,
  scope,
  pendingAction,
  message,
  onDraftValueChange,
  onScopeChange,
  onSave,
  onClear
}: FoundationSettingFieldProps) {
  const testKey = toTestKey(definition.key);
  const effectiveValue = getEditableValue(
    resolved?.effectiveValueJson ?? definition.defaultValueJson,
    definition.valueType
  );
  const currentValue = draftValue ?? effectiveValue;
  const selectedScope = scope === "global" && definition.canUpdateGlobal ? "global" : "own";
  const hasOwnOverride = resolved?.userOverrideValueJson !== null && resolved?.userOverrideValueJson !== undefined;
  const hasGlobalDefault = resolved?.globalDefaultValueJson !== null && resolved?.globalDefaultValueJson !== undefined;
  const canSaveOwn = definition.canUpdateOwn;
  const canSaveGlobal = definition.allowGlobalDefault && definition.canUpdateGlobal;
  const hasChanged = currentValue !== effectiveValue;
  const isSaving = pendingAction === `${definition.key}:save:${selectedScope}`;
  const isClearing = pendingAction === `${definition.key}:clear:${selectedScope}`;
  const isBusy = Boolean(pendingAction?.startsWith(`${definition.key}:`));
  const canClear = selectedScope === "global" ? hasGlobalDefault : hasOwnOverride;

  return (
    <article className="grid gap-4 p-4" data-testid={`foundation-setting-${testKey}`}>
      <div className="grid gap-3 lg:grid-cols-[minmax(0,1fr)_minmax(18rem,24rem)] lg:items-start">
        <div>
          <div className="flex flex-wrap items-center gap-2">
            <h4 className="text-sm font-semibold text-[var(--foundation-color-text)]">
              {definition.displayName}
            </h4>
            <StatusBadge
              label={sourceLabel(resolved?.source ?? "ManifestDefault")}
              severity={sourceSeverity(resolved?.source ?? "ManifestDefault")}
            />
          </div>
          {definition.description ? (
            <p className="mt-1 text-sm text-[var(--foundation-color-text-subtle)]">
              {definition.description}
            </p>
          ) : null}
          <dl className="mt-3 grid gap-2 text-xs text-[var(--foundation-color-text-subtle)] sm:grid-cols-2">
            <div>
              <dt className="font-medium uppercase">Effective value</dt>
              <dd className="mt-1 text-sm font-medium text-[var(--foundation-color-text)]">
                {formatValueLabel(effectiveValue)}
              </dd>
            </div>
            <div>
              <dt className="font-medium uppercase">Key</dt>
              <dd className="mt-1 break-all text-sm font-medium text-[var(--foundation-color-text)]">
                {definition.key}
              </dd>
            </div>
          </dl>
        </div>

        <div className="grid gap-3">
          <SettingValueEditor
            definition={definition}
            testKey={testKey}
            value={currentValue}
            disabled={isBusy}
            onChange={(value) => onDraftValueChange(definition.key, value)}
          />

          <div className="grid gap-2">
            <div className="inline-grid grid-cols-2 rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-1">
              <button
                type="button"
                className={scopeButtonClassName(selectedScope === "own")}
                data-testid={`foundation-setting-scope-own-${testKey}`}
                disabled={!canSaveOwn || isBusy}
                onClick={() => onScopeChange(definition.key, "own")}
              >
                Set for me
              </button>
              <button
                type="button"
                className={scopeButtonClassName(selectedScope === "global")}
                data-testid={`foundation-setting-scope-global-${testKey}`}
                disabled={!canSaveGlobal || isBusy}
                title={!canSaveGlobal && definition.allowGlobalDefault ? "Requires foundation.settings.updateGlobal." : undefined}
                onClick={() => onScopeChange(definition.key, "global")}
              >
                Set for all
              </button>
            </div>
            {definition.allowGlobalDefault && !definition.canUpdateGlobal ? (
              <p className="text-xs text-[var(--foundation-color-text-subtle)]">
                Set for all requires foundation.settings.updateGlobal.
              </p>
            ) : null}
          </div>

          <div className="flex flex-wrap gap-2">
            <Button
              type="button"
              size="sm"
              icon={<Save className="size-4" aria-hidden="true" />}
              isLoading={isSaving}
              disabled={isBusy || (selectedScope === "own" && !canSaveOwn) || (selectedScope === "global" && !canSaveGlobal)}
              data-testid={`foundation-setting-save-${testKey}`}
              onClick={(event) => void onSave(definition, currentValue, selectedScope, event.currentTarget)}
            >
              Save
            </Button>
            <Button
              type="button"
              variant="secondary"
              size="sm"
              icon={<RotateCcw className="size-4" aria-hidden="true" />}
              isLoading={isClearing}
              disabled={isBusy || !canClear || (selectedScope === "global" && !canSaveGlobal)}
              data-testid={`foundation-setting-clear-${testKey}`}
              onClick={(event) => void onClear(definition, selectedScope, event.currentTarget)}
            >
              Reset
            </Button>
          </div>

          {message ? (
            <p
              className={cn(
                "text-sm",
                message.severity === "success"
                  ? "text-[var(--foundation-color-success-text)]"
                  : "text-[var(--foundation-color-error-text)]"
              )}
            >
              {message.text}
            </p>
          ) : null}

          {!hasChanged && !canClear ? (
            <p className="text-xs text-[var(--foundation-color-text-subtle)]">
              Current value is coming from {sourceLabel(resolved?.source ?? "ManifestDefault").toLowerCase()}.
            </p>
          ) : null}
        </div>
      </div>
    </article>
  );
}

type SettingValueEditorProps = {
  definition: FoundationSettingDefinitionDto;
  testKey: string;
  value: string;
  disabled: boolean;
  onChange: (value: string) => void;
};

function SettingValueEditor({ definition, testKey, value, disabled, onChange }: SettingValueEditorProps) {
  if (definition.valueType === "Boolean") {
    return (
      <SelectInput
        label="Value"
        value={value}
        options={[
          { value: "true", label: "Enabled" },
          { value: "false", label: "Disabled" }
        ]}
        disabled={disabled}
        data-testid={`foundation-setting-value-${testKey}`}
        onChange={(event) => onChange(event.target.value)}
      />
    );
  }

  if (definition.valueType === "Enum" || definition.allowedValues.length > 0) {
    return (
      <SelectInput
        label="Value"
        value={value}
        options={definition.allowedValues.map((allowedValue) => ({
          value: allowedValue,
          label: formatValueLabel(allowedValue)
        }))}
        disabled={disabled}
        data-testid={`foundation-setting-value-${testKey}`}
        onChange={(event) => onChange(event.target.value)}
      />
    );
  }

  return (
    <TextInput
      label="Value"
      value={value}
      disabled={disabled}
      data-testid={`foundation-setting-value-${testKey}`}
      onChange={(event) => onChange(event.target.value)}
    />
  );
}

function filterDefinitions(
  definitions: readonly FoundationSettingDefinitionDto[],
  definitionKeys: readonly string[] | undefined
) {
  if (!definitionKeys?.length) {
    return definitions;
  }

  const keyOrder = new Map(definitionKeys.map((key, index) => [key, index]));
  return definitions
    .filter((definition) => keyOrder.has(definition.key))
    .sort((left, right) => (keyOrder.get(left.key) ?? 0) - (keyOrder.get(right.key) ?? 0));
}

function groupDefinitions(definitions: readonly FoundationSettingDefinitionDto[]) {
  const groups = new Map<string, FoundationSettingDefinitionDto[]>();

  for (const definition of definitions) {
    const category = definition.category?.trim() || definition.namespace?.trim() || "General";
    groups.set(category, [...(groups.get(category) ?? []), definition]);
  }

  return [...groups.entries()].map(([category, items]) => ({ category, items }));
}

function getEditableValue(valueJson: string | null | undefined, valueType: FoundationSettingValueType) {
  const parsed = parseSettingValue<unknown>(valueJson, "");

  if (valueType === "Boolean") {
    return parsed === true ? "true" : "false";
  }

  if (valueType === "Number") {
    return typeof parsed === "number" ? String(parsed) : "";
  }

  if (typeof parsed === "string") {
    return parsed;
  }

  return parsed ? JSON.stringify(parsed) : "";
}

function serializeSettingValue(value: string, valueType: FoundationSettingValueType) {
  if (valueType === "Boolean") {
    return JSON.stringify(value === "true");
  }

  if (valueType === "Number") {
    return JSON.stringify(Number(value));
  }

  if (valueType === "Json") {
    return value;
  }

  return JSON.stringify(value);
}

function removeKey<TValue>(items: Record<string, TValue>, key: string) {
  const next = { ...items };
  delete next[key];
  return next;
}

function sourceLabel(source: FoundationSettingSource) {
  switch (source) {
    case "GlobalDefault":
      return "Global default";
    case "UserOverride":
      return "Your setting";
    case "ManifestDefault":
    default:
      return "App default";
  }
}

function sourceSeverity(source: FoundationSettingSource): StatusSeverity {
  switch (source) {
    case "GlobalDefault":
      return "info";
    case "UserOverride":
      return "success";
    case "ManifestDefault":
    default:
      return "neutral";
  }
}

function formatValueLabel(value: string) {
  if (!value) {
    return "-";
  }

  return value
    .replace(/([a-z0-9])([A-Z])/g, "$1 $2")
    .replace(/[_-]+/g, " ")
    .replace(/\b\w/g, (letter) => letter.toUpperCase());
}

function toTestKey(key: string) {
  return key.replace(/[^a-zA-Z0-9_-]+/g, "-").replace(/^-|-$/g, "");
}

function scopeButtonClassName(isSelected: boolean) {
  return cn(
    "h-8 rounded-[calc(var(--foundation-radius-control)-2px)] px-3 text-sm font-medium transition focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--foundation-color-border-strong)] disabled:cursor-not-allowed disabled:opacity-55",
    isSelected
      ? "bg-[var(--foundation-color-surface)] text-[var(--foundation-color-text)] shadow-[0_1px_2px_rgba(15,23,42,0.08)]"
      : "text-[var(--foundation-color-text-muted)] hover:bg-[var(--foundation-color-surface)]"
  );
}
