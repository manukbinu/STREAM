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

describe('RecordLink', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideRouter([{ path: 'companies', component: Host }])] }));

  it('is a link to the same list with the record in the address, and keeps the other parameters', async () => {
    const harness = await RouterTestingHarness.create('/companies?page=2&q=north');
    const links = [...(harness.routeNativeElement as HTMLElement).querySelectorAll('a')];

    expect(links.map((link) => link.textContent?.trim())).toEqual(['Northwind', 'Edit it']);
    expect(links[0].getAttribute('href')).toBe('/companies?page=2&q=north&view=5');
    expect(links[1].getAttribute('href')).toBe('/companies?page=2&q=north&edit=6');
  });
});
