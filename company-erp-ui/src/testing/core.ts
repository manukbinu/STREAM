import type { AuthChannel, AuthMessage } from '../app/core/auth/auth-channel';
import type { SessionResponse, SignedInUser } from '../app/core/auth/auth-models';

export const TEST_USER: SignedInUser = {
  id: 1108,
  username: 'ada',
  displayName: 'Ada Lovelace',
  email: 'ada@example.test',
  mustChangePassword: false,
};

/** What `POST /api/v1/auth/login` and `/refresh` answer with. */
export function sessionResponse(overrides: { token?: string; expiresInSeconds?: number; user?: Partial<SignedInUser> } = {}): SessionResponse {
  const expiresInSeconds = overrides.expiresInSeconds ?? 600;
  return {
    accessToken: overrides.token ?? 'access-token-1',
    tokenType: 'Bearer',
    expiresAt: new Date(Date.now() + expiresInSeconds * 1000).toISOString(),
    expiresInSeconds,
    user: { ...TEST_USER, ...overrides.user },
  };
}

/** A problem document as the API sends it. */
export function problem(status: number, code: string, detail: string, extra: Record<string, unknown> = {}): Record<string, unknown> {
  return { type: 'about:blank', title: 'Problem', status, detail, code, ...extra };
}

/** A channel that hears nothing and says nothing: a tab on its own. */
export const silentChannel = (): AuthChannel => ({ post: () => undefined, subscribe: () => () => undefined });

/**
 * Two tabs of one browser: what one posts the other hears, and never itself (as a BroadcastChannel does).
 * `post` records everything the tab sent, for assertions.
 */
export function linkedChannels(): { readonly first: AuthChannel & { readonly sent: AuthMessage[] }; readonly second: AuthChannel & { readonly sent: AuthMessage[] } } {
  const listeners: [Set<(message: AuthMessage) => void>, Set<(message: AuthMessage) => void>] = [new Set(), new Set()];

  const side = (own: 0 | 1) => {
    const sent: AuthMessage[] = [];
    return {
      sent,
      post: (message: AuthMessage) => {
        sent.push(message);
        listeners[own === 0 ? 1 : 0].forEach((listener) => listener(message));
      },
      subscribe: (listener: (message: AuthMessage) => void) => {
        listeners[own].add(listener);
        return () => listeners[own].delete(listener);
      },
    };
  };

  return { first: side(0), second: side(1) };
}
