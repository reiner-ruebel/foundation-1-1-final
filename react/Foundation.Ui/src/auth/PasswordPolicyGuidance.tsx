import type { PasswordPolicyDto } from "./authTypes";

export function PasswordPolicyGuidance({ policy }: { policy: PasswordPolicyDto | null | undefined }) {
  if (!policy) {
    return <p className="text-sm text-[var(--foundation-color-text-subtle)]" data-testid="foundation-password-policy">Loading password requirements…</p>;
  }

  const requirements = [
    `at least ${policy.minimumLength} characters`,
    policy.requireUppercase ? "an uppercase letter" : null,
    policy.requireLowercase ? "a lowercase letter" : null,
    policy.requireDigit ? "a number" : null,
    policy.requireSpecialCharacter ? "a special character" : null
  ].filter(Boolean).join(", ");
  const excluded = policy.disallowedCharacters
    ? ` Do not use: ${Array.from(policy.disallowedCharacters).join(" ")}.`
    : "";

  return <p className="text-sm text-[var(--foundation-color-text-subtle)]" data-testid="foundation-password-policy">Use {requirements}.{excluded}</p>;
}
