import type { FocusEventHandler } from "react";
import { TextInput, type TextInputProps } from "./TextInput";
import { cn } from "../utilities/cn";

export type MoneyInputProps = Omit<TextInputProps, "type" | "prefix" | "suffix" | "value" | "onChange" | "onBlur"> & {
  value: string;
  onValueChange: (value: string) => void;
  currencySymbol?: string;
  allowDecimals?: boolean;
  decimalScale?: number;
  onBlur?: FocusEventHandler<HTMLInputElement>;
};

export function MoneyInput({
  value,
  onValueChange,
  currencySymbol = "£",
  allowDecimals = false,
  decimalScale = 2,
  className,
  onBlur,
  min = 0,
  step = 100,
  ...props
}: MoneyInputProps) {
  return (
    <TextInput
      {...props}
      className={cn("text-right tabular-nums", className)}
      inputMode={allowDecimals ? "decimal" : "numeric"}
      min={min}
      onBlur={onBlur}
      onChange={(event) =>
        onValueChange(normalizeMoneyValue(event.target.value, { allowDecimals, decimalScale }))
      }
      prefix={currencySymbol}
      step={step}
      type="text"
      value={formatMoneyValue(value, { allowDecimals, decimalScale })}
    />
  );
}

function normalizeMoneyValue(
  value: string,
  {
    allowDecimals,
    decimalScale
  }: {
    allowDecimals: boolean;
    decimalScale: number;
  }
) {
  const compact = value.replace(/,/g, "").trim();
  if (!compact) {
    return "";
  }

  const isNegative = compact.startsWith("-");

  if (!allowDecimals) {
    const digits = compact.replace(/\D/g, "");
    if (!digits) {
      return isNegative ? "-" : "";
    }

    return `${isNegative ? "-" : ""}${digits}`;
  }

  const [integerPart = "", ...decimalParts] = compact.replace(/[^\d.]/g, "").split(".");
  const decimalPart = decimalParts.join("").slice(0, decimalScale);
  const normalizedInteger = `${isNegative ? "-" : ""}${integerPart}`;
  return decimalParts.length > 0
    ? `${normalizedInteger}.${decimalPart}`
    : normalizedInteger;
}

function formatMoneyValue(
  value: string,
  {
    allowDecimals,
    decimalScale
  }: {
    allowDecimals: boolean;
    decimalScale: number;
  }
) {
  const compact = normalizeMoneyValue(value, { allowDecimals, decimalScale });
  if (!compact) {
    return "";
  }

  if (compact === "-") {
    return compact;
  }

  const [integerPart = "", decimalPart] = compact.split(".");
  const isNegative = integerPart.startsWith("-");
  const unsignedInteger = integerPart.replace(/^-/, "");
  const normalizedInteger = unsignedInteger.replace(/^0+(?=\d)/, "") || "0";
  const groupedInteger = `${isNegative ? "-" : ""}${normalizedInteger.replace(/\B(?=(\d{3})+(?!\d))/g, ",")}`;
  return allowDecimals && decimalPart !== undefined
    ? `${groupedInteger}.${decimalPart}`
    : groupedInteger;
}
