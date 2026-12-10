import { createContext, useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { ApiClient } from "../api/apiClient";
import { ApiError, getApiErrorMessage } from "../api/apiErrors";
import { AuthClient } from "./authClient";
import { withAuthSessionLock } from "./authSessionLock";
import { isSameVerifiedAuthFlow, sameImpersonationIdentity, sameVerifiedUser } from "./authSessionContinuity";
import type { CurrentUserDto, FoundationImpersonationUiContextDto, LoginResultDto, PasswordPolicyDto, SessionExtensionResultDto, StoredAuthSession, TokenResultDto } from "./authTypes";
import {
  clearStoredAuthSession,
  readStoredAuthSession,
  requireAuthStorageKey,
  writeStoredAuthSession
} from "./tokenStorage";

type AuthStatus = "checking" | "authenticated" | "unauthenticated" | "error";

type AuthContextValue = {
  status: AuthStatus;
  user: CurrentUserDto | null;
  error: string | null;
  /**
   * A non-secret, in-memory discriminator for the current authenticated
   * browser session. It is deliberately not derived from or persisted with
   * access or refresh tokens.
   */
  sessionIdentity: string | null;
  sessionExpiresAtUtc?: string | null;
  impersonationContext: FoundationImpersonationUiContextDto | null;
  startImpersonation: (targetUserId: string, targetLabel: string, password: string, authenticatorCode: string) => Promise<void>;
  returnFromImpersonation: () => Promise<void>;
  login: (userNameOrEmail: string, password: string) => Promise<LoginResultDto>;
  completeTwoFactorLogin: (twoFactorSessionId: string, code: string) => Promise<LoginResultDto>;
  confirmTwoFactorEnrollment: (twoFactorEnrollmentSessionId: string, code: string) => Promise<void>;
  extendSession: () => Promise<SessionExtensionResultDto>;
  logout: () => Promise<void>;
  retrySessionRestore: () => Promise<void>;
  apiClient: ApiClient;
  authClient: AuthClient;
  forcedPasswordChange?: { sessionId: string; policy: PasswordPolicyDto | null } | null;
  clearForcedPasswordChange?: () => void;
};

export const AuthContext = createContext<AuthContextValue | null>(null);

export type AuthProviderProps = {
  children: ReactNode;
  storageKey: string;
  /**
   * Opt in to one server-authoritative extension after an authenticated browser
   * reload. Fresh login and token refresh never use this path.
   */
  extendRestoredSession?: boolean;
};

export function AuthProvider({ children, storageKey, extendRestoredSession = false }: AuthProviderProps) {
  const configuredStorageKey = requireAuthStorageKey(storageKey);
  const storageKeyRef = useRef(configuredStorageKey);
  if (storageKeyRef.current !== configuredStorageKey) {
    throw new Error("AuthProvider storageKey cannot change while the provider is mounted.");
  }

  const sessionRef = useRef(readStoredAuthSession(storageKeyRef.current));
  const restoredAccessTokenRef = useRef(sessionRef.current?.accessToken ?? null);
  const extendsRestoredSessionRef = useRef(Boolean(extendRestoredSession && sessionRef.current?.accessToken));
  const restoredSessionExtensionStartedRef = useRef(false);
  const sessionIdentitySequenceRef = useRef(0);
  const sessionGenerationRef = useRef(0);
  const verifiedRef = useRef<{ session: StoredAuthSession; user: CurrentUserDto; context: FoundationImpersonationUiContextDto | null } | null>(null);
  const [status, setStatus] = useState<AuthStatus>(() =>
    sessionRef.current?.accessToken ? "checking" : "unauthenticated"
  );
  const [user, setUser] = useState<CurrentUserDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [storedSessionRevision, setStoredSessionRevision] = useState(0);
  const [sessionIdentity, setSessionIdentity] = useState<string | null>(() =>
    sessionRef.current?.accessToken ? createOpaqueSessionIdentity(sessionIdentitySequenceRef) : null
  );
  const [sessionExpiresAtUtc, setSessionExpiresAtUtc] = useState<string | null>(
    () => sessionRef.current?.sessionExpiresAtUtc ?? null
  );
  const [impersonationContext, setImpersonationContext] = useState<FoundationImpersonationUiContextDto | null>(null);
  const [forcedPasswordChange, setForcedPasswordChange] = useState<{ sessionId: string; policy: PasswordPolicyDto | null } | null>(null);

  const clearSession = useCallback(() => {
    sessionGenerationRef.current += 1;
    sessionRef.current = null;
    verifiedRef.current = null;
    clearStoredAuthSession(storageKeyRef.current);
    setSessionExpiresAtUtc(null);
    setSessionIdentity(null);
    setImpersonationContext(null);
    setUser(null);
    setStatus("unauthenticated");
    setForcedPasswordChange(null);
  }, []);

  const synchronizeAuthSession = useCallback(() => {
    const shared = readStoredAuthSession(storageKeyRef.current);
    const current = sessionRef.current;
    if (!shared) {
      if (current) clearSession();
      return;
    }
    if (current?.accessToken === shared.accessToken && current?.refreshToken === shared.refreshToken &&
        current?.clientAuthFlowId === shared.clientAuthFlowId &&
        JSON.stringify(current?.impersonationContext ?? null) === JSON.stringify(shared.impersonationContext ?? null)) return;
    const retainView = verifiedRef.current && isSameVerifiedAuthFlow(verifiedRef.current.session, shared);
    sessionRef.current = shared;
    setSessionExpiresAtUtc(shared.sessionExpiresAtUtc ?? null);
    // Credential/request fences always advance on adoption. UI continuity is a
    // separate decision and never allows pre-adoption intent to be retargeted.
    sessionGenerationRef.current += 1;
    if (!retainView) {
      verifiedRef.current = null;
      setImpersonationContext(null);
      setUser(null);
      setStatus("checking");
      setSessionIdentity(createOpaqueSessionIdentity(sessionIdentitySequenceRef));
    }
    // Also reconcile synchronously after acquiring a browser lock: storage events
    // can arrive later than the sibling's completed refresh and stored write.
    setStoredSessionRevision(value => value + 1);
  }, [clearSession]);

  const storeRenewedSession = useCallback((token: TokenResultDto) => {
    const current = sessionRef.current;
    if (!current) return;
    const verified = verifiedRef.current;
    const context = verified ? verified.context : current.impersonationContext;
    const candidate = { ...token, clientAuthFlowId: current.clientAuthFlowId, impersonationContext: context };
    if (verified && !isSameVerifiedAuthFlow(verified.session, candidate)) {
      // Missing/legacy metadata is uncertain too. Fence old intent before it can
      // retry with a renewed token carrying a changed company or security scope.
      sessionGenerationRef.current += 1;
      verifiedRef.current = null;
      setSessionIdentity(createOpaqueSessionIdentity(sessionIdentitySequenceRef));
      setUser(null);
      setImpersonationContext(null);
      setStatus("checking");
    }
    sessionRef.current = writeStoredAuthSession(storageKeyRef.current, token, context, current.clientAuthFlowId ?? null);
    setSessionExpiresAtUtc(sessionRef.current.sessionExpiresAtUtc ?? null);
    // Effective server permissions can change without a JWT claim change.
    if (verified) setStoredSessionRevision(value => value + 1);
  }, []);

  const apiClient = useMemo(
    () =>
      new ApiClient({
        getAccessToken: () => sessionRef.current?.accessToken ?? null,
        getAccessTokenExpiresAtUtc: () => sessionRef.current?.expiresAtUtc ?? null,
        getAuthSessionVersion: () => sessionGenerationRef.current,
        getRefreshToken: () => sessionRef.current?.refreshToken ?? null,
        runWithSessionLock: action => withAuthSessionLock(storageKeyRef.current, action),
        synchronizeAuthSession,
        onTokenRefreshed: (token: TokenResultDto, sourceRefreshToken: string) => {
          if (sessionRef.current?.refreshToken !== sourceRefreshToken) return;
          storeRenewedSession(token);
        },
        onUnauthorized: clearSession
      }),
    [clearSession, storeRenewedSession, synchronizeAuthSession]
  );

  const authClient = useMemo(() => new AuthClient(apiClient), [apiClient]);

  const loadCurrentUser = useCallback(async () => {
    const sourceGeneration = sessionGenerationRef.current;
    const previous = verifiedRef.current;
    const retainView = Boolean(previous && sessionRef.current && isSameVerifiedAuthFlow(previous.session, sessionRef.current));
    if (!retainView) setStatus("checking");
    setError(null);

    try {
      const [currentUser, serverImpersonationContext] = await Promise.all([
        authClient.me(),
        authClient.getImpersonationContext()
      ]);
      synchronizeAuthSession();
      if (sessionGenerationRef.current !== sourceGeneration) return;
      if (!currentUser?.isAuthenticated) {
        clearSession();
        return;
      }

      const storedContext = sessionRef.current?.impersonationContext;
      const confirmedContext: FoundationImpersonationUiContextDto | null = isServerImpersonationContext(serverImpersonationContext)
        ? {
            ...serverImpersonationContext,
            originalActorLabel: storedContext?.originalActorUserId === serverImpersonationContext.originalActorUserId
              ? storedContext.originalActorLabel
              : serverImpersonationContext.originalActorUserId,
            effectiveSubjectLabel: storedContext?.effectiveSubjectUserId === serverImpersonationContext.effectiveSubjectUserId
              ? storedContext.effectiveSubjectLabel
              : (currentUser.displayName || currentUser.userName || currentUser.email || serverImpersonationContext.effectiveSubjectUserId)
          }
        : null;
      if (sessionRef.current) {
        // Verification is a reader, never a credential writer. A cross-tab
        // rotation can occur even between synchronous getItem/setItem calls in
        // separate runtimes; publishing me/context must not restore old tokens.
        if (retainView && previous && (!sameVerifiedUser(previous.user, currentUser) || !sameImpersonationIdentity(previous.context, confirmedContext))) {
          sessionGenerationRef.current += 1;
          setSessionIdentity(createOpaqueSessionIdentity(sessionIdentitySequenceRef));
        }
        verifiedRef.current = { session: { ...sessionRef.current, impersonationContext: confirmedContext }, user: currentUser, context: confirmedContext };
      }
      setImpersonationContext(confirmedContext);
      setUser(currentUser);
      setStatus("authenticated");
    } catch (loadError) {
      synchronizeAuthSession();
      if (sessionGenerationRef.current !== sourceGeneration) return;
      if (loadError instanceof ApiError && loadError.status === 401) {
        clearSession();
        return;
      }

      const message = getApiErrorMessage(loadError);
      setError(message);
      setStatus("error");
    }
  }, [authClient, clearSession, synchronizeAuthSession]);

  useEffect(() => {
    if (sessionRef.current?.accessToken) {
      void loadCurrentUser();
    }
  }, [loadCurrentUser, storedSessionRevision]);

  useEffect(() => {
    const reconcileStoredSession = (event: StorageEvent) => {
      if (event.storageArea !== window.localStorage || event.key !== storageKeyRef.current) {
        return;
      }

      synchronizeAuthSession();
    };

    window.addEventListener("storage", reconcileStoredSession);
    return () => window.removeEventListener("storage", reconcileStoredSession);
  }, [synchronizeAuthSession]);

  const login = useCallback(
    async (userNameOrEmail: string, password: string) => {
      const result = await authClient.login({ userNameOrEmail, password });

      if (result.requiresPasswordChange) {
        if (!result.passwordChangeSessionId) {
          throw new Error("The password-change response did not include a session id.");
        }
        setForcedPasswordChange({ sessionId: result.passwordChangeSessionId, policy: result.passwordPolicy ?? null });
        return result;
      }

      if (result.requiresTwoFactor || result.requiresTwoFactorEnrollment) {
        return result;
      }

      if (!result.token?.accessToken) {
        throw new Error("The login response did not include an access token.");
      }

      verifiedRef.current = null;
      sessionRef.current = writeStoredAuthSession(storageKeyRef.current, result.token);
      sessionGenerationRef.current += 1;
      setSessionExpiresAtUtc(sessionRef.current.sessionExpiresAtUtc ?? null);
      setSessionIdentity(createOpaqueSessionIdentity(sessionIdentitySequenceRef));
      await loadCurrentUser();
      return result;
    },
    [authClient, loadCurrentUser]
  );

  const completeTwoFactorLogin = useCallback(
    async (twoFactorSessionId: string, code: string) => {
      const result = await authClient.completeTwoFactorLogin({ twoFactorSessionId, code });
      if (result.requiresPasswordChange) {
        if (!result.passwordChangeSessionId) {
          throw new Error("The password-change response did not include a session id.");
        }
        setForcedPasswordChange({ sessionId: result.passwordChangeSessionId, policy: result.passwordPolicy ?? null });
        return result;
      }
      if (!result.token?.accessToken) {
        throw new Error("The two-factor response did not include an access token.");
      }

      verifiedRef.current = null;
      sessionRef.current = writeStoredAuthSession(storageKeyRef.current, result.token);
      sessionGenerationRef.current += 1;
      setSessionExpiresAtUtc(sessionRef.current.sessionExpiresAtUtc ?? null);
      setSessionIdentity(createOpaqueSessionIdentity(sessionIdentitySequenceRef));
      await loadCurrentUser();
      return result;
    },
    [authClient, loadCurrentUser]
  );

  const confirmTwoFactorEnrollment = useCallback(
    async (twoFactorEnrollmentSessionId: string, code: string) => {
      const token = await authClient.confirmTwoFactorEnrollment({
        twoFactorEnrollmentSessionId,
        code
      });
      if (!token?.accessToken) {
        throw new Error("The two-factor enrollment response did not include an access token.");
      }

      verifiedRef.current = null;
      sessionRef.current = writeStoredAuthSession(storageKeyRef.current, token);
      sessionGenerationRef.current += 1;
      setSessionExpiresAtUtc(sessionRef.current.sessionExpiresAtUtc ?? null);
      setSessionIdentity(createOpaqueSessionIdentity(sessionIdentitySequenceRef));
      await loadCurrentUser();
    },
    [authClient, loadCurrentUser]
  );

  const extendSession = useCallback(async () => {
    const sourceGeneration = sessionGenerationRef.current;
    return withAuthSessionLock(storageKeyRef.current, async () => {
      synchronizeAuthSession();
      if (sourceGeneration !== sessionGenerationRef.current) throw new Error("The session changed before it could be extended.");
      const currentSession = sessionRef.current;
      if (!currentSession?.accessToken || !currentSession.refreshToken) {
        throw new Error("The current session cannot be extended.");
      }
      let expectedAccessToken = currentSession.accessToken;
      let expectedRefreshToken = currentSession.refreshToken;
      const assertCurrentSource = () => {
        synchronizeAuthSession();
        if (sourceGeneration !== sessionGenerationRef.current ||
            sessionRef.current?.accessToken !== expectedAccessToken ||
            sessionRef.current?.refreshToken !== expectedRefreshToken) {
          throw new Error("The session changed while it was being extended.");
        }
      };

      const storeExtensionResult = (result: SessionExtensionResultDto, refreshToken: string) => {
        assertCurrentSource();
        if (!result?.accessToken || !result.sessionExpiresAtUtc) {
          throw new Error("The session extension response did not include access metadata.");
        }

        const updatedToken: TokenResultDto = {
          accessToken: result.accessToken,
          refreshToken,
          expiresAtUtc: result.expiresAtUtc,
          refreshTokenExpiresAtUtc: result.refreshTokenExpiresAtUtc,
          sessionExpiresAtUtc: result.sessionExpiresAtUtc,
          tokenType: result.tokenType
        };
        storeRenewedSession(updatedToken);
        return result;
      };

      const now = Date.now();
      const accessExpiredBeforeIdle = Date.parse(currentSession.expiresAtUtc ?? "") <= now &&
        Date.parse(currentSession.sessionExpiresAtUtc ?? "") > now;
      if (!accessExpiredBeforeIdle) {
        try {
          return storeExtensionResult(await authClient.extendSession(), currentSession.refreshToken);
        } catch (extensionError) {
          // A legacy restored access token can predate the signed session-id claim.
          // The client check only selects a recovery path. The server authorizes it.
          const isLegacyRestoredSession =
            restoredAccessTokenRef.current === currentSession.accessToken &&
            accessTokenPredatesFoundationSessionClaim(currentSession.accessToken);
          if (!(extensionError instanceof ApiError) || extensionError.status !== 401 || !isLegacyRestoredSession) {
            throw extensionError;
          }
        }
      }

      // Ordinary refresh rotates the credentials without extending the idle deadline.
      // Only the verified extension can move that deadline.
      const refreshed = await authClient.refresh({ refreshToken: currentSession.refreshToken });
      if (!refreshed?.accessToken || !refreshed.refreshToken || !refreshed.sessionExpiresAtUtc) {
        throw new Error("The session refresh response did not include access metadata. Sign in again to continue.");
      }
      assertCurrentSource();
      storeRenewedSession(refreshed);
      if (sourceGeneration !== sessionGenerationRef.current) throw new Error("The renewed session must be verified before extension.");
      if (!sessionRef.current) throw new Error("The current session cannot be extended.");
      expectedAccessToken = sessionRef.current.accessToken;
      expectedRefreshToken = refreshed.refreshToken;
      setSessionExpiresAtUtc(sessionRef.current.sessionExpiresAtUtc ?? null);

      return storeExtensionResult(await authClient.extendSession(), refreshed.refreshToken);
    });
  }, [authClient, storeRenewedSession, synchronizeAuthSession]);

  useEffect(() => {
    if (!extendsRestoredSessionRef.current || restoredSessionExtensionStartedRef.current || status !== "authenticated") {
      return;
    }

    restoredSessionExtensionStartedRef.current = true;
    void extendSession().catch(() => {
      // A restore remains bounded by its last server deadline when the extension
      // endpoint is unavailable or the restored access token is no longer current.
    });
  }, [extendSession, status]);

  const logout = useCallback(async () => {
    const refreshToken = sessionRef.current?.refreshToken;
    clearSession();

    if (refreshToken) {
      try {
        await authClient.logout({ refreshToken });
      } catch {
        // Local state is already cleared. A failed remote revoke should not trap the user.
      }
    }
  }, [authClient, clearSession]);

  const startImpersonation = useCallback(async (targetUserId: string, targetLabel: string, password: string, authenticatorCode: string) => {
    if (!user || impersonationContext) throw new Error("Impersonation cannot be started from the current session.");
    const transition = await authClient.createImpersonationStartTransition({ targetUserId, password, authenticatorCode });
    const redeemed = await authClient.redeemImpersonationStartTransition(transition.transitionToken);
    if (!redeemed?.token?.accessToken || !redeemed.context) throw new Error("The impersonation response was incomplete.");
    const context: FoundationImpersonationUiContextDto = {
      ...redeemed.context,
      originalActorLabel: user.displayName || user.userName || user.email || "Operator account",
      effectiveSubjectLabel: targetLabel
    };
    verifiedRef.current = null;
    sessionRef.current = writeStoredAuthSession(storageKeyRef.current, redeemed.token, context);
    sessionGenerationRef.current += 1;
    setImpersonationContext(context);
    setSessionExpiresAtUtc(sessionRef.current.sessionExpiresAtUtc ?? null);
    setSessionIdentity(createOpaqueSessionIdentity(sessionIdentitySequenceRef));
    await loadCurrentUser();
  }, [authClient, impersonationContext, loadCurrentUser, user]);

  const returnFromImpersonation = useCallback(async () => {
    if (!impersonationContext) throw new Error("The current session is not impersonating.");
    const transition = await authClient.createImpersonationReturnTransition();
    const redeemed = await authClient.redeemImpersonationReturnTransition(transition.transitionToken);
    if (!redeemed?.token?.accessToken) throw new Error("The return response was incomplete.");
    verifiedRef.current = null;
    sessionRef.current = writeStoredAuthSession(storageKeyRef.current, redeemed.token, null);
    sessionGenerationRef.current += 1;
    setImpersonationContext(null);
    setSessionExpiresAtUtc(sessionRef.current.sessionExpiresAtUtc ?? null);
    setSessionIdentity(createOpaqueSessionIdentity(sessionIdentitySequenceRef));
    await loadCurrentUser();
  }, [authClient, impersonationContext, loadCurrentUser]);

  const value = useMemo<AuthContextValue>(
    () => ({
      status,
      user,
      error,
      sessionIdentity: status === "authenticated" ? sessionIdentity : null,
      sessionExpiresAtUtc,
      impersonationContext,
      startImpersonation,
      returnFromImpersonation,
      login,
      completeTwoFactorLogin,
      confirmTwoFactorEnrollment,
      extendSession,
      logout,
      retrySessionRestore: loadCurrentUser,
      apiClient,
      authClient,
      forcedPasswordChange,
      clearForcedPasswordChange: () => setForcedPasswordChange(null)
    }),
    [apiClient, authClient, completeTwoFactorLogin, confirmTwoFactorEnrollment, error, extendSession, forcedPasswordChange, impersonationContext, loadCurrentUser, login, logout, returnFromImpersonation, sessionExpiresAtUtc, sessionIdentity, startImpersonation, status, user]
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

function createOpaqueSessionIdentity(sequenceRef: { current: number }) {
  const randomId = globalThis.crypto?.randomUUID?.();
  if (randomId) {
    return `auth-session-${randomId}`;
  }

  sequenceRef.current += 1;
  return `auth-session-${sequenceRef.current}`;
}

function accessTokenPredatesFoundationSessionClaim(accessToken: string) {
  const encodedPayload = accessToken.split(".")[1];
  if (!encodedPayload || typeof atob !== "function") {
    return false;
  }

  try {
    const normalizedPayload = encodedPayload.replace(/-/g, "+").replace(/_/g, "/");
    const padding = "=".repeat((4 - (normalizedPayload.length % 4)) % 4);
    const payload = JSON.parse(atob(`${normalizedPayload}${padding}`)) as unknown;
    return typeof payload === "object" &&
      payload !== null &&
      !Object.hasOwn(payload, "foundation_session_id");
  } catch {
    // Never infer legacy compatibility from malformed, opaque, or non-JWT input.
    return false;
  }
}

function isServerImpersonationContext(value: unknown): value is Omit<FoundationImpersonationUiContextDto, "originalActorLabel" | "effectiveSubjectLabel"> {
  if (!value || typeof value !== "object") return false;
  const context = value as Record<string, unknown>;
  return typeof context.originalActorUserId === "string" &&
    typeof context.effectiveSubjectUserId === "string" &&
    typeof context.impersonationSessionId === "string" &&
    typeof context.startedAtUtc === "string" &&
    typeof context.absoluteExpiresAtUtc === "string" &&
    context.startReason === "OperatorSupport";
}
