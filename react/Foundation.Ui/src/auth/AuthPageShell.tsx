import { ArrowLeft } from "lucide-react";
import { useState, type ComponentProps, type CSSProperties, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { Button } from "../components/Button";
import { createFoundationThemeStyle } from "../theme/themeUtils";
import type { FoundationAppManifest } from "../types/appManifest";
import { cn } from "../utilities/cn";
import { resolveFoundationAuthConfig } from "./authPageConfig";

type AuthPageShellProps = {
  manifest: FoundationAppManifest;
  title: string;
  subtitle?: string;
  icon?: ReactNode;
  children: ReactNode;
  cardSize?: "default" | "wide";
  showBrandSummary?: boolean;
};

type AuthActionRowProps = {
  children: ReactNode;
  backLink: {
    href: string;
    label: string;
  };
};

type AuthBackActionProps = {
  label: string;
  testId?: string;
} & (
  | {
      href: string;
      onClick?: never;
    }
  | {
      href?: never;
      onClick: () => void;
    }
);

type AuthPrimarySubmitActionProps = Omit<
  ComponentProps<typeof Button>,
  "icon" | "type" | "variant"
>;

const authBackActionClasses =
  "inline-flex h-10 shrink-0 items-center justify-center gap-2 rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] px-4 text-sm font-medium text-[var(--foundation-color-text)] transition hover:bg-[var(--foundation-color-surface-muted)] focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--foundation-color-border-strong)]";

export function AuthPageShell({
  manifest,
  title,
  subtitle,
  icon,
  children,
  cardSize = "default",
  showBrandSummary = true
}: AuthPageShellProps) {
  const authConfig = resolveFoundationAuthConfig(manifest);
  const style = createAuthPageStyle(manifest);
  const hasFrameLogo = authConfig.visual.logoPlacement === "frame-start";
  const hasBrandStrip = authConfig.visual.logoPlacement === "brand-strip";
  const hasBrandSummary = showBrandSummary && authConfig.visual.brandSummary !== "hidden";
  const hasBrandBlockLogo = authConfig.visual.logoPlacement === "brand-block";
  const hasCardBrandBlock =
    authConfig.visual.brandSummaryPlacement === "card" && (hasBrandSummary || hasBrandBlockLogo);

  return (
    <main
      className="min-h-screen bg-[var(--foundation-color-background)] bg-cover bg-center bg-no-repeat text-[var(--foundation-color-text)]"
      data-foundation-theme={manifest.appId}
      data-testid="foundation-auth-page"
      style={style}
    >
      <div className="relative flex min-h-screen flex-col">
        {hasBrandStrip ? (
          <header
            className="shrink-0 bg-white px-4 py-4 shadow-sm sm:px-6 lg:px-10"
            data-testid="foundation-auth-brand-strip"
          >
            <div className="flex w-full items-center" data-testid="foundation-auth-brand-strip-content">
              <AuthBrandLogo manifest={manifest} placement="brand-strip" />
            </div>
          </header>
        ) : null}

        {hasFrameLogo ? (
          <div
            data-testid="foundation-auth-frame-logo"
            style={{ insetInlineStart: "2.5rem", position: "absolute", top: "1.25rem", zIndex: 10 }}
          >
            <AuthBrandLogo manifest={manifest} placement="frame-start" />
          </div>
        ) : null}

        <div
          className={cn(
            "flex flex-1 items-center justify-center px-4 pb-8 sm:px-6",
            hasFrameLogo ? "pt-28 sm:pt-32" : "pt-8"
          )}
        >
          <section
            className="grid w-full gap-5"
            aria-label={authConfig.brand.title}
            style={{ maxWidth: cardSize === "wide" ? "36rem" : "28rem" }}
          >
            {!hasCardBrandBlock ? (
              <AuthBrandBlock manifest={manifest} showSummary={hasBrandSummary} />
            ) : null}

            <section
              className="rounded-[var(--foundation-radius-card)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] p-6 shadow-xl"
              data-testid="foundation-auth-card"
            >
              <header className="mb-6 text-center">
                {hasCardBrandBlock ? (
                  <div
                    className={cn(
                      "mb-6",
                      hasBrandSummary
                        ? "border-b border-[var(--foundation-color-border)] pb-6"
                        : undefined
                    )}
                    data-testid="foundation-auth-card-brand-block"
                  >
                    <AuthBrandBlock manifest={manifest} showSummary={hasBrandSummary} />
                  </div>
                ) : null}
                {icon ? (
                  <div className="mx-auto mb-3 flex size-10 items-center justify-center rounded-[var(--foundation-radius-control)] bg-[var(--foundation-color-primary-soft)] text-[var(--foundation-color-primary)]">
                    {icon}
                  </div>
                ) : null}
                {hasBrandSummary ? (
                  <h2 className="text-2xl font-semibold text-[var(--foundation-color-text)]">{title}</h2>
                ) : (
                  <h1 className="text-2xl font-semibold text-[var(--foundation-color-text)]">{title}</h1>
                )}
                {subtitle ? <p className="mt-2 text-sm text-[var(--foundation-color-text-subtle)]">{subtitle}</p> : null}
              </header>

              {children}
            </section>
          </section>
        </div>

        <AuthFooter manifest={manifest} />
      </div>
    </main>
  );
}

export function AuthActionRow({ children, backLink }: AuthActionRowProps) {
  return (
    <div className="flex flex-wrap items-center gap-3" data-testid="foundation-auth-action-row">
      <div className="min-w-48 flex-1 [&>*]:w-full">{children}</div>
      <AuthBackAction
        href={backLink.href}
        label={backLink.label}
        testId="foundation-auth-back"
      />
    </div>
  );
}

export function AuthBackAction(props: AuthBackActionProps) {
  const content = (
    <>
      <ArrowLeft className="size-4" aria-hidden="true" />
      {props.label}
    </>
  );
  const className = cn("ml-auto", authBackActionClasses);
  const sharedProps = {
    className,
    "data-foundation-auth-action-role": "back",
    "data-testid": props.testId
  };

  if ("href" in props && props.href !== undefined) {
    return (
      <Link {...sharedProps} to={props.href}>
        {content}
      </Link>
    );
  }

  return (
    <button {...sharedProps} type="button" onClick={props.onClick}>
      {content}
    </button>
  );
}

export function AuthPrimarySubmitAction(props: AuthPrimarySubmitActionProps) {
  return <Button {...props} type="submit" />;
}

function AuthBrandBlock({
  manifest,
  showSummary = true
}: {
  manifest: FoundationAppManifest;
  showSummary?: boolean;
}) {
  const authConfig = resolveFoundationAuthConfig(manifest);
  const hasSummary = showSummary && authConfig.visual.brandSummary !== "hidden";
  const showLogo = authConfig.visual.logoPlacement === "brand-block";

  if (!hasSummary && !showLogo) {
    return null;
  }

  return (
    <div className="text-center" data-testid="foundation-auth-brand-block">
      {showLogo ? <AuthBrandLogo manifest={manifest} placement="brand-block" /> : null}

      {hasSummary && authConfig.brand.leadIn ? (
        <p className={cn("text-sm font-medium text-[var(--foundation-color-text-muted)]", showLogo ? "mt-4" : "mt-0")}>
          {authConfig.brand.leadIn}
        </p>
      ) : null}
      {hasSummary ? (
        <h1 className="mt-1 text-2xl font-semibold text-[var(--foundation-color-text)]">
          {authConfig.brand.title}
        </h1>
      ) : null}
      {hasSummary && authConfig.brand.supportText ? (
        <p className="mx-auto mt-3 max-w-xl text-sm text-[var(--foundation-color-text-subtle)]">
          {authConfig.brand.supportText}
        </p>
      ) : null}
    </div>
  );
}

function AuthBrandLogo({
  manifest,
  placement
}: {
  manifest: FoundationAppManifest;
  placement: "brand-block" | "frame-start" | "brand-strip";
}) {
  const authConfig = resolveFoundationAuthConfig(manifest);
  const logo = authConfig.brand.logo;
  const [imageFailed, setImageFailed] = useState(false);
  const imageLogo = imageFailed ? undefined : logo?.image;
  const imageAlt = imageLogo?.decorative ? "" : imageLogo?.alt ?? authConfig.brand.title;
  const textLogo = logo?.text;
  const isLarge = authConfig.visual.logoSize === "large";
  const frameLogoStyle =
    placement !== "brand-block"
      ? ({
          height: isLarge ? "4.5rem" : "3.5rem",
          maxWidth: isLarge ? "17rem" : "14rem",
          objectFit: "contain",
          width: "auto"
        } satisfies CSSProperties)
      : undefined;

  if (imageLogo?.src) {
    return (
      <img
        className={cn(
          "object-contain",
          placement !== "brand-block"
            ? undefined
            : isLarge
              ? "mx-auto max-h-16 max-w-sm"
              : "mx-auto max-h-12 max-w-xs"
        )}
        style={frameLogoStyle}
        src={imageLogo.src}
        alt={imageAlt}
        onError={() => setImageFailed(true)}
        data-testid={resolveAuthLogoTestId(placement, "image")}
      />
    );
  }

  if (!textLogo) {
    return null;
  }

  return (
    <div
      className={cn(
        "inline-flex items-center justify-center font-bold text-[var(--foundation-color-primary)]",
        placement !== "brand-block"
          ? isLarge
            ? "min-h-14 text-4xl"
            : "min-h-11 text-3xl"
          : textLogo.length <= 2
            ? "mx-auto size-11 rounded-[var(--foundation-radius-control)] bg-[var(--foundation-color-primary-soft)] text-lg"
            : "mx-auto min-h-11 text-3xl"
      )}
      aria-label={`${textLogo} logo`}
      data-testid={resolveAuthLogoTestId(placement, "text")}
    >
      {textLogo}
    </div>
  );
}

function resolveAuthLogoTestId(
  placement: "brand-block" | "frame-start" | "brand-strip",
  kind: "image" | "text"
) {
  if (placement === "frame-start") {
    return `foundation-auth-frame-logo-${kind}`;
  }

  if (placement === "brand-strip") {
    return `foundation-auth-brand-strip-logo-${kind}`;
  }

  return `foundation-auth-brand-logo-${kind}`;
}

function AuthFooter({ manifest }: { manifest: FoundationAppManifest }) {
  const authConfig = resolveFoundationAuthConfig(manifest);
  const links = authConfig.footer.links ?? [];
  const isBrandFooter = authConfig.footer.presentation?.variant === "brand";

  if (!authConfig.footer.legalText && links.length === 0) {
    return null;
  }

  return (
    <footer
      className={cn(
        "border-t px-4 text-center",
        isBrandFooter
          ? "border-[var(--foundation-color-primary)] bg-[var(--foundation-color-primary)] py-5 text-base font-medium text-[var(--foundation-color-on-primary)]"
          : "border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] py-4 text-xs text-[var(--foundation-color-text-muted)]"
      )}
      data-testid="foundation-auth-footer"
    >
      <div className="mx-auto flex max-w-5xl flex-wrap items-center justify-center gap-x-3 gap-y-2">
        {authConfig.footer.legalText ? <span>{authConfig.footer.legalText}</span> : null}
        {isBrandFooter && authConfig.footer.legalText && links.length > 0 ? (
          <span aria-hidden="true" data-testid="foundation-auth-footer-separator">
            |
          </span>
        ) : null}
        {links.map((link) => (
          <a
            key={`${link.href}-${link.label}`}
            className={cn(
              "font-medium focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2",
              isBrandFooter
                ? "text-[var(--foundation-color-on-primary)] underline-offset-4 hover:underline focus-visible:outline-[var(--foundation-color-on-primary)]"
                : "text-[var(--foundation-color-primary)] hover:text-[var(--foundation-color-primary-hover)] focus-visible:outline-[var(--foundation-color-primary)]"
            )}
            href={link.href}
            title={link.title}
            target={link.target}
            rel={link.rel}
          >
            {link.label}
          </a>
        ))}
      </div>
    </footer>
  );
}

function createAuthPageStyle(manifest: FoundationAppManifest) {
  const authConfig = resolveFoundationAuthConfig(manifest);
  const themeStyle = createFoundationThemeStyle(manifest.theme);
  const backgroundLayers: string[] = [];

  if (authConfig.visual.backgroundOverlayColor) {
    backgroundLayers.push(
      `linear-gradient(${authConfig.visual.backgroundOverlayColor}, ${authConfig.visual.backgroundOverlayColor})`
    );
  }

  if (authConfig.visual.backgroundImage?.src) {
    backgroundLayers.push(`url("${authConfig.visual.backgroundImage.src}")`);
  }

  if (!authConfig.visual.backgroundColor && backgroundLayers.length === 0) {
    return themeStyle;
  }

  return {
    ...themeStyle,
    ...(authConfig.visual.backgroundColor ? { backgroundColor: authConfig.visual.backgroundColor } : {}),
    ...(backgroundLayers.length > 0 ? { backgroundImage: backgroundLayers.join(", ") } : {})
  } satisfies CSSProperties;
}
