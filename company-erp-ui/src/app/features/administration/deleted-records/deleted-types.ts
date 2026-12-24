import { formatDate, formatInstant, humanize, toInstant } from '@erp/ui';
import type { BranchDetail } from '../branches/branch-models';
import type { CompanyDetail } from '../companies/company-models';
import type { Country } from '../countries/country-models';
import type { FinancialPeriodDetail } from '../financial/financial-periods/financial-period-models';
import type { FinancialYearDetail } from '../financial/financial-years/financial-year-models';
import { ADMINISTRATION_PERMISSIONS as permissions } from '../permissions';
import type { RoleDetail } from '../roles/role-models';
import type { UserDetail } from '../users/user-models';

/** What every record has, as far as this screen is concerned. The rest depends on its kind. */
export interface DeletedRow {
  readonly id: number;
  readonly isDeleted: boolean;
}

/** One line of a record's details. A value that is empty is shown as "Not set". */
export type DetailField = readonly [label: string, value: string | number | null | undefined];

export interface DetailContext {
  readonly countryName: (code: string | null) => string;
}

/** What the activity log says about a record: what it calls it, and which of its entries is a deletion. */
export interface DeletedLog {
  readonly entity: string;
  readonly isDeletion: (entry: { readonly activityType: string; readonly actionDescription: string }) => boolean;
}

/** One kind of record that can be deleted and brought back. */
export interface DeletedType {
  /** The name in the address (`?type=`), which is also the resource of the API. */
  readonly key: string;
  /** "Companies": the choice in the list. */
  readonly plural: string;
  /** "company": one of them, in a sentence. */
  readonly noun: string;
  /** What the activity log calls it. */
  readonly entity: string;
  /** Where its API is under `/api/v1`, when it is not one of Administration's records: such an API keeps its deleted ones under `deleted`. */
  readonly path?: string;
  /** The module its API is under when that is not Administration, for an API that answers the way Administration's do. */
  readonly module?: 'operations' | 'procurement';
  /** What seeing and restoring take. None means anybody on this screen, and the server lists to each person only what is theirs to restore. */
  readonly permissions: { readonly view?: string; readonly restore?: string };
  /** It belongs to a company: there is nothing to list until one is chosen. */
  readonly needsCompany: boolean;
  /** Restoring one changes what the header offers to work in. */
  readonly changesContext: boolean;
  /** The two columns of the list, for a record that has no code beside its name. */
  readonly columns?: { readonly first: string; readonly second: string; readonly secondOf: (row: DeletedRow) => string };
  /** For a record whose entries in the log depend on the record itself. */
  readonly logOf?: (row: DeletedRow) => DeletedLog;
  readonly codeOf: (row: DeletedRow) => string;
  readonly nameOf: (row: DeletedRow) => string;
  readonly fieldsOf: (record: DeletedRow, context: DetailContext) => readonly DetailField[];
}

interface TypeDefinition<T extends DeletedRow> extends Omit<DeletedType, 'codeOf' | 'nameOf' | 'fieldsOf' | 'columns' | 'logOf'> {
  readonly columns?: { readonly first: string; readonly second: string; readonly secondOf: (row: T) => string };
  readonly logOf?: (row: T) => DeletedLog;
  readonly codeOf: (row: T) => string;
  readonly nameOf: (row: T) => string;
  readonly fieldsOf: (record: T, context: DetailContext) => readonly DetailField[];
}

/** Each definition is written against its own record; the screen only ever hands a definition the records it loaded with it. */
const define = <T extends DeletedRow>(definition: TypeDefinition<T>): DeletedType => definition as unknown as DeletedType;

const yesNo = (value: boolean): string => (value ? 'Yes' : 'No');

const instant = (value: string | null): string | null => {
  const moment = value === null ? null : toInstant(value);
  return moment === null ? value : formatInstant(moment, { style: 'long' });
};

const history = (record: { readonly createdAt: string; readonly modifiedAt: string | null }): readonly DetailField[] => [
  ['Created', instant(record.createdAt)],
  ['Last changed', instant(record.modifiedAt)],
];

/** A deleted theme (`GET /api/v1/settings/themes/deleted/{id}`). A list row has its name and whose it is. */
interface DeletedTheme extends DeletedRow {
  readonly name: string;
  readonly scope: 'personal' | 'organization';
  readonly values: Readonly<Record<string, string>>;
  readonly createdAt: string;
  readonly modifiedAt: string | null;
}

/** What a theme can hold, in the words a person knows it by. */
const THEME_SETTINGS: Readonly<Record<string, string>> = {
  'appearance.mode': 'Mode',
  'appearance.primary': 'Primary colour',
  'appearance.secondary': 'Secondary colour',
  'appearance.accent': 'Accent colour',
  'appearance.background': 'Background colour',
  'appearance.text': 'Text colour',
  'appearance.depth': 'Depth',
  'appearance.effects': 'Effects',
};

const themeSettings = (values: Readonly<Record<string, string>>): readonly DetailField[] =>
  Object.entries(values).map(([key, value]) => [THEME_SETTINGS[key] ?? key, value.startsWith('#') ? value : humanize(value)]);

// The records of Operations. This screen may not import their feature, so it states the little of each that it shows.

const operationsRecords = (page: string) => ({ view: `operations.basic.${page}.view`, restore: `operations.basic.${page}.restore` });
// The pages of Operations' Activity menu (the RFQs) have their own part of the catalog, beside the Basic one.
const activityRecords = (page: string) => ({ view: `operations.activity.${page}.view`, restore: `operations.activity.${page}.restore` });

interface DeletedListEntry extends DeletedRow {
  readonly branchName: string;
  readonly isActive: boolean;
}

interface DeletedPaymentSchedule extends DeletedListEntry {
  readonly name: string;
  readonly shortName: string;
  readonly days: number;
}

interface DeletedTerms extends DeletedListEntry {
  readonly title: string;
  readonly body: string;
  readonly appliesTo: string;
}

interface DeletedDocumentType extends DeletedListEntry {
  readonly name: string;
}

const inBranch = { first: 'Name', second: 'Branch', secondOf: (row: DeletedListEntry) => row.branchName };

interface DeletedCustomer extends DeletedListEntry {
  readonly code: string;
  readonly name: string;
  readonly taxNumber: string | null;
  readonly countryCode: string | null;
  readonly phone: string | null;
  readonly mobile: string | null;
  readonly email?: string | null;
  readonly address?: string | null;
}

interface DeletedSupplier extends DeletedListEntry {
  readonly code: string;
  readonly name: string;
  readonly taxNumber: string | null;
  readonly countryCode: string | null;
  readonly mobile: string | null;
  readonly tradeLicenceNumber?: string | null;
  readonly phone?: string | null;
  readonly email?: string | null;
  readonly address?: string | null;
}

/** What an RFQ was when it was deleted: only a draft or a returned one can be. The words are the ones its own screen uses. */
const RFQ_STATUS_WORDS: Readonly<Record<string, string>> = {
  draft: 'Draft',
  submitted: 'Waiting for approval',
  returned: 'Returned',
  approved: 'Approved',
  sent: 'Sent to suppliers',
};

/** A deleted RFQ: a row of the list, or the whole of it (`GET .../rfqs/{id}?includeDeleted=true`), which also has its lines and files. A supplier is never named here. */
interface DeletedRfq extends DeletedRow {
  readonly number: string;
  readonly status: string;
  readonly customerCode: string;
  readonly customerName: string;
  readonly customerRfqNumber: string | null;
  readonly rfqDate: string | null;
  readonly title: string | null;
  readonly buyerName?: string | null;
  readonly buyerEmail?: string | null;
  readonly currency?: string | null;
  readonly incoterm?: string | null;
  readonly incotermPlace?: string | null;
  readonly shipTo?: string | null;
  readonly remarks?: string | null;
  readonly lineCount?: number;
  readonly lines?: readonly unknown[];
  readonly files?: readonly { readonly fileName: string }[];
  readonly createdByName: string;
  readonly branchName: string;
  readonly createdAt: string;
  readonly modifiedAt?: string | null;
}

const QUOTATION_STATUS_WORDS: Readonly<Record<string, string>> = {
  new: 'New',
  checked: 'Checked',
  revision_asked: 'Revision asked',
  supplier_to_choose: 'Supplier to choose',
};

/**
 * A deleted supplier quotation: a row of the list, or the whole of it (`GET .../supplier-quotations/{id}?includeDeleted=true`), which also has its versions, mails and files. Its supplier is
 * named by ID and name, as on its own screen (docs/adr/0068), and never by an address.
 */
interface DeletedQuotation extends DeletedRow {
  readonly number: string;
  readonly rfqNumber: string;
  readonly supplierCode: string | null;
  readonly supplierName: string | null;
  readonly status: string;
  /** The number of its latest version: 0 for the original. */
  readonly latestRevision: number;
  readonly receivedAt: string | null;
  readonly itemCount?: number;
  /** From the original on. */
  readonly versions?: readonly { readonly lines: readonly unknown[] }[];
  readonly mails?: readonly unknown[];
  readonly files?: readonly { readonly fileName: string }[];
  readonly createdAt: string;
  /** Null when it was made from a mail. */
  readonly createdByName: string | null;
  readonly branchName: string;
}

const quotationSupplier = (quotation: DeletedQuotation): string =>
  quotation.supplierCode === null ? 'To be chosen' : [quotation.supplierCode, quotation.supplierName].filter((part) => part !== null).join(' · ');

const COMPARISON_STATUS_WORDS: Readonly<Record<string, string>> = {
  draft: 'Draft',
  completed: 'Completed',
};

/** What is worked out of a comparison: a row of the list has it as its own, the whole of one (`GET .../price-comparisons/{id}?includeDeleted=true`) under `figures`. */
interface DeletedComparisonFigures {
  readonly itemCount: number;
  readonly offeredCount: number;
  /** Null while the currency was still to be chosen. */
  readonly selectedTotal: number | null;
  readonly currency: string | null;
  readonly decimals: number;
}

/** A deleted price comparison. The suppliers whose prices were compared are not named here. */
interface DeletedComparison extends DeletedRow, Partial<DeletedComparisonFigures> {
  readonly number: string;
  readonly revision: number;
  readonly rfqNumber: string;
  readonly rfqTitle: string | null;
  readonly customerCode: string;
  readonly customerName: string;
  readonly status: string;
  readonly figures?: DeletedComparisonFigures;
  readonly createdAt: string;
  readonly createdByName: string;
  readonly completedAt: string | null;
  readonly branchName: string;
}

const comparisonFigures = (comparison: DeletedComparison): Partial<DeletedComparisonFigures> => comparison.figures ?? comparison;

const comparisonTotal = (comparison: DeletedComparison): string | null => {
  const { selectedTotal, currency, decimals = 2 } = comparisonFigures(comparison);
  return selectedTotal == null || currency == null
    ? null
    : `${currency} ${new Intl.NumberFormat('en-US', { minimumFractionDigits: decimals, maximumFractionDigits: decimals }).format(selectedTotal)}`;
};

/** Only what can be changed is deleted: a cost sheet that is waiting for approval, or approved, stays. */
const COST_SHEET_STATUS_WORDS: Readonly<Record<string, string>> = {
  draft: 'Draft',
  submitted: 'Waiting for approval',
  returned: 'Returned',
  approved: 'Approved',
};

/** What is worked out of a cost sheet: a row of the list has it as its own, the whole of one (`GET .../cost-sheets/{id}?includeDeleted=true`) under `figures`. */
interface DeletedCostFigures {
  readonly itemCount: number;
  readonly offeredCount: number;
}

/** A deleted cost sheet. What the items cost and the profit on them are not told here: who may see those opens it from its own list. */
interface DeletedCostSheet extends DeletedRow, Partial<DeletedCostFigures> {
  readonly number: string;
  readonly revision: number;
  readonly rfqNumber: string;
  readonly rfqTitle: string | null;
  readonly customerCode: string;
  readonly customerName: string;
  readonly status: string;
  readonly figures?: DeletedCostFigures;
  readonly createdAt: string;
  readonly createdByName: string;
  readonly branchName: string;
}

/** A deleted proposal: always one that never went to the customer. What is asked in it is not told here. */
interface DeletedProposal extends DeletedRow {
  readonly number: string;
  /** In a row of the list; the whole of one says `latestRevision`. */
  readonly revision?: number;
  readonly latestRevision?: number;
  readonly rfqNumber: string;
  readonly rfqTitle: string | null;
  readonly customerCode: string;
  readonly customerName: string;
  readonly customerRfqNumber: string | null;
  readonly createdAt: string;
  readonly createdByName: string;
  readonly branchName: string;
}

const OPERATIONS_TYPES: readonly DeletedType[] = [
  define<DeletedCustomer>({
    key: 'customers',
    module: 'operations',
    plural: 'Customers',
    noun: 'customer',
    entity: 'Customer',
    permissions: operationsRecords('customers.customer'),
    needsCompany: true,
    changesContext: false,
    codeOf: (customer) => customer.code,
    nameOf: (customer) => customer.name,
    fieldsOf: (customer, { countryName }) => [
      ['Customer ID', customer.code],
      ['Name', customer.name],
      ['TRN number', customer.taxNumber],
      ['Country', countryName(customer.countryCode)],
      ['Telephone', customer.phone],
      ['Mobile', customer.mobile],
      ['Email', customer.email],
      ['Address', customer.address],
      ['Branch', customer.branchName],
      ['Was active', yesNo(customer.isActive)],
    ],
  }),
  define<DeletedSupplier>({
    key: 'suppliers',
    module: 'operations',
    plural: 'Suppliers',
    noun: 'supplier',
    entity: 'Supplier',
    permissions: operationsRecords('suppliers.supplier'),
    needsCompany: true,
    changesContext: false,
    codeOf: (supplier) => supplier.code,
    nameOf: (supplier) => supplier.name,
    fieldsOf: (supplier, { countryName }) => [
      ['Supplier ID', supplier.code],
      ['Name', supplier.name],
      ['TRN number', supplier.taxNumber],
      ['Trade licence number', supplier.tradeLicenceNumber ?? null],
      ['Country', countryName(supplier.countryCode)],
      ['Mobile', supplier.mobile],
      ['Phone', supplier.phone ?? null],
      ['Email', supplier.email ?? null],
      ['Address', supplier.address ?? null],
      ['Branch', supplier.branchName],
      ['Was active', yesNo(supplier.isActive)],
    ],
  }),
  define<DeletedPaymentSchedule>({
    key: 'payment-schedules',
    module: 'operations',
    plural: 'Payment schedules',
    noun: 'payment schedule',
    entity: 'PaymentSchedule',
    permissions: operationsRecords('payment-schedules.payment-schedule'),
    needsCompany: true,
    changesContext: false,
    columns: inBranch,
    codeOf: (schedule) => schedule.name,
    nameOf: (schedule) => schedule.name,
    fieldsOf: (schedule) => [
      ['Name', schedule.name],
      ['Short name', schedule.shortName],
      ['Days', schedule.days],
      ['Branch', schedule.branchName],
      ['Was active', yesNo(schedule.isActive)],
    ],
  }),
  define<DeletedTerms>({
    key: 'terms-and-conditions',
    module: 'operations',
    plural: 'Terms and conditions',
    noun: 'set of terms',
    entity: 'TermsAndConditions',
    permissions: operationsRecords('terms-and-conditions.terms-and-conditions'),
    needsCompany: true,
    changesContext: false,
    columns: inBranch,
    codeOf: (terms) => terms.title,
    nameOf: (terms) => terms.title,
    fieldsOf: (terms) => [
      ['Title', terms.title],
      ['Applicable to', humanize(terms.appliesTo)],
      ['Terms', terms.body],
      ['Branch', terms.branchName],
      ['Was active', yesNo(terms.isActive)],
    ],
  }),
  define<DeletedDocumentType>({
    key: 'document-types',
    module: 'operations',
    plural: 'Document types',
    noun: 'document type',
    entity: 'DocumentType',
    permissions: operationsRecords('document-types.document-type'),
    needsCompany: true,
    changesContext: false,
    columns: inBranch,
    codeOf: (type) => type.name,
    nameOf: (type) => type.name,
    fieldsOf: (type) => [
      ['Name', type.name],
      ['Branch', type.branchName],
      ['Was active', yesNo(type.isActive)],
    ],
  }),
  define<DeletedRfq>({
    key: 'rfqs',
    module: 'operations',
    plural: 'RFQs',
    noun: 'RFQ',
    entity: 'Rfq',
    permissions: activityRecords('rfqs.rfq'),
    needsCompany: true,
    changesContext: false,
    columns: { first: 'RFQ number', second: 'Customer', secondOf: (rfq) => `${rfq.customerCode} — ${rfq.customerName}` },
    codeOf: (rfq) => rfq.number,
    nameOf: (rfq) => rfq.number,
    fieldsOf: (rfq) => [
      ['RFQ number', rfq.number],
      ['Status', RFQ_STATUS_WORDS[rfq.status] ?? humanize(rfq.status)],
      ['Customer', `${rfq.customerCode} — ${rfq.customerName}`],
      ["Customer's RFQ number", rfq.customerRfqNumber],
      ['RFQ date', rfq.rfqDate === null ? null : formatDate(rfq.rfqDate)],
      ['Title', rfq.title],
      ['Buyer name', rfq.buyerName],
      ['Buyer email', rfq.buyerEmail],
      ['Currency', rfq.currency],
      ['Incoterm', rfq.incoterm],
      ['Incoterm place', rfq.incotermPlace],
      ['Ship to', rfq.shipTo],
      ['Remarks', rfq.remarks],
      ['Lines', rfq.lines?.length ?? rfq.lineCount],
      ['Files', rfq.files?.map((file) => file.fileName).join(', ')],
      ['Created by', rfq.createdByName],
      ['Branch', rfq.branchName],
      ...history({ createdAt: rfq.createdAt, modifiedAt: rfq.modifiedAt ?? null }),
    ],
  }),
  define<DeletedQuotation>({
    key: 'supplier-quotations',
    module: 'operations',
    plural: 'Supplier quotations',
    noun: 'supplier quotation',
    entity: 'SupplierQuotation',
    permissions: activityRecords('supplier-quotations.supplier-quotation'),
    needsCompany: true,
    changesContext: false,
    columns: { first: 'Quotation number', second: 'RFQ and supplier', secondOf: (quotation) => `${quotation.rfqNumber} — ${quotationSupplier(quotation)}` },
    codeOf: (quotation) => quotation.number,
    nameOf: (quotation) => quotation.number,
    fieldsOf: (quotation) => [
      ['Quotation number', quotation.number],
      ['RFQ', quotation.rfqNumber],
      ['Supplier', quotationSupplier(quotation)],
      ['Status', QUOTATION_STATUS_WORDS[quotation.status] ?? humanize(quotation.status)],
      ['Version', quotation.latestRevision === 0 ? 'Original' : `Revision ${quotation.latestRevision}`],
      ['Received', instant(quotation.receivedAt)],
      ['Items', quotation.versions?.at(-1)?.lines.length ?? quotation.itemCount],
      ['Mails', quotation.mails?.length],
      ['Files', quotation.files?.map((file) => file.fileName).join(', ')],
      ['Created', instant(quotation.createdAt)],
      ['Created by', quotation.createdByName ?? 'From a mail'],
      ['Branch', quotation.branchName],
    ],
  }),
  define<DeletedComparison>({
    key: 'price-comparisons',
    module: 'operations',
    plural: 'Price comparisons',
    noun: 'price comparison',
    entity: 'PriceComparison',
    permissions: activityRecords('price-comparisons.price-comparison'),
    needsCompany: true,
    changesContext: false,
    columns: { first: 'Comparison number', second: 'RFQ and customer', secondOf: (comparison) => `${comparison.rfqNumber} — ${comparison.customerName}` },
    codeOf: (comparison) => comparison.number,
    nameOf: (comparison) => comparison.number,
    fieldsOf: (comparison) => {
      const { offeredCount, itemCount } = comparisonFigures(comparison);
      return [
        ['Comparison number', comparison.number],
        ['RFQ', comparison.rfqNumber],
        ['RFQ title', comparison.rfqTitle],
        ['Customer', `${comparison.customerCode} — ${comparison.customerName}`],
        ['Status', COMPARISON_STATUS_WORDS[comparison.status] ?? humanize(comparison.status)],
        ['Version', comparison.revision === 0 ? 'Original' : `Revision ${comparison.revision}`],
        ['Items priced', offeredCount === undefined || itemCount === undefined ? null : `${offeredCount} of ${itemCount}`],
        ['Selected total', comparisonTotal(comparison)],
        ['Created', instant(comparison.createdAt)],
        ['Created by', comparison.createdByName],
        ['Completed', instant(comparison.completedAt)],
        ['Branch', comparison.branchName],
      ];
    },
  }),
  define<DeletedCostSheet>({
    key: 'cost-sheets',
    module: 'operations',
    plural: 'Cost sheets',
    noun: 'cost sheet',
    entity: 'CostSheet',
    permissions: activityRecords('cost-sheets.cost-sheet'),
    needsCompany: true,
    changesContext: false,
    columns: { first: 'Cost sheet number', second: 'RFQ and customer', secondOf: (sheet) => `${sheet.rfqNumber} — ${sheet.customerName}` },
    codeOf: (sheet) => sheet.number,
    nameOf: (sheet) => sheet.number,
    fieldsOf: (sheet) => {
      const { offeredCount, itemCount } = sheet.figures ?? sheet;
      return [
        ['Cost sheet number', sheet.number],
        ['RFQ', sheet.rfqNumber],
        ['RFQ title', sheet.rfqTitle],
        ['Customer', `${sheet.customerCode} — ${sheet.customerName}`],
        ['Status', COST_SHEET_STATUS_WORDS[sheet.status] ?? humanize(sheet.status)],
        ['Version', sheet.revision === 0 ? 'Original' : `Revision ${sheet.revision}`],
        ['Items with a price', offeredCount === undefined || itemCount === undefined ? null : `${offeredCount} of ${itemCount}`],
        ['Created', instant(sheet.createdAt)],
        ['Created by', sheet.createdByName],
        ['Branch', sheet.branchName],
      ];
    },
  }),
  define<DeletedProposal>({
    key: 'proposals',
    module: 'operations',
    plural: 'Proposals',
    noun: 'proposal',
    entity: 'Proposal',
    permissions: activityRecords('proposals.proposal'),
    needsCompany: true,
    changesContext: false,
    columns: { first: 'Proposal number', second: 'RFQ and customer', secondOf: (proposal) => `${proposal.rfqNumber} — ${proposal.customerName}` },
    codeOf: (proposal) => proposal.number,
    nameOf: (proposal) => proposal.number,
    fieldsOf: (proposal) => {
      const revision = proposal.revision ?? proposal.latestRevision ?? 0;
      return [
        ['Proposal number', proposal.number],
        ['RFQ', proposal.rfqNumber],
        ['RFQ title', proposal.rfqTitle],
        ['Customer', `${proposal.customerCode} — ${proposal.customerName}`],
        ["Customer's RFQ number", proposal.customerRfqNumber],
        ['Version', revision === 0 ? 'Original' : `Revision ${revision}`],
        ['Created', instant(proposal.createdAt)],
        ['Created by', proposal.createdByName],
        ['Branch', proposal.branchName],
      ];
    },
  }),
];

// The records of Procurement. This screen may not import their feature either, so it states the little of each that it shows. They belong to the
// company and to no branch. A supplier is never shown by its name, so an item names the suppliers it has by their IDs.

const procurementRecords = (page: string) => ({ view: `procurement.basic.${page}.view`, restore: `procurement.basic.${page}.restore` });

/** The other names of a unit on one line; nothing when there are none. */
const otherNames = (names: readonly string[] | undefined): string | null => (names !== undefined && names.length > 0 ? names.join(', ') : null);

interface DeletedUnit extends DeletedRow {
  readonly code: string;
  readonly name: string;
  readonly aliases?: readonly string[];
  readonly isActive: boolean;
}

/** A deleted item group, with the groups it sat under. A group is told apart by its number: descriptions are not unique. */
interface DeletedProductGroup extends DeletedRow {
  readonly level: 'main' | 'sub' | 'product';
  readonly number: string;
  readonly description: string;
  readonly mainGroup: { readonly number: string; readonly description: string } | null;
  readonly subGroup: { readonly number: string; readonly description: string } | null;
  readonly isActive: boolean;
}

/** What a item group's type is called, as its own screen says it. */
const PRODUCT_GROUP_TYPES: Readonly<Record<DeletedProductGroup['level'], string>> = { main: 'Main group', sub: 'Sub group', product: 'Item group' };

/** A group another group sat under, as a person reads it: its number and what it is called. */
const groupWords = (group: { readonly number: string; readonly description: string } | null): string | null => (group === null ? null : `${group.number} — ${group.description}`);

interface DeletedCertificate extends DeletedRow {
  readonly code: string;
  readonly name: string;
  readonly description: string | null;
  readonly remarks: string | null;
  readonly mainGroups: readonly { readonly number: string; readonly description: string }[];
  readonly subGroups: readonly { readonly number: string; readonly description: string }[];
  readonly isActive: boolean;
}

/** The groups a certificate was for, on one line; "Every product" for one that named none. */
const certificateGroups = (certificate: DeletedCertificate, groups: DeletedCertificate['mainGroups']): string | null =>
  certificate.mainGroups.length === 0 && certificate.subGroups.length === 0 ? 'Every product' : otherNames(groups.map((group) => groupWords(group) ?? ''));

/** The numbers a manufacturer gives an item, as the record of the item says them. (This screen may not import the Procurement feature, so it states what it shows.) */
const MANUFACTURER_NUMBERS = [
  ['partNumber', 'Part number'],
  ['modelNumber', 'Model number'],
  ['serialNumber', 'Serial number'],
  ['drawingNumber', 'Drawing number'],
  ['positionNumber', 'Position number'],
  ['tagNumber', 'Tag number'],
  ['assemblyNumber', 'Assembly number'],
] as const;

/** A manufacturer of a deleted item as its record says it: the label, and each number it gives the item (none when it gives none of that kind). */
type DeletedItemManufacturer = { readonly name: string } & Readonly<Partial<Record<(typeof MANUFACTURER_NUMBERS)[number][0], string | null>>>;

interface DeletedItem extends DeletedRow {
  readonly code: string;
  readonly name: string;
  readonly specification?: string | null;
  readonly mainGroup: { readonly number: string; readonly description: string } | null;
  readonly subGroup: { readonly number: string; readonly description: string } | null;
  readonly unit: string | null;
  /** The manufacturers the item may come from: a row of the list says each by its label, and the record says each with its id, its label and the numbers it gives the item. */
  readonly manufacturers?: readonly (string | DeletedItemManufacturer)[];
  /** The part numbers a row of the list says, each once and none empty: the record says each with its manufacturer, with the other numbers it gives the item. */
  readonly partNumbers?: readonly string[];
  readonly customerCodes?: readonly { readonly customerCode: string; readonly materialNumber: string }[];
  readonly suppliers?: readonly { readonly code: string }[];
  readonly isActive: boolean;
  readonly createdAt: string;
  readonly modifiedAt: string | null;
}

/**
 * What the numbers the manufacturers of a deleted item give it say. The record says each manufacturer with the numbers it gives ("29010420 · Acme Fasteners: Part number AF-100, Model
 * number M-7"), which is what a number is for; a row of the list has the part numbers alone. The manufacturers are told apart by a semicolon, as they are in the list of them: a label
 * and a number may hold a comma.
 */
const manufacturerNumberWords = (item: DeletedItem): string | undefined => {
  const given = (item.manufacturers ?? []).flatMap((maker) => {
    if (typeof maker === 'string') {
      return [];
    }

    const numbers = MANUFACTURER_NUMBERS.flatMap(([key, label]) => (maker[key] ? [`${label} ${maker[key]}`] : []));
    return numbers.length > 0 ? [`${maker.name}: ${numbers.join(', ')}`] : [];
  });
  return given.length > 0 ? given.join('; ') : item.partNumbers?.join('; ');
};

const PROCUREMENT_TYPES: readonly DeletedType[] = [
  define<DeletedItem>({
    key: 'items',
    module: 'procurement',
    plural: 'Items',
    noun: 'item',
    entity: 'Item',
    permissions: procurementRecords('items.item'),
    needsCompany: true,
    changesContext: false,
    codeOf: (item) => item.code,
    nameOf: (item) => item.name,
    fieldsOf: (item) => [
      ['Item ID', item.code],
      ['Name', item.name],
      ['Specification', item.specification],
      ['Main group', groupWords(item.mainGroup)],
      ['Sub group', groupWords(item.subGroup)],
      ['Unit of measure', item.unit],
      // The labels are "ID · name" and a name may hold a comma, so they are told apart by a semicolon, as the list's own export does.
      ['Manufacturers', item.manufacturers?.map((maker) => (typeof maker === 'string' ? maker : maker.name)).join('; ')],
      ['Manufacturer part numbers', manufacturerNumberWords(item)],
      ['Customer part numbers', item.customerCodes?.map((row) => `${row.customerCode}: ${row.materialNumber}`).join(', ')],
      ['Suppliers', item.suppliers?.map((supplier) => supplier.code).join(', ')],
      ['Was active', yesNo(item.isActive)],
      ...history(item),
    ],
  }),
  define<DeletedProductGroup>({
    key: 'product-groups',
    module: 'procurement',
    plural: 'Item groups',
    noun: 'item group',
    entity: 'ProductGroup',
    permissions: procurementRecords('product-groups.product-group'),
    needsCompany: true,
    changesContext: false,
    columns: { first: 'Number', second: 'Description', secondOf: (group) => group.description },
    codeOf: (group) => group.number,
    nameOf: (group) => `${group.number} — ${group.description}`,
    fieldsOf: (group) => [
      ['Number', group.number],
      ['Description', group.description],
      ['Type', PRODUCT_GROUP_TYPES[group.level] ?? group.level],
      ['Main group', groupWords(group.mainGroup)],
      ['Sub group', groupWords(group.subGroup)],
      ['Was active', yesNo(group.isActive)],
    ],
  }),
  define<DeletedUnit>({
    key: 'units-of-measure',
    module: 'procurement',
    plural: 'Units of measure',
    noun: 'unit of measure',
    entity: 'UnitOfMeasure',
    permissions: procurementRecords('units-of-measure.unit-of-measure'),
    needsCompany: true,
    changesContext: false,
    codeOf: (unit) => unit.code,
    nameOf: (unit) => unit.name,
    fieldsOf: (unit) => [
      ['Code', unit.code],
      ['Name', unit.name],
      ['Other names', otherNames(unit.aliases)],
      ['Was active', yesNo(unit.isActive)],
    ],
  }),
  define<DeletedCertificate>({
    key: 'product-certificates',
    module: 'procurement',
    plural: 'Product certificates',
    noun: 'product certificate',
    entity: 'ProductCertificate',
    permissions: procurementRecords('product-certificates.product-certificate'),
    needsCompany: true,
    changesContext: false,
    codeOf: (certificate) => certificate.code,
    nameOf: (certificate) => certificate.name,
    fieldsOf: (certificate) => [
      ['Code', certificate.code],
      ['Name', certificate.name],
      ['Description', certificate.description],
      ['Main groups', certificateGroups(certificate, certificate.mainGroups)],
      ['Sub groups', certificateGroups(certificate, certificate.subGroups)],
      ['Remarks', certificate.remarks],
      ['Was active', yesNo(certificate.isActive)],
    ],
  }),
];

export const DELETED_TYPES: readonly DeletedType[] = [
  define<CompanyDetail>({
    key: 'companies',
    plural: 'Companies',
    noun: 'company',
    entity: 'Company',
    permissions: permissions.company,
    needsCompany: false,
    changesContext: true,
    codeOf: (company) => company.code,
    nameOf: (company) => company.name,
    fieldsOf: (company, { countryName }) => [
      ['Code', company.code],
      ['Name', company.name],
      ['Legal name', company.legalName],
      ['Registration number', company.registrationNumber],
      ['Tax number', company.taxNumber],
      ['Email', company.email],
      ['Phone', company.phone],
      ['Website', company.website],
      ['Address line 1', company.addressLine1],
      ['Address line 2', company.addressLine2],
      ['City', company.city],
      ['State or region', company.state],
      ['Postal code', company.postalCode],
      ['Country', countryName(company.countryCode)],
      ['Time zone', company.timeZone],
      ['Was active', yesNo(company.isActive)],
      ...history(company),
    ],
  }),
  define<BranchDetail>({
    key: 'branches',
    plural: 'Branches',
    noun: 'branch',
    entity: 'Branch',
    permissions: permissions.branch,
    needsCompany: true,
    changesContext: true,
    codeOf: (branch) => branch.code,
    nameOf: (branch) => branch.name,
    fieldsOf: (branch, { countryName }) => [
      ['Code', branch.code],
      ['Name', branch.name],
      ['Email', branch.email],
      ['Phone', branch.phone],
      ['Address line 1', branch.addressLine1],
      ['Address line 2', branch.addressLine2],
      ['City', branch.city],
      ['State or region', branch.state],
      ['Postal code', branch.postalCode],
      ['Country', countryName(branch.countryCode)],
      ['Was active', yesNo(branch.isActive)],
      ...history(branch),
    ],
  }),
  define<UserDetail>({
    key: 'users',
    plural: 'Users',
    noun: 'user',
    entity: 'User',
    permissions: permissions.user,
    needsCompany: false,
    changesContext: false,
    codeOf: (user) => user.username,
    nameOf: (user) => user.displayName,
    fieldsOf: (user) => [
      ['Username', user.username],
      ['Display name', user.displayName],
      ['Email', user.email],
      ['Roles', user.roles.map((role) => role.name).join(', ')],
      ['Last sign-in', instant(user.lastLoginAt)],
      ['Was active', yesNo(user.isActive)],
      ...history(user),
    ],
  }),
  define<RoleDetail>({
    key: 'roles',
    plural: 'Roles',
    noun: 'role',
    entity: 'Role',
    permissions: permissions.role,
    needsCompany: false,
    changesContext: false,
    codeOf: (role) => role.code,
    nameOf: (role) => role.name,
    fieldsOf: (role) => [
      ['Code', role.code],
      ['Name', role.name],
      ['Description', role.description],
      ['Was active', yesNo(role.isActive)],
      ...history(role),
    ],
  }),
  define<Country>({
    key: 'countries',
    plural: 'Countries',
    noun: 'country',
    entity: 'Country',
    permissions: permissions.country,
    needsCompany: false,
    changesContext: false,
    codeOf: (country) => country.code,
    nameOf: (country) => country.name,
    fieldsOf: (country) => [
      ['Code', country.code],
      ['Name', country.name],
      ['Three-letter code', country.alpha3Code],
      ['Dialing code', country.dialingCode],
      ['Currency', country.currencyCode],
      ['Was active', yesNo(country.isActive)],
    ],
  }),
  define<FinancialYearDetail>({
    key: 'financial-years',
    plural: 'Financial years',
    noun: 'financial year',
    entity: 'FinancialYear',
    permissions: permissions.financialYear,
    needsCompany: true,
    changesContext: true,
    codeOf: (year) => year.code,
    nameOf: (year) => year.name,
    fieldsOf: (year) => [
      ['Code', year.code],
      ['Name', year.name],
      ['Starts', formatDate(year.startDate)],
      ['Ends', formatDate(year.endDate)],
      ['Status', year.status],
      ['Was active', yesNo(year.isActive)],
      ...history(year),
    ],
  }),
  define<FinancialPeriodDetail>({
    key: 'financial-periods',
    plural: 'Financial periods',
    noun: 'financial period',
    entity: 'FinancialPeriod',
    permissions: permissions.financialPeriod,
    needsCompany: true,
    changesContext: true,
    codeOf: (period) => period.code,
    nameOf: (period) => period.name,
    fieldsOf: (period) => [
      ['Code', period.code],
      ['Name', period.name],
      ['Financial year', period.yearCode],
      ['Number in the year', period.sequenceNumber],
      ['Starts', formatDate(period.startDate)],
      ['Ends', formatDate(period.endDate)],
      ['Status', period.status],
      ['Was active', yesNo(period.isActive)],
      ...history(period),
    ],
  }),
  ...OPERATIONS_TYPES,
  ...PROCUREMENT_TYPES,
  define<DeletedTheme>({
    key: 'themes',
    plural: 'Themes',
    noun: 'theme',
    entity: 'Theme',
    path: 'settings/themes',
    // A person's own themes need no permission, and the organization's are listed only to those who may change them.
    permissions: {},
    needsCompany: false,
    changesContext: false,
    columns: { first: 'Name', second: 'For', secondOf: (theme) => (theme.scope === 'organization' ? 'Everybody' : 'Only you') },
    // The organization's themes are written as changes to the organization's settings, so a deletion is told by what it says.
    logOf: (theme) =>
      theme.scope === 'organization'
        ? { entity: 'OrganizationTheme', isDeletion: (entry) => entry.actionDescription.startsWith('Deleted ') }
        : { entity: 'Theme', isDeletion: (entry) => entry.activityType === 'Delete' },
    codeOf: (theme) => theme.name,
    nameOf: (theme) => theme.name,
    fieldsOf: (theme) => [
      ['Name', theme.name],
      ['For', theme.scope === 'organization' ? 'Everybody' : 'Only you'],
      ...themeSettings(theme.values),
      ...history(theme),
    ],
  }),
];

/** The kinds a person may look at: each takes its own View permission, as its own screen does. */
export const deletedTypesFor = (can: (permission: string) => boolean): readonly DeletedType[] =>
  DELETED_TYPES.filter((type) => type.permissions.view === undefined || can(type.permissions.view));

export const logOf = (type: DeletedType, row: DeletedRow): DeletedLog => type.logOf?.(row) ?? { entity: type.entity, isDeletion: (entry) => entry.activityType === 'Delete' };
