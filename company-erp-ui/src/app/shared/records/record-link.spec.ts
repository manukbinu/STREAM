import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { Component } from '@angular/core';
import { RecordLink } from './record-link';

@Component({
  imports: [RecordLink],
  template: `<erp-record-link [view]="5">Northwind</erp-record-link> <erp-record-link [edit]="6">Edit it</erp-record-link>`,
})
class Host {}

@Component({
  imports: [RecordLink],
  template: `<erp-record-link list="/operations/rfqs" [view]="7">RFQ-26-00007</erp-record-link>`,
})
class Elsewhere {}

describe('RecordLink', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'companies', component: Host },
          { path: 'dashboard', component: Elsewhere },
        ]),
      ],
    }),
  );

  it('is a link to the same list with the record in the address, and keeps the other parameters', async () => {
    const harness = await RouterTestingHarness.create('/companies?page=2&q=north');
    const links = [...(harness.routeNativeElement as HTMLElement).querySelectorAll('a')];

    expect(links.map((link) => link.textContent?.trim())).toEqual(['Northwind', 'Edit it']);
    expect(links[0].getAttribute('href')).toBe('/companies?page=2&q=north&view=5');
    expect(links[1].getAttribute('href')).toBe('/companies?page=2&q=north&edit=6');
  });

  it('opens the record over the list it is told when it is drawn on another page, and carries nothing of that page', async () => {
    const harness = await RouterTestingHarness.create('/dashboard?tab=2');
    const link = (harness.routeNativeElement as HTMLElement).querySelector('a') as HTMLAnchorElement;

    expect(link.textContent?.trim()).toBe('RFQ-26-00007');
    expect(link.getAttribute('href')).toBe('/operations/rfqs?view=7');
  });
});
