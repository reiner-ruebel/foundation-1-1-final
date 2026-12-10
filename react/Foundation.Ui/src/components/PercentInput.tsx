import type { FocusEventHandler } from "react";
import { TextInput, type TextInputProps } from "./TextInput";
import { cn } from "../utilities/cn";

export type PercentInputProps = Omit<TextInputProps, "type" | "prefix" | "suffix" | "value" | "onChange" | "onBlur"> & {
  value: string;
  onValueChange: (value: string) => void;
  onBlur?: FocusEventHandler<HTMLInputElement>;
};

export function PercentInput({
  value,
  onValueChange,
  className,
  onBlur,
  min = 0,
  max = 100,
  step = 5,
  ...props
}: PercentInputProps) {
  return (
    <TextInput
      {...props}
      className={cn("text-right tabular-nums", className)}
      inputMode="decimal"
      max={max}
      min={min}
      onBlur={onBlur}
      onChange={(event) => onValueChange(event.target.value)}
      step={step}
      suffix="%"
      type="number"
      value={value}
    />
  );
}
