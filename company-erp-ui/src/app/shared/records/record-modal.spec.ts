import { Injector, runInInjectionContext, type Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AsyncSubject, Subject, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { ModalRef } from '../modal/modal-ref';
import { ModalService } from '../modal/modal-service';
import type { ModalConfig } from '../modal/modal-types';
import { NotificationService } from '../overlays/toast/notification-service';
import { DEFAULT_UI_TEXT } from '../ui-text';
import { RecordModals, defineRecordModal, injectRecordModal, type RecordModalData } from './record-modal';

interface Company {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

class CompanyForm {}

/** What a modal service hands back: a reference whose `closed` the test can finish. */
function fakeRef() {
  const closed = new AsyncSubject<unknown>();
  const saved = new Subject<unknown>();
  return {
    closed: closed.asObservable(),
    saved,
    requestClose: vi.fn(() => Promise.resolve(true)),
    close: vi.fn((result?: unknown) => {
      closed.next(result);
      closed.complete();
    }),
    finish: (result?: unknown) => {
      closed.next(result);
      closed.complete();
    },
  };
}

describe('RecordModals', () => {
  const opened: { readonly component: Type<unknown>; readonly config: ModalConfig<RecordModalData<Company>>; readonly ref: ReturnType<typeof fakeRef> }[] = [];
  const toasts = { error: vi.fn() };
  const load = vi.fn<(id: number) => unknown>();
  const definition = defineRecordModal<Company, Company>({
    component: CompanyForm,
    load: (id) => load(id) as never,
    header: (mode, company) => ({ title: mode === 'create' ? 'Add company' : (company?.name ?? ''), recordLabel: company?.code }),
    saveAndNew: true,
  });

  beforeEach(() => {
    opened.length = 0;
    toasts.error.mockClear();
    load.mockReset();
    TestBed.configureTestingModule({
      providers: [
        {
          provide: ModalService,
          useValue: {
            open: (component: Type<unknown>, config: ModalConfig<RecordModalData<Company>>) => {
              const ref = fakeRef();
              opened.push({ component, config, ref });
              return ref;
            },
          },
        },
        { provide: NotificationService, useValue: toasts },
      ],
    });
  });

  const modals = () => TestBed.inject(RecordModals);
  const nextOpened = async () => {
    await vi.waitFor(() => expect(opened.length).toBeGreaterThan(0));
    return opened.at(-1)!;
  };

  it('opens an empty form for a new record, with nothing to load', async () => {
    const handle = modals().open(definition, { mode: 'create' });
    const { component, config, ref } = await nextOpened();

    expect(component).toBe(CompanyForm);
    expect(config).toMatchObject({ title: 'Add company', mode: 'create', size: 'auto', saveAndNew: true, data: { id: null, record: null } });
    expect(load).not.toHaveBeenCalled();

    ref.finish({ id: 1, code: 'NWT', name: 'Northwind' });
    expect(await handle.result).toEqual({ id: 1, code: 'NWT', name: 'Northwind' });
  });

  it('passes on what Save and New saved while the modal stays open', async () => {
    const onSavedAndNew = vi.fn();
    modals().open(definition, { mode: 'create' }, { onSavedAndNew });
    const { ref } = await nextOpened();

    ref.saved.next({ id: 1, code: 'NWT', name: 'Northwind' });

    expect(onSavedAndNew).toHaveBeenCalledExactlyOnceWith({ id: 1, code: 'NWT', name: 'Northwind' });
    expect(ref.close).not.toHaveBeenCalled();
  });

  it('loads the record first, so the form has it at its first render, and builds the header from it', async () => {
    load.mockReturnValue(of({ id: 5, code: 'NWT', name: 'Northwind Traders' }));

    const handle = modals().open(definition, { mode: 'view', id: 5 });
    const { config, ref } = await nextOpened();

    expect(load).toHaveBeenCalledWith(5);
    expect(config).toMatchObject({
      title: 'Northwind Traders',
      recordLabel: 'NWT',
      mode: 'view',
      saveAndNew: false,
      data: { id: 5, record: { id: 5, code: 'NWT', name: 'Northwind Traders' } },
    });

    ref.finish();
    expect(await handle.result).toBeUndefined();
  });

  it('loads inside an injection context, so the loader can inject the feature\'s API service', async () => {
    const seen: Injector[] = [];
    const contextual = defineRecordModal<Company, Company>({
      ...definition,
      load: () => {
        seen.push(TestBed.inject(Injector));
        return of({ id: 5, code: 'A', name: 'A' });
      },
    });

    modals().open(contextual, { mode: 'edit', id: 5 }, { injector: TestBed.inject(Injector) });
    await nextOpened();

    expect(seen).toHaveLength(1);
  });

  it('passes the screen\'s injector on, so the form sees what the screen provides', async () => {
    load.mockReturnValue(of({ id: 5, code: 'A', name: 'A' }));
    const injector = TestBed.inject(Injector);

    modals().open(definition, { mode: 'edit', id: 5 }, { injector });
    const { config } = await nextOpened();

    expect(config.injector).toBe(injector);
  });

  it('says so, and opens nothing, when the record no longer exists', async () => {
    load.mockReturnValue(throwError(() => ({ status: 404, message: 'There is no such company.' })));

    const handle = modals().open(definition, { mode: 'view', id: 99 });

    expect(await handle.result).toBeUndefined();
    expect(opened).toHaveLength(0);
    expect(toasts.error).toHaveBeenCalledExactlyOnceWith(DEFAULT_UI_TEXT.recordNotFound);
  });

  it('gives the server\'s own words when another failure has some, and ours when it has none', async () => {
    load.mockReturnValueOnce(throwError(() => ({ status: 403, message: 'You do not have permission to do this.' })));
    await modals().open(definition, { mode: 'view', id: 1 }).result;
    load.mockReturnValueOnce(throwError(() => new Error('')));
    await modals().open(definition, { mode: 'view', id: 2 }).result;

    expect(toasts.error).toHaveBeenNthCalledWith(1, 'You do not have permission to do this.');
    expect(toasts.error).toHaveBeenNthCalledWith(2, DEFAULT_UI_TEXT.recordLoadFailed);
  });

  describe('from a view to an edit', () => {
    /** What a form does when the person presses Edit in a view: closes its own modal asking for the edit. */
    function requestEditFrom(data: RecordModalData<Company>): unknown {
      let closedWith: unknown;
      const modalRef = {
        mode: 'view',
        data,
        close: (result: unknown) => {
          closedWith = result;
        },
      };
      const injector = Injector.create({ providers: [{ provide: ModalRef, useValue: modalRef }], parent: TestBed.inject(Injector) });
      runInInjectionContext(injector, () => injectRecordModal<Company, Company>().requestEdit());
      return closedWith;
    }

    it('closes the view and opens the same record for editing, loading it again, and says the mode changed', async () => {
      load.mockImplementation(() => of({ id: 5, code: 'NWT', name: 'Northwind Traders' }));
      const modeChanged = vi.fn();

      const handle = modals().open(definition, { mode: 'view', id: 5 }, { onModeChange: modeChanged });
      const view = await nextOpened();
      view.ref.finish(requestEditFrom(view.config.data!));

      await vi.waitFor(() => expect(opened).toHaveLength(2));
      expect(opened[1].config).toMatchObject({ mode: 'edit', data: { id: 5 } });
      expect(load).toHaveBeenCalledTimes(2);
      expect(modeChanged).toHaveBeenCalledExactlyOnceWith('edit', 5);

      opened[1].ref.finish({ id: 5, code: 'NWT', name: 'Renamed' });
      expect(await handle.result).toEqual({ id: 5, code: 'NWT', name: 'Renamed' });
    });

    it('reports an edit that was dismissed as nothing, not as an edit request', async () => {
      load.mockImplementation(() => of({ id: 5, code: 'A', name: 'A' }));
      const handle = modals().open(definition, { mode: 'view', id: 5 });
      const view = await nextOpened();
      view.ref.finish(requestEditFrom(view.config.data!));
      await vi.waitFor(() => expect(opened).toHaveLength(2));

      opened[1].ref.finish();

      expect(await handle.result).toBeUndefined();
    });
  });

  describe('the handle', () => {
    it('closes the way the close button does, asking about unsaved work', async () => {
      const handle = modals().open(definition, { mode: 'create' });
      const { ref } = await nextOpened();
      ref.requestClose.mockResolvedValueOnce(false);

      expect(await handle.requestClose()).toBe(false);
      expect(ref.requestClose).toHaveBeenCalledTimes(1);
    });

    it('has nothing to ask about once it is closed', async () => {
      const handle = modals().open(definition, { mode: 'create' });
      const { ref } = await nextOpened();
      ref.finish();
      await handle.result;

      expect(await handle.requestClose()).toBe(true);
    });

    it('closes at once, without asking, when the screen goes away', async () => {
      const handle = modals().open(definition, { mode: 'create' });
      const { ref } = await nextOpened();

      handle.close();

      expect(ref.close).toHaveBeenCalledTimes(1);
      expect(await handle.result).toBeUndefined();
    });

    it('does not open a record whose screen has gone while it was still loading', async () => {
      let answer!: (value: Company) => void;
      load.mockReturnValue(new (await import('rxjs')).Observable<Company>((subscriber) => { answer = (value) => { subscriber.next(value); subscriber.complete(); }; }));

      const handle = modals().open(definition, { mode: 'view', id: 5 });
      handle.close();
      answer({ id: 5, code: 'A', name: 'A' });

      expect(await handle.result).toBeUndefined();
      expect(opened).toHaveLength(0);
    });
  });

  describe('injectRecordModal', () => {
    it('gives the form its mode, the id and the record', () => {
      const record = { id: 5, code: 'A', name: 'A' };
      const modalRef = { mode: 'edit', data: { id: 5, record }, close: vi.fn() };
      const injector = Injector.create({ providers: [{ provide: ModalRef, useValue: modalRef }], parent: TestBed.inject(Injector) });

      const context = runInInjectionContext(injector, () => injectRecordModal<Company, Company>());

      expect(context.mode).toBe('edit');
      expect(context.id).toBe(5);
      expect(context.record).toBe(record);
      expect(context.modal).toBe(modalRef);
    });

    it('is empty in create', () => {
      const modalRef = { mode: 'create', data: { id: null, record: null }, close: vi.fn() };
      const injector = Injector.create({ providers: [{ provide: ModalRef, useValue: modalRef }], parent: TestBed.inject(Injector) });

      const context = runInInjectionContext(injector, () => injectRecordModal<Company, Company>());

      expect(context.id).toBeNull();
      expect(context.record).toBeNull();
    });
  });
});
