import type { ComponentPropsWithoutRef } from "react";
import {
  File,
  FileArchive,
  FileCode2,
  FileImage,
  FileSpreadsheet,
  FileText,
  FileType,
  Folder,
  FolderOpen,
  type LucideIcon
} from "lucide-react";
import { cn } from "../../lib/cn";

export type MetronicFileTypeKind = "file" | "folder";

export type MetronicFileTypeIconProps = Omit<ComponentPropsWithoutRef<"span">, "children"> & {
  extension?: string | null;
  kind?: MetronicFileTypeKind;
  mimeType?: string | null;
  open?: boolean;
  size?: "sm" | "md" | "lg";
};

type FileTypePresentation = {
  icon: LucideIcon;
  label: string;
};

/**
 * Maps verified generic file hints to the installed icon set. Hosts supply
 * hints only; the component never derives a type from a local file path.
 */
export function MetronicFileTypeIcon({
  className,
  extension,
  kind = "file",
  mimeType,
  open = false,
  size = "md",
  ...props
}: MetronicFileTypeIconProps) {
  const presentation = getMetronicFileTypePresentation({ extension, kind, mimeType, open });
  const Icon = presentation.icon;

  return (
    <span
      aria-label={presentation.label}
      className={cn(
        "inline-flex shrink-0 items-center justify-center text-muted-foreground",
        size === "sm" && "[&_svg]:size-4",
        size === "md" && "[&_svg]:size-5",
        size === "lg" && "[&_svg]:size-6",
        className
      )}
      data-file-type={presentation.label.toLocaleLowerCase().replaceAll(" ", "-")}
      data-slot="file-type-icon"
      role="img"
      title={presentation.label}
      {...props}
    >
      <Icon aria-hidden="true" />
    </span>
  );
}

export function getMetronicFileTypePresentation({
  extension,
  kind = "file",
  mimeType,
  open = false
}: Pick<MetronicFileTypeIconProps, "extension" | "kind" | "mimeType" | "open">): FileTypePresentation {
  if (kind === "folder") {
    return { icon: open ? FolderOpen : Folder, label: open ? "Open folder" : "Folder" };
  }

  const normalizedExtension = extension?.trim().replace(/^\./, "").toLocaleLowerCase();
  const normalizedMimeType = mimeType?.trim().toLocaleLowerCase() ?? "";

  if (["xls", "xlsx", "csv"].includes(normalizedExtension ?? "") || normalizedMimeType.includes("spreadsheet") || normalizedMimeType === "text/csv") {
    return { icon: FileSpreadsheet, label: "Spreadsheet file" };
  }

  if (["txt", "md", "log"].includes(normalizedExtension ?? "") || normalizedMimeType.startsWith("text/")) {
    return { icon: FileText, label: "Text file" };
  }

  if (["json", "xml"].includes(normalizedExtension ?? "") || normalizedMimeType.includes("json") || normalizedMimeType.includes("xml")) {
    return { icon: FileCode2, label: "Code or data file" };
  }

  if (["zip", "7z", "rar", "tar", "gz"].includes(normalizedExtension ?? "") || normalizedMimeType.includes("zip") || normalizedMimeType.includes("compressed")) {
    return { icon: FileArchive, label: "Archive file" };
  }

  if (normalizedExtension === "pdf" || normalizedMimeType === "application/pdf") {
    return { icon: FileType, label: "PDF file" };
  }

  if (normalizedMimeType.startsWith("image/") || ["png", "jpg", "jpeg", "gif", "webp", "svg"].includes(normalizedExtension ?? "")) {
    return { icon: FileImage, label: "Image file" };
  }

  return { icon: File, label: "File" };
}
