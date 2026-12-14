import { InjectionToken } from '@angular/core';

/**
 * What a customer's file said about an item the company does not have yet, to start the window an item is added in with. A feature never imports another feature,
 * so a screen that needs an item made (the import of an RFQ) asks for the window through `ITEM_CREATOR` and says what it knows; the window is the Procurement
 * feature's own, and the application's root is what joins them (docs/adr/0053).
 *
 * Nothing here is a supplier: an item names its suppliers by ID, and choosing them is for the person who makes the item.
 */
export interface NewItemRequest {
  /** What the window is called: "Add item 2 of 5". */
  readonly title: string;
  /** Where the item comes from, under the title: "For line 3 of the customer's RFQ 6000158172." */
  readonly description: string;
  readonly name: string;
  readonly specification: string | null;
  readonly unitId: number | null;
  /** The company's manufacturer that goes by the name the file gives; null when none does. */
  readonly manufacturerId: number | null;
  /** The manufacturer as the file wrote it, so that the window can say so when no manufacturer of the company was found for it. */
  readonly manufacturerName: string | null;
  readonly manufacturerPartNumber: string | null;
  /** The number the customer calls the item by, for the customer the RFQ is from. */
  readonly customerNumber: {
    readonly customerId: number;
    readonly customerCode: string;
    readonly customerName: string;
    readonly materialNumber: string;
  } | null;
}

/** The item the person made. */
export interface MadeItem {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

/** Opens the window an item is added in, started with what is known of it. Resolves to the item that was made, or to nothing when the person closed the window without saving. */
export interface ItemCreator {
  create(request: NewItemRequest): Promise<MadeItem | undefined>;
}

/** The window an item is added in, for a screen of another feature. Provided by the application's root, which may import features; absent where nothing provides it. */
export const ITEM_CREATOR = new InjectionToken<ItemCreator>('ITEM_CREATOR');
