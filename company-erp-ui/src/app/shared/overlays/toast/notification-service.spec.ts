import { TestBed } from '@angular/core/testing';
import { MAX_TOASTS, NotificationService } from './notification-service';

describe('NotificationService', () => {
  const create = () => TestBed.inject(NotificationService);

  it('starts empty', () => {
    expect(create().toasts()).toEqual([]);
  });

  it('shows a toast with its defaults filled in', () => {
    const service = create();

    service.show({ message: 'Saved' });

    expect(service.toasts()).toEqual([expect.objectContaining({ tone: 'info', message: 'Saved', duration: 5000, title: undefined })]);
  });

  it.each([
    ['success', 'success', 5000],
    ['info', 'info', 5000],
    ['warning', 'warning', 8000],
    ['error', 'danger', 8000],
  ] as const)('%s() makes a %s toast that stays %i ms', (method, tone, duration) => {
    const service = create();

    service[method]('Something');

    expect(service.toasts()[0]).toEqual(expect.objectContaining({ tone, duration, message: 'Something' }));
  });

  it('keeps a toast until it is dismissed when the duration is null', () => {
    const service = create();

    service.show({ message: 'Stay', duration: null });

    expect(service.toasts()[0].duration).toBeNull();
  });

  it('gives every toast its own id and dismisses just the one asked for', () => {
    const service = create();
    const first = service.info('one');
    const second = service.info('two');

    service.dismiss(first);

    expect(first).not.toBe(second);
    expect(service.toasts().map((toast) => toast.message)).toEqual(['two']);
  });

  it('never shows more than the limit: a newer toast pushes the oldest out', () => {
    const service = create();

    for (let index = 0; index < MAX_TOASTS + 2; index++) {
      service.info(`toast ${index}`);
    }

    expect(service.toasts().map((toast) => toast.message)).toEqual(['toast 2', 'toast 3', 'toast 4', 'toast 5']);
  });

  it('dismisses everything', () => {
    const service = create();
    service.info('a');
    service.info('b');

    service.dismissAll();

    expect(service.toasts()).toEqual([]);
  });
});
