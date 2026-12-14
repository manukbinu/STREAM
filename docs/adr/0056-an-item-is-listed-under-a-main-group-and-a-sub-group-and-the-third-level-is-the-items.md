# 0056. An item is listed under a main group and a sub group, and the third level of the product groups is the items

Status: Accepted (2026-12-14). Supersedes what 0043 and 0044 say of item categories, and what 0055 says of items and suppliers not being tied to product groups. Goes with the amendment of 0055 that drops the third level from the groups: the menu is now called Item Group and holds main groups and sub groups.

## Decision

**The customer's list of product groups (0055; its menu is now Item Group) has three levels, and the third level is the list of the products: the items.** A main group (`12`) holds sub groups (`1220`), and a sub group holds products (`122010`). So the company's items are the third level, and what an item is listed under is its sub group, and through it its main group. Item categories, which said the same thing in a list of the company's own, are gone: the entity, the screen (Procurement > Basic > Item Category), its permissions, its export and its table.

**An item is listed under one group: a sub group, or a main group when it has no sub group.** `Item.ProductGroupId` (`items.product_group_id`) is a foreign key to `(id, company_id)` of `product_groups`, restrict, like every Procurement reference. A group that is new on the item must exist, be switched on and be a main group or a sub group (`item.product_group_unavailable`, on `productGroupId`); a group of the third level is never offered or accepted, because those are the items. A group the item is listed under already may stay, even if it has since been switched off, as for its unit and its manufacturer. The API answers with `productGroupId` and, for each item, its `mainGroup` and `subGroup` as references (`id`, `number`, `description`; the sub group is none when the item is listed under a main group), read with the deleted groups so that an item keeps naming the group it had. The list filters by `productGroupId`: a sub group holds its own items, a main group those of every sub group under it.

**The Item window has two dropdowns, Main group and Sub group.** The sub group offers the sub groups of the main group chosen and none before one is chosen; choosing another main group empties the sub group; what is saved is the one id, the sub group, or the main group when none was chosen. The list shows both columns and filters by group.

**A supplier is linked to the main groups and sub groups it deals in** (`supplier_product_groups`, `SupplierProductGroup`, `SupplierInput.ProductGroupIds` and the detail's `productGroupIds` and `productGroups`; the same rules as for an item: switched on, a main group or a sub group, a link it has already may stay). A supplier that deals in a main group deals in the items of every sub group under it.

**Who an enquiry for an item goes to** (`SupplierResolution`, 0043) has one more step: the suppliers named on the item; if none, those that deal in its manufacturer; if none, those that deal in its sub group; if none, those that deal in its main group. Only the first step with anyone counts, as before. Where they were found is `item`, `manufacturer`, `sub_group` or `main_group`.

**A group that items or suppliers are listed under cannot be deleted** (`product_group.used_by_items`: switch it off instead), as a unit or a manufacturer that is in use cannot.

**What happened to the data.** The migration `ItemsInProductGroups` drops the categories, the supplier links to them and the items' category column, and adds the new column and table empty: a category's id means nothing among the groups, and the categories were temporary data. Items keep nothing of their category.

## Consequences

An item is told by the same numbers the customer's list uses, and what a supplier deals in follows the customer's own groups instead of a second list the company would have to keep. Loading the customer's third level as the company's items is a one-off load through the Item API (the item's ID is the group's number, its name the group's description, listed under its sub group), not a feature: nothing makes items from groups by itself. A group of the third level is no longer made (the API refuses it, 0055's amendment), so a new product is made as an item. The cost of one id for two dropdowns is that the main group of an item listed under a sub group is read from the sub group, never saved apart, so the two cannot disagree.
