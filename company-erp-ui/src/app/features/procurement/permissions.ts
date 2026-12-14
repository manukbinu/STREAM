/**
 * The permission codes of the Procurement screens, as the server writes them (CompanyERP/BuildingBlocks/Contracts/Authorization). The
 * screens use them to show or hide what the person may do; the server refuses what they may not, whatever the screen shows.
 */
const records = (page: string) => ({
  view: `${page}.view`,
  create: `${page}.create`,
  edit: `${page}.edit`,
  delete: `${page}.delete`,
  restore: `${page}.restore`,
  /** What a list can be made into: a PDF to print, and a PDF or an Excel file to keep. */
  print: `${page}.print`,
  export: `${page}.export`,
});

export const PROCUREMENT_PERMISSIONS = {
  item: records('procurement.basic.items.item'),
  itemCategory: records('procurement.basic.item-categories.item-category'),
  manufacturer: records('procurement.basic.manufacturers.manufacturer'),
  productGroup: records('procurement.basic.product-groups.product-group'),
  unitOfMeasure: records('procurement.basic.units-of-measure.unit-of-measure'),
} as const;
