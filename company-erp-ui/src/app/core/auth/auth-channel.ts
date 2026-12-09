import { InjectionToken } from '@angular/core';

/** What the tabs of one browser tell each other about the session. */
export type AuthMessage = { readonly type: 'signed-in'; readonly userId: number } | { readonly type: 'signed-out' };

/** A way to talk to the other tabs of this browser. The default is a BroadcastChannel; tests link two applications with a fake. */
export interface AuthChannel {
  post(message: AuthMessage): void;
  /** Listens to the OTHER tabs (a tab never hears itself). Returns the function that stops listening. */
  subscribe(listener: (message: AuthMessage) => void): () => void;
}

const CHANNEL_NAME = 'erp.auth';

const isMessage = (value: unknown): value is AuthMessage => {
  if (typeof value !== 'object' || value === null) {
    return false;
  }
  const { type, userId } = value as { type?: unknown; userId?: unknown };
  return type === 'signed-out' || (type === 'signed-in' && typeof userId === 'number');
};

/** The browser's own channel between tabs; where there is none (an old browser, a test without one) the tab simply works alone. */
function browserChannel(): AuthChannel {
  if (typeof BroadcastChannel === 'undefined') {
    return { post: () => undefined, subscribe: () => () => undefined };
  }

  // One channel for sending and one for each listener: a BroadcastChannel never delivers a message to the object that posted it, but a
  // second object on the same name, in the same tab, would hear it. Keeping them apart means a tab never reacts to itself.
  const sender = new BroadcastChannel(CHANNEL_NAME);
  return {
    post: (message) => sender.postMessage(message),
    subscribe: (listener) => {
      const receiver = new BroadcastChannel(CHANNEL_NAME);
      receiver.onmessage = (event: MessageEvent<unknown>) => {
        if (isMessage(event.data)) {
          listener(event.data);
        }
      };
      return () => receiver.close();
    },
  };
}

export const AUTH_CHANNEL = new InjectionToken<AuthChannel>('AUTH_CHANNEL', { factory: browserChannel });
