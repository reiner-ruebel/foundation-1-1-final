import { useState } from "react";
import { Button } from "../components/Button";
import { Card } from "../components/Card";
import { TextInput } from "../components/TextInput";
import type { FoundationFileUploadInput } from "./types";

type FileUploadPanelProps = {
  defaultGroup?: string;
  isUploading?: boolean;
  canUpload?: boolean;
  onUpload: (input: FoundationFileUploadInput) => void | Promise<void>;
};

export function FileUploadPanel({
  defaultGroup = "Files",
  isUploading = false,
  canUpload = true,
  onUpload
}: FileUploadPanelProps) {
  const [file, setFile] = useState<File | null>(null);
  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [group, setGroup] = useState(defaultGroup);
  const [validationError, setValidationError] = useState<string | null>(null);

  const submit = async () => {
    if (!file) {
      setValidationError("Choose a file first.");
      return;
    }

    setValidationError(null);
    await onUpload({
      file,
      title: title.trim(),
      description: description.trim(),
      group: group.trim()
    });
  };

  return (
    <Card title="Upload" description="Add a file to the current technical file area.">
      <div className="grid gap-4">
        <label className="grid gap-1.5">
          <span className="text-sm font-medium text-[var(--foundation-color-text-muted)]">File</span>
          <input
            className="block w-full rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] px-3 py-2 text-sm text-[var(--foundation-color-text)] file:mr-3 file:rounded-md file:border-0 file:bg-[var(--foundation-color-neutral-soft)] file:px-3 file:py-1.5 file:text-sm file:font-medium file:text-[var(--foundation-color-neutral-text)]"
            disabled={!canUpload || isUploading}
            type="file"
            onChange={(event) => {
              setValidationError(null);
              setFile(event.target.files?.[0] ?? null);
            }}
          />
          {validationError ? <span className="text-sm text-[var(--foundation-color-error)]">{validationError}</span> : null}
        </label>

        <TextInput
          label="Title"
          placeholder={file?.name ?? "Optional display title"}
          value={title}
          disabled={!canUpload || isUploading}
          onChange={(event) => setTitle(event.target.value)}
        />
        <TextInput
          label="Description"
          placeholder="Optional file note"
          value={description}
          disabled={!canUpload || isUploading}
          onChange={(event) => setDescription(event.target.value)}
        />
        <TextInput
          label="Group"
          hint="Backend group/scope for this upload."
          value={group}
          disabled={!canUpload || isUploading}
          onChange={(event) => setGroup(event.target.value)}
        />

        <Button type="button" disabled={!canUpload} isLoading={isUploading} onClick={submit}>
          Upload file
        </Button>

        {!canUpload ? (
          <p className="text-sm text-[var(--foundation-color-text-subtle)]">Upload is not available for your current permissions.</p>
        ) : null}
      </div>
    </Card>
  );
}
