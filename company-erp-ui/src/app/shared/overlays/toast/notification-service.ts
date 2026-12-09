import { Service, signal } from '@angular/core';

export type ToastTone = 'info' | 'success' | 'warning' | 'danger';

/** What a toast is asked to say. */
export interface ToastOptions {
  /** Default `info`. Colour is never the only signal: every tone has its own icon. */
  readonly tone?: ToastTone;
  readonly title?: string;
  readonly message: string;
  /**
   * Milliseconds before the toast goes by itself; `null` keeps it until someone dismisses it. Default: 5000, and 8000 for a warning or
   * an error, which people need longer to read. The host (`erp-toast-host`) keeps the time, and stops the clock while the pointer or
   * the keyboard focus is on the toast.
   */
  readonly duration?: number | null;
  /** One optional action ("Undo", "View"). Running it dismisses the toast. */
  readonly action?: { readonly label: string; readonly run: () => void };
}

/** A toast as it is held: the options with their defaults filled in, and an id. */
export interface Toast {
  readonly id: number;
  readonly tone: ToastTone;
  readonly title: string | undefined;
  readonly message: string;
  readonly duration: number | null;
  readonly action: ToastOptions['action'];
}

/** The most toasts on screen at once; a newer one pushes the oldest out. */
export const MAX_TOASTS = 4;

const DEFAULT_DURATION_MS = 5_000;
const LONG_DURATION_MS = 8_000;

let nextId = 1;

/**
 * Where toasts come from. Anything that wants to say "saved", "copied" or "that did not work" for a moment injects this and calls
 * `success`, `error`, `warning`, `info` or `show`. A toast that must stay (a page-level problem) is an `erp-alert`, not a toast.
 *
 * The service only holds the list; `erp-toast-host`, placed once in the application's root template, draws it, keeps the timers and
 * announces each toast to screen readers. Without a host nothing is drawn, which is what unit tests of other components want.
 */
@Service()
export class NotificationService {
  private readonly items = signal<readonly Toast[]>([]);

  /** The toasts on screen, oldest first. */
  readonly toasts = this.items.asReadonly();

  /** Shows a toast and returns its id, for `dismiss`. */
  show(options: ToastOptions): number {
    const tone = options.tone ?? 'info';
    const toast: Toast = {
      id: nextId++,
      tone,
      title: options.title,
      message: options.message,
      duration: options.duration === undefined ? (tone === 'warning' || tone === 'danger' ? LONG_DURATION_MS : DEFAULT_DURATION_MS) : options.duration,
      action: options.action,
    };

    this.items.update((current) => [...current, toast].slice(-MAX_TOASTS));
    return toast.id;
  }

  success(message: string, options: Omit<ToastOptions, 'message' | 'tone'> = {}): number {
    return this.show({ ...options, message, tone: 'success' });
  }

  info(message: string, options: Omit<ToastOptions, 'message' | 'tone'> = {}): number {
    return this.show({ ...options, message, tone: 'info' });
  }

  warning(message: string, options: Omit<ToastOptions, 'message' | 'tone'> = {}): number {
    return this.show({ ...options, message, tone: 'warning' });
  }

  error(message: string, options: Omit<ToastOptions, 'message' | 'tone'> = {}): number {
    return this.show({ ...options, message, tone: 'danger' });
  }

  dismiss(id: number): void {
    this.items.update((current) => current.filter((toast) => toast.id !== id));
  }

  dismissAll(): void {
    this.items.set([]);
  }
}
